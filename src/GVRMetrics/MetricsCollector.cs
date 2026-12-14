using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using GorillaGameModes;
using GorillaLocomotion;
using GorillaNetworking;
using GorillaTagScripts;
using HarmonyLib;
using Photon.Pun;
using UnityEngine;
using UnityEngine.SceneManagement;
using Valve.VR;

namespace GVRMetrics
{
    public struct MetricValue
    {
        public string Text;
        public Color Color;

        public MetricValue(string text, Color color)
        {
            Text = text;
            Color = color;
        }
    }

    public sealed class MetricsCollector
    {
        private readonly Settings _settings;
        private float _sessionStart;
        private float _lobbyStart;
        private string _lastRoom;
        private float _maxVelocity;
        private float _fps;
        private float _frameTimeMs;
        private float _fpsWindowTime;
        private int _fpsWindowFrames;
        private int _patchCount = -1;
        private float _patchStamp = -999f;
        private float _modsStamp = -999f;
        private bool _modsCached;
        private string _modsCacheRoom;
        private bool _lastInRoom;
        private int _ownedCosmeticsCount = -1;
        private float _ownedCosmeticsStamp = -999f;

        private int _lobbyTagsGiven;
        private int _lobbyTagsReceived;
        private int _sessionTagsGiven;
        private int _sessionTagsReceived;
        private int _sessionJoins;
        private string _joinRoomName;
        private float _survivalSeconds;
        private float _distTotal;
        private float _distVertical;
        private float _distHorizontal;
        private Vector3 _lastPosition;
        private bool _hasLastPosition;
        private int _lastTagVictim;
        private int _lastTagTagger;
        private float _lastTagTime = -999f;
        private bool? _prevTaggedSide;
        private float _lastReceivedEventTime = -999f;

        private static MetricsCollector Active;
        private static bool _tagPatchesRegistered;

        private const int FrameSampleWindow = 120;

        private readonly double[] _frameSamples = new double[FrameSampleWindow];
        private readonly FrameTiming[] _frameTimings = new FrameTiming[1];
        private int _frameSampleCount;
        private int _frameSampleIndex;
        private double _frameSampleSum;
        private double _frameSampleSumSq;
        private int _totalFrames;
        private int _droppedFrames;
        private float _gpuFrameTimeMs;
        private float _cpuFrameTimeMs;
        private long _lastGcAllocatedBytes;
        private float _gcKbPerFrame;
        private bool _gcAllocationValid;
        private int _gcCollections;
        private readonly RenderStatsSampler _renderStats = new RenderStatsSampler();
        private float _nextRuntimeTimingAt;

        private static readonly MetricValue NotAvailable = new MetricValue("N/A", Palette.Muted);

        public MetricsCollector(Settings settings)
        {
            _settings = settings;
            _sessionStart = Time.realtimeSinceStartup;
            _lastGcAllocatedBytes = GetAllocatedBytes();
            _gcCollections = GC.CollectionCount(0);
            Active = this;
            RegisterTagPatches();
        }

        // Tag counting hooks, following the actual tag flow:
        // - Given: GorillaTagger calls GameMode.ReportTag(victim) on
        //   the tagger's client (then RPCs it); guardian instead goes
        //   through GorillaGuardianManager.LocalTag on the tagger.
        // - Received: the broadcast arrives via HandleTagBroadcast
        //   (base for hunt/freeze/guardian, overrides for infection
        //   family, competitive and super-infection).
        // - The manager ReportTag overrides only execute on the
        //   MasterClient (authority applies the tag there), so they
        //   are patched too for master-client counting.
        // A short-window dedupe on (victim, tagger) makes overlapping
        // paths (e.g. competitive ReportTag calling its base, or the
        // master client seeing both send and broadcast) count once.
        private static void RegisterTagPatches()
        {
            if (_tagPatchesRegistered)
            {
                return;
            }
            _tagPatchesRegistered = true;

            try
            {
                var harmony = new Harmony("com.gorillavr.gvrmetrics.tags");
                var postfix = new HarmonyMethod(typeof(MetricsCollector).GetMethod(
                    nameof(OnTagReportedPostfix), BindingFlags.Static | BindingFlags.NonPublic));
                if (postfix == null)
                {
                    return;
                }

                PatchTagMethod(harmony, typeof(GorillaTagManager), "ReportTag", postfix);
                PatchTagMethod(harmony, typeof(GorillaFreezeTagManager), "ReportTag", postfix);
                PatchTagMethod(harmony, typeof(GorillaHuntManager), "ReportTag", postfix);
                PatchTagMethodByName(harmony, "GorillaTagCompetitiveManager", "ReportTag", postfix);
                PatchTagMethodByName(harmony, "GorillaGuardianManager", "LocalTag", postfix);

                var sendPostfix = new HarmonyMethod(typeof(MetricsCollector).GetMethod(
                    nameof(OnTagSentPostfix), BindingFlags.Static | BindingFlags.NonPublic));
                if (sendPostfix != null)
                {
                    PatchTagMethodByName(harmony, "GorillaGameModes.GameMode", "ReportTag", sendPostfix);
                }

                PatchTagMethod(harmony, typeof(GorillaGameManager), "HandleTagBroadcast", postfix,
                    typeof(NetPlayer), typeof(NetPlayer));
                PatchTagMethod(harmony, typeof(GorillaGameManager), "HandleTagBroadcast", postfix,
                    typeof(NetPlayer), typeof(NetPlayer), typeof(double));
                PatchTagMethod(harmony, typeof(GorillaTagManager), "HandleTagBroadcast", postfix,
                    typeof(NetPlayer), typeof(NetPlayer));
                PatchTagMethodByName(harmony, "GorillaTagCompetitiveManager", "HandleTagBroadcast", postfix,
                    typeof(NetPlayer), typeof(NetPlayer));
                PatchTagMethodByName(harmony, "SuperInfectionGame", "HandleTagBroadcast", postfix,
                    typeof(NetPlayer), typeof(NetPlayer));
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[GVRMetrics] Tag counting patches failed: " + ex.Message);
            }
        }

        private static void PatchTagMethod(Harmony harmony, Type type, string methodName, HarmonyMethod postfix,
            params Type[] parameterTypes)
        {
            try
            {
                MethodInfo method;
                if (parameterTypes != null && parameterTypes.Length > 0)
                {
                    method = type.GetMethod(methodName,
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                        null, parameterTypes, null);
                }
                else
                {
                    method = type.GetMethod(methodName,
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                }
                if (method != null)
                {
                    harmony.Patch(method, postfix: postfix);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[GVRMetrics] Tag patch failed for " + type.Name + "." + methodName + ": " + ex.Message);
            }
        }

        private static void PatchTagMethodByName(Harmony harmony, string typeName, string methodName, HarmonyMethod postfix,
            params Type[] parameterTypes)
        {
            try
            {
                Type[] types;
                try
                {
                    types = typeof(GorillaTagManager).Assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    types = ex.Types;
                }

                Type byName = null;
                for (int i = 0; i < types.Length; i++)
                {
                    Type type = types[i];
                    if (type == null)
                    {
                        continue;
                    }
                    if (type.FullName == typeName)
                    {
                        PatchTagMethod(harmony, type, methodName, postfix, parameterTypes);
                        return;
                    }
                    if (byName == null && type.Name == typeName)
                    {
                        byName = type;
                    }
                }

                if (byName != null)
                {
                    PatchTagMethod(harmony, byName, methodName, postfix, parameterTypes);
                }
            }
            catch
            {
                // Optional mode types may not exist in this build.
            }
        }

        private static void OnTagReportedPostfix(NetPlayer taggedPlayer, NetPlayer taggingPlayer)
        {
            MetricsCollector collector = Active;
            if (collector != null)
            {
                collector.OnTagReported(taggedPlayer, taggingPlayer);
            }
        }

        private void OnTagReported(NetPlayer taggedPlayer, NetPlayer taggingPlayer)
        {
            if (taggedPlayer == null || taggingPlayer == null)
            {
                return;
            }

            NetPlayer local = GetLocalPlayer();
            if (local == null)
            {
                return;
            }

            float now = Time.unscaledTime;
            int victim = taggedPlayer.ActorNumber;
            int tagger = taggingPlayer.ActorNumber;
            if (victim == _lastTagVictim && tagger == _lastTagTagger && now - _lastTagTime < 0.25f)
            {
                return;
            }
            _lastTagVictim = victim;
            _lastTagTagger = tagger;
            _lastTagTime = now;

            bool localTagged = IsSamePlayer(taggedPlayer, local);
            bool localTagging = IsSamePlayer(taggingPlayer, local);
            if (localTagging && !localTagged)
            {
                _lobbyTagsGiven++;
                _sessionTagsGiven++;
            }
            if (localTagged && !localTagging)
            {
                _lobbyTagsReceived++;
                _sessionTagsReceived++;
                _lastReceivedEventTime = now;
            }
        }

        // GameMode.ReportTag(victim) on the tagger's client: the
        // tagging player is the local sender by definition.
        private static void OnTagSentPostfix(NetPlayer player)
        {
            MetricsCollector collector = Active;
            if (collector != null)
            {
                collector.OnTagSent(player);
            }
        }

        private void OnTagSent(NetPlayer victim)
        {
            if (victim == null)
            {
                return;
            }

            NetPlayer local = GetLocalPlayer();
            if (local == null || IsSamePlayer(victim, local))
            {
                return;
            }

            float now = Time.unscaledTime;
            int victimActor = victim.ActorNumber;
            int taggerActor = local.ActorNumber;
            if (victimActor == _lastTagVictim && taggerActor == _lastTagTagger && now - _lastTagTime < 0.25f)
            {
                return;
            }
            _lastTagVictim = victimActor;
            _lastTagTagger = taggerActor;
            _lastTagTime = now;

            _lobbyTagsGiven++;
            _sessionTagsGiven++;
        }

        private static bool IsSamePlayer(NetPlayer a, NetPlayer b)
        {
            if (a == null || b == null)
            {
                return false;
            }
            if (object.ReferenceEquals(a, b))
            {
                return true;
            }
            return a.ActorNumber != 0 && a.ActorNumber == b.ActorNumber;
        }

        public float CurrentFps
        {
            get { return _fps; }
        }

        public float CurrentFrameTime
        {
            get { return _frameTimeMs; }
        }

        public float CurrentGpuFrameTime
        {
            get { return _gpuFrameTimeMs; }
        }

        public float CurrentCpuFrameTime
        {
            get { return _cpuFrameTimeMs > 0f ? _cpuFrameTimeMs : _frameTimeMs; }
        }

        public float CurrentVelocity
        {
            get { return GetVelocity().magnitude; }
        }

        public float CurrentGcKbPerFrame
        {
            get { return _gcKbPerFrame; }
        }

        public bool CurrentGcAllocationValid
        {
            get { return _gcAllocationValid; }
        }

        public float MaxVelocity
        {
            get { return _maxVelocity; }
        }

        public void ResetCounters()
        {
            _sessionStart = Time.realtimeSinceStartup;
            _maxVelocity = 0f;
            _lobbyStart = Time.realtimeSinceStartup;
            _fpsWindowTime = 0f;
            _fpsWindowFrames = 0;
            _frameSampleCount = 0;
            _frameSampleIndex = 0;
            _frameSampleSum = 0.0;
            _frameSampleSumSq = 0.0;
            _totalFrames = 0;
            _droppedFrames = 0;
            _gpuFrameTimeMs = 0f;
            _cpuFrameTimeMs = 0f;
            _gcKbPerFrame = 0f;
            _gcAllocationValid = false;
            _lastGcAllocatedBytes = GetAllocatedBytes();
            // Distance counters share the session timer's lifetime so
            // AVG VEL stays coherent. Session tag counters and joins
            // deliberately survive: they reset only on game restart.
            _distTotal = 0f;
            _distVertical = 0f;
            _distHorizontal = 0f;
            _hasLastPosition = false;
        }

        public void UpdateFrame(Camera camera)
        {
            float rawDt = Time.unscaledDeltaTime;
            float dt = rawDt;
            if (dt <= 0f)
            {
                dt = 0.0001f;
            }

            bool needFps = _settings.Enabled.Contains(MetricId.Fps.ToString()) ||
                           (_settings.Data.Graphs && _settings.Data.GraphFps);
            bool needFrameTime = _settings.Enabled.Contains(MetricId.FrameTime.ToString()) ||
                                 _settings.Enabled.Contains(MetricId.CpuFrameTime.ToString()) ||
                                 (_settings.Data.Graphs && _settings.Data.GraphFrameTime) ||
                                 (_settings.Data.Graphs && _settings.Data.GraphCpuFrameTime);
            bool needFrameTiming = _settings.Enabled.Contains(MetricId.GpuFrameTime.ToString()) ||
                                   _settings.Enabled.Contains(MetricId.CpuFrameTime.ToString()) ||
                                   (_settings.Data.Graphs && _settings.Data.GraphGpuFrameTime) ||
                                   (_settings.Data.Graphs && _settings.Data.GraphCpuFrameTime);
            bool needRenderStats = _settings.Enabled.Contains(MetricId.DrawCalls.ToString()) ||
                                   _settings.Enabled.Contains(MetricId.Batches.ToString()) ||
                                   _settings.Enabled.Contains(MetricId.SetPassCalls.ToString()) ||
                                   _settings.Enabled.Contains(MetricId.Triangles.ToString());

            if (needFps)
            {
                _fpsWindowTime += dt;
                _fpsWindowFrames++;
                if (_fpsWindowTime >= 0.25f)
                {
                    _fps = _fpsWindowFrames / _fpsWindowTime;
                    _fpsWindowTime = 0f;
                    _fpsWindowFrames = 0;
                }
            }

            if (needFrameTime)
            {
                _frameTimeMs = Mathf.Lerp(_frameTimeMs <= 0f ? dt * 1000f : _frameTimeMs, dt * 1000f, 0.12f);
            }

            SampleFrameStats(rawDt, needFrameTiming);
            SampleGc();

            if (needRenderStats)
            {
                _renderStats.Update(camera, false);
            }

            if (_settings.Enabled.Contains(MetricId.MaxVelocity.ToString()))
            {
                float speed = GetVelocity().magnitude;
                if (speed > _maxVelocity)
                {
                    _maxVelocity = speed;
                }
            }

            bool inRoom = IsInRoom();
            if (inRoom)
            {
                string room = SafeRoomName();
                if (!_lastInRoom || !string.Equals(room, _lastRoom, StringComparison.Ordinal))
                {
                    _lastRoom = room;
                    _lobbyStart = Time.realtimeSinceStartup;
                    _maxVelocity = 0f;
                    _lobbyTagsGiven = 0;
                    _lobbyTagsReceived = 0;
                    _survivalSeconds = 0f;
                    _prevTaggedSide = null;
                }
                if (!string.IsNullOrEmpty(room) && !string.Equals(room, _joinRoomName, StringComparison.Ordinal))
                {
                    _joinRoomName = room;
                    _sessionJoins++;
                }
            }
            else
            {
                _lastRoom = null;
                _lobbyStart = 0f;
                _joinRoomName = null;
                _lobbyTagsGiven = 0;
                _lobbyTagsReceived = 0;
                _survivalSeconds = 0f;
                _prevTaggedSide = null;
            }
            _lastInRoom = inRoom;

            Vector3? playerPosition = TryGetPlayerPosition();
            if (playerPosition.HasValue)
            {
                if (_hasLastPosition)
                {
                    Vector3 delta = playerPosition.Value - _lastPosition;
                    float magnitude = delta.magnitude;
                    // Ignore teleports (room/map travel): legit
                    // per-frame movement is well under this.
                    if (magnitude > 0f && magnitude <= 5f)
                    {
                        _distTotal += magnitude;
                        _distVertical += Mathf.Abs(delta.y);
                        _distHorizontal += Mathf.Sqrt(delta.x * delta.x + delta.z * delta.z);
                    }
                }
                _lastPosition = playerPosition.Value;
                _hasLastPosition = true;
            }

            if (inRoom)
            {
                bool? taggedSide = LocalTaggedSide();
                if (taggedSide.HasValue)
                {
                    // Backstop for received tags in modes whose
                    // broadcast path does not reach this hook: an
                    // untagged->tagged transition counts once unless
                    // an event already counted it moments ago.
                    if (_prevTaggedSide.HasValue && !_prevTaggedSide.Value && taggedSide.Value &&
                        Time.unscaledTime - _lastReceivedEventTime > 1f)
                    {
                        _lobbyTagsReceived++;
                        _sessionTagsReceived++;
                        _lastReceivedEventTime = Time.unscaledTime;
                    }
                    _prevTaggedSide = taggedSide;

                    if (!taggedSide.Value)
                    {
                        _survivalSeconds += dt;
                    }
                }
            }
        }

        private void SampleFrameStats(float dt, bool captureFrameTiming)
        {
            if (dt <= 0f)
            {
                return;
            }

            double frameMs = dt * 1000.0;
            _totalFrames++;

            float hz = HardwareInfo.GetRefreshRate();
            double targetMs = hz > 0f ? 1000.0 / hz : 1000.0 / 72.0;
            if (frameMs > targetMs * 1.5)
            {
                _droppedFrames++;
            }

            double old = _frameSamples[_frameSampleIndex];
            if (_frameSampleCount < FrameSampleWindow)
            {
                _frameSampleCount++;
            }
            else
            {
                _frameSampleSum -= old;
                _frameSampleSumSq -= old * old;
            }

            _frameSamples[_frameSampleIndex] = frameMs;
            _frameSampleSum += frameMs;
            _frameSampleSumSq += frameMs * frameMs;
            _frameSampleIndex = (_frameSampleIndex + 1) % FrameSampleWindow;

            if (captureFrameTiming)
            {
                // Unity's FrameTimingManager is disabled in most release
                // players, so it usually reports nothing and the runtime
                // fallback below is the real source. Ask the runtime
                // whenever Unity failed to supply a value; it throttles
                // itself to 4 Hz, and previously its first successful
                // reading froze GFT/CFT forever.
                bool unitySupplied = CaptureFrameTiming();
                if (!unitySupplied)
                {
                    CaptureRuntimeFrameTiming();
                }
            }
        }

        private bool CaptureFrameTiming()
        {
            try
            {
                if (!FrameTimingManager.IsFeatureEnabled())
                {
                    return false;
                }

                FrameTimingManager.CaptureFrameTimings();
                uint count = FrameTimingManager.GetLatestTimings(
                    (uint)_frameTimings.Length, _frameTimings);
                if (count == 0)
                {
                    return false;
                }

                FrameTiming timing = _frameTimings[0];
                bool supplied = false;
                if (timing.gpuFrameTime > 0.0)
                {
                    _gpuFrameTimeMs = (float)timing.gpuFrameTime;
                    supplied = true;
                }

                double cpu = timing.cpuFrameTime;
                if (cpu <= 0.0)
                {
                    cpu = timing.cpuMainThreadFrameTime;
                }
                if (cpu > 0.0)
                {
                    _cpuFrameTimeMs = (float)cpu;
                    supplied = true;
                }

                return supplied;
            }
            catch
            {
                // Frame timing is optional: unsupported platforms leave the
                // GPU/CPU frame-time metrics greyed out as N/A.
                return false;
            }
        }

        /// <summary>
        /// FrameTimingManager is disabled in many release players. Ask the
        /// active VR runtime instead: OVRPlugin on Meta/Link, or the OpenVR
        /// compositor on SteamVR. Both report real per-frame GPU timings.
        /// </summary>
        private void CaptureRuntimeFrameTiming()
        {
            float now = Time.unscaledTime;
            if (now < _nextRuntimeTimingAt)
            {
                return;
            }
            _nextRuntimeTimingAt = now + 0.25f;

            try
            {
                if (OVRManager.isHmdPresent)
                {
                    OVRPlugin.AppPerfStats stats = OVRPlugin.GetAppPerfStats();
                    if (stats.FrameStatsCount > 0 && stats.FrameStats != null && stats.FrameStats.Length > 0)
                    {
                        int index = Mathf.Clamp(stats.FrameStatsCount - 1, 0, stats.FrameStats.Length - 1);
                        OVRPlugin.AppPerfFrameStats frame = stats.FrameStats[index];
                        float gpu = OvrFrameMs(frame.AppGpuElapsedTime);
                        if (gpu > 0f)
                        {
                            _gpuFrameTimeMs = gpu;
                        }

                        float cpu = OvrFrameMs(frame.AppCpuElapsedTime);
                        if (cpu > 0f)
                        {
                            _cpuFrameTimeMs = cpu;
                        }

                        if (_gpuFrameTimeMs > 0f && _cpuFrameTimeMs > 0f)
                        {
                            return;
                        }
                    }
                }
            }
            catch
            {
                // Not running on the Meta runtime.
            }

            try
            {
                if (OVRManager.isHmdPresent)
                {
                    float gpu;
                    if (_gpuFrameTimeMs <= 0f && TryOvrPerfMetric(OVRPlugin.PerfMetrics.App_GpuTime_Float, out gpu))
                    {
                        _gpuFrameTimeMs = gpu;
                    }

                    float cpu;
                    if (_cpuFrameTimeMs <= 0f && TryOvrPerfMetric(OVRPlugin.PerfMetrics.App_CpuTime_Float, out cpu))
                    {
                        _cpuFrameTimeMs = cpu;
                    }

                    if (_gpuFrameTimeMs > 0f && _cpuFrameTimeMs > 0f)
                    {
                        return;
                    }
                }
            }
            catch
            {
                // Perf metrics are not exposed by every OVR runtime version.
            }

            try
            {
                CVRCompositor compositor = OpenVR.Compositor;
                if (compositor == null)
                {
                    return;
                }

                var timing = new Compositor_FrameTiming();
                timing.m_nSize = (uint)Marshal.SizeOf(typeof(Compositor_FrameTiming));
                if (!compositor.GetFrameTiming(ref timing, 0))
                {
                    return;
                }

                float gpu = timing.m_flTotalRenderGpuMs;
                if (gpu > 0f && gpu < 500f)
                {
                    _gpuFrameTimeMs = gpu;
                }

                // The client interval is the app's own frame pacing and is a
                // useful CPU frame-time fallback when Unity exposes nothing.
                float cpu = timing.m_flClientFrameIntervalMs;
                if (cpu > 0f && cpu < 500f && _cpuFrameTimeMs <= 0f)
                {
                    _cpuFrameTimeMs = cpu;
                }
            }
            catch
            {
                // Not running on SteamVR or the compositor is not ready yet.
            }
        }

        private static float OvrFrameMs(float value)
        {
            if (value <= 0f || float.IsNaN(value) || float.IsInfinity(value) || value > 500f)
            {
                return -1f;
            }

            // OVRPlugin reports elapsed times in seconds. Some runtimes have
            // returned milliseconds from the same struct; detect both.
            return value < 1.0f ? value * 1000f : value;
        }

        private static bool TryOvrPerfMetric(OVRPlugin.PerfMetrics metric, out float milliseconds)
        {
            milliseconds = 0f;
            try
            {
                if (!OVRPlugin.IsPerfMetricsSupported(metric))
                {
                    return false;
                }

                float? value = OVRPlugin.GetPerfMetricsFloat(metric);
                if (!value.HasValue)
                {
                    return false;
                }

                milliseconds = OvrFrameMs(value.Value);
                return milliseconds > 0f;
            }
            catch
            {
                return false;
            }
        }

        private void SampleGc()
        {
            try
            {
                long allocated = GetAllocatedBytes();
                if (allocated < 0)
                {
                    return;
                }

                if (_lastGcAllocatedBytes > 0 && allocated >= _lastGcAllocatedBytes)
                {
                    float kb = (allocated - _lastGcAllocatedBytes) / 1024f;
                    _gcKbPerFrame = _gcAllocationValid
                        ? Mathf.Lerp(_gcKbPerFrame, kb, 0.08f)
                        : kb;
                    _gcAllocationValid = true;
                }
                _lastGcAllocatedBytes = allocated;
                _gcCollections = GC.CollectionCount(0);
            }
            catch
            {
                // GC counters are best-effort across runtimes.
            }
        }

        private static long GetAllocatedBytes()
        {
            try
            {
                return GC.GetAllocatedBytesForCurrentThread();
            }
            catch
            {
                return -1L;
            }
        }

        public MetricValue Evaluate(MetricId id, bool dynamicColors)
        {
            switch (id)
            {
                case MetricId.Name: return Value(GetName(), dynamicColors ? Palette.Text : Palette.Value);
                case MetricId.Position: return Value(GetPosition(), dynamicColors ? Palette.Cyan : Palette.Value);
                case MetricId.Rotation: return Value(GetRotation(), dynamicColors ? Palette.Cyan : Palette.Value);
                case MetricId.Velocity: return Value(FormatSpeed(GetVelocity().magnitude), dynamicColors ? Palette.Green : Palette.Value);
                case MetricId.MaxVelocity: return Value(FormatSpeed(_maxVelocity), dynamicColors ? Palette.Cyan : Palette.Value);
                case MetricId.HVelocity:
                {
                    Vector3 v = GetVelocity();
                    return Value(FormatSpeed(new Vector2(v.x, v.z).magnitude), dynamicColors ? Palette.Green : Palette.Value);
                }
                case MetricId.VVelocity:
                {
                    Vector3 v = GetVelocity();
                    return Value(FormatSignedSpeed(v.y), dynamicColors ? (v.y >= 0f ? Palette.Green : Palette.Orange) : Palette.Value);
                }
                case MetricId.LVelocity: return Value(FormatSpeed(GetHandSpeed(true)), dynamicColors ? Palette.Cyan : Palette.Value);
                case MetricId.RVelocity: return Value(FormatSpeed(GetHandSpeed(false)), dynamicColors ? Palette.Cyan : Palette.Value);
                case MetricId.Grounded: return GroundedValue(dynamicColors);
                case MetricId.Material: return Value(GetMaterial(), dynamicColors ? Palette.Yellow : Palette.Value);
                case MetricId.Status: return StatusValue(dynamicColors);
                case MetricId.Freeze: return FreezeValue(dynamicColors);
                case MetricId.ShinyRocks: return Value(GetShinyRocks(), dynamicColors ? Palette.Gold : Palette.Value);
                case MetricId.Room: return Value(GetRoom(), dynamicColors ? Palette.Cyan : Palette.Value);
                case MetricId.Lobby: return Value(GetLobby(), dynamicColors ? Palette.Green : Palette.Value);
                case MetricId.Region: return Value(GetRegion(), dynamicColors ? Palette.Cyan : Palette.Value);
                case MetricId.Queue: return Value(GetQueue(), dynamicColors ? Palette.Yellow : Palette.Value);
                case MetricId.GameMode: return Value(GetGameMode(), dynamicColors ? Palette.Green : Palette.Value);
                case MetricId.Map: return Value(GetMap(), dynamicColors ? Palette.Cyan : Palette.Value);
                case MetricId.PlayersInRoom: return Value(GetPlayersInRoom(), dynamicColors ? Palette.Green : Palette.Value);
                case MetricId.Alive: return AliveValue(dynamicColors);
                case MetricId.TimeInLobby: return Value(GetTimeInLobby(), dynamicColors ? Palette.Text : Palette.Value);
                case MetricId.Ping: return PingValue(dynamicColors);
                case MetricId.Loss: return LossValue(dynamicColors);
                case MetricId.MasterClient: return MasterClientValue(dynamicColors);
                case MetricId.CurrentMasterClient: return Value(GetCurrentMasterClientName(), dynamicColors ? Palette.Cyan : Palette.Value);
                case MetricId.TagsGivenLobby: return LobbyCountValue(_lobbyTagsGiven, dynamicColors);
                case MetricId.TagsReceivedLobby: return LobbyCountValue(_lobbyTagsReceived, dynamicColors);
                case MetricId.TagsGivenSession: return CountValue(_sessionTagsGiven, dynamicColors);
                case MetricId.TagsReceivedSession: return CountValue(_sessionTagsReceived, dynamicColors);
                case MetricId.DistanceTravelled: return Value(FormatDistance(_distTotal), dynamicColors ? Palette.Cyan : Palette.Value);
                case MetricId.VerticalDistanceTravelled: return Value(FormatDistance(_distVertical), dynamicColors ? Palette.Cyan : Palette.Value);
                case MetricId.HorizontalDistanceTravelled: return Value(FormatDistance(_distHorizontal), dynamicColors ? Palette.Cyan : Palette.Value);
                case MetricId.AverageVelocity:
                {
                    float elapsed = Time.realtimeSinceStartup - _sessionStart;
                    float average = elapsed > 0.01f ? _distTotal / elapsed : 0f;
                    return Value(FormatSpeed(average), dynamicColors ? Palette.Green : Palette.Value);
                }
                case MetricId.LobbiesJoined: return CountValue(_sessionJoins, dynamicColors);
                case MetricId.SurvivalTime: return SurvivalValue(dynamicColors);
                case MetricId.Mods: return ModsValue(dynamicColors);
                case MetricId.Fps: return FpsValue(dynamicColors);
                case MetricId.Hz: return HzValue(dynamicColors);
                case MetricId.FrameTime: return FrameTimeValue(dynamicColors);
                case MetricId.GpuFrameTime: return GpuFrameTimeValue(dynamicColors);
                case MetricId.CpuFrameTime: return CpuFrameTimeValue(dynamicColors);
                case MetricId.FrameTimeVariance: return FrameVarianceValue(dynamicColors);
                case MetricId.DroppedFrames: return DroppedFramesValue(dynamicColors);
                case MetricId.CpuTemperature: return TemperatureValue(HardwareStats.GetCpuTemperature(), dynamicColors);
                case MetricId.GpuTemperature: return TemperatureValue(HardwareStats.GetGpuTemperature(), dynamicColors);
                case MetricId.GcAllocation: return GcAllocationValue(dynamicColors);
                case MetricId.GcCollections: return GcCollectionsValue(dynamicColors);
                case MetricId.DrawCalls: return RenderStatValue(_renderStats.DrawCalls, dynamicColors);
                case MetricId.Batches: return RenderStatValue(_renderStats.Batches, dynamicColors);
                case MetricId.SetPassCalls: return RenderStatValue(_renderStats.SetPassCalls, dynamicColors);
                case MetricId.Triangles: return RenderStatValue(_renderStats.Triangles, dynamicColors);
                case MetricId.Asw: return AswValue(dynamicColors);
                case MetricId.Battery: return BatteryValue(HardwareInfo.GetHeadsetBattery(), dynamicColors);
                case MetricId.Resolution: return ResolutionValue(dynamicColors);
                case MetricId.ResolutionHeight: return ResolutionHeightValue(dynamicColors);
                case MetricId.ResolutionWidth: return ResolutionWidthValue(dynamicColors);
                case MetricId.CpuUsage: return PercentValue(HardwareStats.GetCpuUsage(), dynamicColors);
                case MetricId.GpuUsage: return PercentValue(HardwareStats.GetGpuUsage(), dynamicColors);
                case MetricId.MemoryAvailable: return AvailableMemoryValue(dynamicColors);
                case MetricId.RamTotal: return BytesValue(HardwareStats.GetTotalRam(), dynamicColors ? Palette.Cyan : Palette.Value);
                case MetricId.RamUsed: return RamUsedValue(dynamicColors);
                case MetricId.RamUsage: return RamUsageValue(dynamicColors);
                case MetricId.VramTotal: return BytesValue(HardwareStats.GetTotalVram(), dynamicColors ? Palette.Cyan : Palette.Value);
                case MetricId.VramUsed: return VramUsedValue(dynamicColors);
                case MetricId.VramUsage: return VramUsageValue(dynamicColors);
                case MetricId.CpuName: return Value(HardwareStats.GetCpuName(), dynamicColors ? Palette.Cyan : Palette.Value);
                case MetricId.GpuName: return Value(HardwareStats.GetGpuName(), dynamicColors ? Palette.Cyan : Palette.Value);
                case MetricId.CpuCores: return Value(Environment.ProcessorCount.ToString(CultureInfo.InvariantCulture), dynamicColors ? Palette.Cyan : Palette.Value);
                case MetricId.SystemTime: return Value(DateTime.Now.ToString("HH:mm:ss"), dynamicColors ? Palette.Text : Palette.Value);
                case MetricId.Session: return Value(FormatDuration(Time.realtimeSinceStartup - _sessionStart), dynamicColors ? Palette.Text : Palette.Value);
                case MetricId.PlayerId: return Value(GetPlayerId(), dynamicColors ? Palette.Cyan : Palette.Value);
                case MetricId.Patches: return Value(GetPatchCount(), dynamicColors ? Palette.Orange : Palette.Value);
                case MetricId.CpuClock: return ClockValue(HardwareStats.GetCpuClockMhz(), dynamicColors);
                case MetricId.GpuClock: return ClockValue(HardwareStats.GetGpuClockMhz(), dynamicColors);
                case MetricId.CosmeticsOwned: return CosmeticsOwnedValue(dynamicColors);
                case MetricId.CosmeticsEquipped: return CosmeticsEquippedValue(dynamicColors);
                case MetricId.Rgb: return RgbValue();
                case MetricId.GameVersion: return Value(GetGameVersion(), dynamicColors ? Palette.Cyan : Palette.Value);
                default: return NotAvailable;
            }
        }

        private static MetricValue CountValue(int count, bool dynamic)
        {
            return new MetricValue(count.ToString(CultureInfo.InvariantCulture),
                dynamic ? Palette.Cyan : Palette.Value);
        }

        private MetricValue LobbyCountValue(int count, bool dynamic)
        {
            if (!IsInRoom())
            {
                return NotAvailable;
            }
            return CountValue(count, dynamic);
        }

        private static string FormatDistance(float meters)
        {
            if (meters >= 1000f)
            {
                return (meters / 1000f).ToString("0.0", CultureInfo.InvariantCulture) + "KM";
            }
            return Mathf.RoundToInt(meters).ToString(CultureInfo.InvariantCulture) + "M";
        }

        private MetricValue SurvivalValue(bool dynamic)
        {
            if (!IsInRoom())
            {
                return NotAvailable;
            }

            bool? taggedSide = LocalTaggedSide();
            if (!taggedSide.HasValue || taggedSide.Value)
            {
                return NotAvailable;
            }

            return new MetricValue(FormatDuration(_survivalSeconds),
                dynamic ? Palette.Green : Palette.Value);
        }

        // Whether the local player is currently on the tagging side
        // (it/infected/frozen/hunter). Null when not in a tag-based
        // mode with a determinable state. Survival time accumulates
        // only while this is false (runner/hunted/safe).
        private bool? LocalTaggedSide()
        {
            try
            {
                GorillaGameManager manager = GorillaGameManager.instance;
                if (manager == null)
                {
                    return null;
                }

                GameModeType type = manager.GameType();
                if (!IsTagGameMode(type))
                {
                    return null;
                }

                NetPlayer local = GetLocalPlayer();
                if (local == null)
                {
                    return null;
                }

                VRRig rig = VRRig.LocalRig;
                if (rig != null && rig.IsFrozen)
                {
                    return true;
                }

                if (type == GameModeType.FreezeTag)
                {
                    GorillaFreezeTagManager freeze = manager as GorillaFreezeTagManager;
                    if (freeze != null)
                    {
                        return freeze.IsFrozen(local);
                    }
                }

                if (type == GameModeType.Infection || type == GameModeType.InfectionCompetitive ||
                    type == GameModeType.SuperInfect)
                {
                    GorillaTagManager tag = manager as GorillaTagManager;
                    if (tag != null)
                    {
                        return tag.IsInfected(local) ||
                               (tag.currentIt != null && tag.currentIt.ActorNumber == local.ActorNumber);
                    }
                }

                if (type == GameModeType.HuntDown)
                {
                    GorillaHuntManager hunt = manager as GorillaHuntManager;
                    if (hunt != null)
                    {
                        return !ContainsPlayer(hunt.currentHunted, local);
                    }
                }

                return manager.LocalIsTagged(local);
            }
            catch
            {
                return null;
            }
        }

        private static Vector3? TryGetPlayerPosition()
        {
            try
            {
                GTPlayer player = GTPlayer.Instance;
                if (player != null)
                {
                    return player.transform.position;
                }
            }
            catch
            {
                // ignored
            }

            return null;
        }

        private static MetricValue Value(string text, Color color)
        {
            if (string.IsNullOrEmpty(text))
            {
                return NotAvailable;
            }
            return new MetricValue(text, color);
        }

        private MetricValue GroundedValue(bool dynamic)
        {
            GTPlayer player = GTPlayer.Instance;
            if (player == null)
            {
                return NotAvailable;
            }

            bool grounded;
            try
            {
                grounded = player.BodyOnGround || player.IsGroundedHand || player.IsGroundedButt;
            }
            catch
            {
                return NotAvailable;
            }

            if (!dynamic)
            {
                return new MetricValue(grounded ? "TRUE" : "FALSE", Palette.Value);
            }
            return new MetricValue(grounded ? "TRUE" : "FALSE", grounded ? Palette.Green : Palette.Muted);
        }

        private MetricValue StatusValue(bool dynamic)
        {
            string status = GetStatus();
            if (status == "N/A")
            {
                return NotAvailable;
            }
            if (!dynamic)
            {
                return new MetricValue(status, Palette.Value);
            }

            Color color;
            switch (status)
            {
                case "RUNNER":
                case "SAFE":
                case "TARGET":
                case "HUNTER":
                    color = Palette.Green;
                    break;
                case "INFECTED":
                case "TAGGED":
                case "HUNTED":
                    color = Palette.Orange;
                    break;
                case "IT":
                case "FROZEN":
                    color = Palette.Red;
                    break;
                default:
                    color = Palette.Text;
                    break;
            }
            return new MetricValue(status, color);
        }

        private MetricValue FreezeValue(bool dynamic)
        {
            string text = GetFreeze();
            if (text == "N/A")
            {
                return NotAvailable;
            }
            if (!dynamic)
            {
                return new MetricValue(text, Palette.Value);
            }
            return new MetricValue(text, text == "READY" ? Palette.Green : Palette.Red);
        }

        private MetricValue AliveValue(bool dynamic)
        {
            string text = GetAlive();
            if (text == "N/A")
            {
                return NotAvailable;
            }
            if (!dynamic)
            {
                return new MetricValue(text, Palette.Value);
            }

            Color color = Palette.Green;
            int slash = text.IndexOf('/');
            if (slash > 0)
            {
                int alive;
                if (int.TryParse(text.Substring(0, slash), out alive) && alive <= 0)
                {
                    color = Palette.Red;
                }
            }
            return new MetricValue(text, color);
        }

        private MetricValue PingValue(bool dynamic)
        {
            if (!IsInRoom())
            {
                return NotAvailable;
            }

            int ping;
            try
            {
                ping = PhotonNetwork.GetPing();
            }
            catch
            {
                return NotAvailable;
            }

            string text = ping.ToString(CultureInfo.InvariantCulture) + "MS";
            if (!dynamic)
            {
                return new MetricValue(text, Palette.Value);
            }
            return new MetricValue(text, ping <= 60 ? Palette.Green : (ping <= 120 ? Palette.Yellow : Palette.Red));
        }

        private MetricValue LossValue(bool dynamic)
        {
            if (!IsInRoom())
            {
                return NotAvailable;
            }

            int variance;
            try
            {
                var client = PhotonNetwork.NetworkingClient;
                if (client == null || client.LoadBalancingPeer == null)
                {
                    return NotAvailable;
                }
                variance = client.LoadBalancingPeer.RoundTripTimeVariance;
            }
            catch
            {
                return NotAvailable;
            }

            string text = variance.ToString(CultureInfo.InvariantCulture) + "MS";
            if (!dynamic)
            {
                return new MetricValue(text, Palette.Value);
            }
            return new MetricValue(text, variance <= 5 ? Palette.Green : (variance <= 15 ? Palette.Yellow : Palette.Red));
        }

        // Shared FPS/Hz colour bands: <=59 red, 60-71 amber, >=72 green.
        private static Color FpsHzColor(int value)
        {
            return value <= 59 ? Palette.Red : (value <= 71 ? Palette.Yellow : Palette.Green);
        }

        private string GetCurrentMasterClientName()
        {
            if (!IsInRoom())
            {
                return "N/A";
            }

            try
            {
                NetworkSystem ns = NetworkSystem.Instance;
                if (ns != null && ns.IsMasterClient)
                {
                    string local = GetName();
                    if (local != "N/A")
                    {
                        return local;
                    }
                }
            }
            catch
            {
                // ignored
            }

            try
            {
                var master = PhotonNetwork.MasterClient;
                if (master != null && !string.IsNullOrEmpty(master.NickName))
                {
                    return master.NickName.ToUpperInvariant();
                }
            }
            catch
            {
                // ignored
            }

            try
            {
                var players = PhotonNetwork.PlayerList;
                if (players != null)
                {
                    for (int i = 0; i < players.Length; i++)
                    {
                        var player = players[i];
                        if (player != null && player.IsMasterClient && !string.IsNullOrEmpty(player.NickName))
                        {
                            return player.NickName.ToUpperInvariant();
                        }
                    }
                }
            }
            catch
            {
                // ignored
            }

            return "N/A";
        }

        private MetricValue MasterClientValue(bool dynamic)
        {
            if (!IsInRoom())
            {
                return NotAvailable;
            }

            bool master;
            try
            {
                master = NetworkSystem.Instance != null && NetworkSystem.Instance.IsMasterClient;
            }
            catch
            {
                return NotAvailable;
            }

            if (!dynamic)
            {
                return new MetricValue(master ? "TRUE" : "FALSE", Palette.Value);
            }
            return new MetricValue(master ? "TRUE" : "FALSE", master ? Palette.Green : Palette.Muted);
        }

        private MetricValue ModsValue(bool dynamic)
        {
            if (!IsInRoom())
            {
                return NotAvailable;
            }

            bool modded = IsModdedLobby();
            if (!dynamic)
            {
                return new MetricValue(modded ? "TRUE" : "FALSE", Palette.Value);
            }
            return new MetricValue(modded ? "TRUE" : "FALSE", modded ? Palette.Orange : Palette.Green);
        }

        private MetricValue FpsValue(bool dynamic)
        {
            if (_fps <= 0f)
            {
                return NotAvailable;
            }

            int fps = Mathf.RoundToInt(_fps);
            if (!dynamic)
            {
                return new MetricValue(fps.ToString(CultureInfo.InvariantCulture), Palette.Value);
            }
            return new MetricValue(fps.ToString(CultureInfo.InvariantCulture), FpsHzColor(fps));
        }

        private MetricValue HzValue(bool dynamic)
        {
            float hz = HardwareInfo.GetRefreshRate();
            if (hz <= 0f)
            {
                return NotAvailable;
            }

            int rounded = Mathf.RoundToInt(hz);
            string text = rounded.ToString(CultureInfo.InvariantCulture);
            return new MetricValue(text, dynamic ? FpsHzColor(rounded) : Palette.Value);
        }

        private MetricValue FrameTimeValue(bool dynamic)
        {
            if (_frameTimeMs <= 0f)
            {
                return NotAvailable;
            }

            string text = _frameTimeMs.ToString("0.0", CultureInfo.InvariantCulture);
            return new MetricValue(text, FrameTimeColor(_frameTimeMs, dynamic));
        }

        private MetricValue GpuFrameTimeValue(bool dynamic)
        {
            if (_gpuFrameTimeMs <= 0f)
            {
                return NotAvailable;
            }

            string text = _gpuFrameTimeMs.ToString("0.0", CultureInfo.InvariantCulture);
            return new MetricValue(text, FrameTimeColor(_gpuFrameTimeMs, dynamic));
        }

        private MetricValue CpuFrameTimeValue(bool dynamic)
        {
            float ms = _cpuFrameTimeMs > 0f ? _cpuFrameTimeMs : _frameTimeMs;
            if (ms <= 0f)
            {
                return NotAvailable;
            }

            string text = ms.ToString("0.0", CultureInfo.InvariantCulture);
            return new MetricValue(text, FrameTimeColor(ms, dynamic));
        }

        private MetricValue FrameVarianceValue(bool dynamic)
        {
            if (_frameSampleCount < 2)
            {
                return NotAvailable;
            }

            double mean = _frameSampleSum / _frameSampleCount;
            double variance = _frameSampleSumSq / _frameSampleCount - mean * mean;
            if (variance < 0.0)
            {
                variance = 0.0;
            }

            double deviation = Math.Sqrt(variance);
            string text = deviation.ToString("0.00", CultureInfo.InvariantCulture);
            if (!dynamic)
            {
                return new MetricValue(text, Palette.Value);
            }

            Color color = deviation < 2.0 ? Palette.Green : (deviation < 5.0 ? Palette.Yellow : Palette.Red);
            return new MetricValue(text, color);
        }

        private MetricValue DroppedFramesValue(bool dynamic)
        {
            string text = _droppedFrames.ToString(CultureInfo.InvariantCulture);
            if (!dynamic)
            {
                return new MetricValue(text, Palette.Value);
            }

            float ratio = _totalFrames > 0 ? _droppedFrames / (float)_totalFrames : 0f;
            Color color = _droppedFrames == 0 ? Palette.Green : (ratio <= 0.02f ? Palette.Yellow : Palette.Red);
            return new MetricValue(text, color);
        }

        private static MetricValue TemperatureValue(float celsius, bool dynamic)
        {
            if (celsius <= -1f || celsius >= 150f)
            {
                return NotAvailable;
            }

            int rounded = Mathf.RoundToInt(celsius);
            string text = rounded.ToString(CultureInfo.InvariantCulture) + "C";
            if (!dynamic)
            {
                return new MetricValue(text, Palette.Value);
            }

            return new MetricValue(text, rounded < 70 ? Palette.Green : (rounded < 85 ? Palette.Yellow : Palette.Red));
        }

        private MetricValue GcAllocationValue(bool dynamic)
        {
            if (!_gcAllocationValid)
            {
                return NotAvailable;
            }

            string text = _gcKbPerFrame.ToString("0.0", CultureInfo.InvariantCulture) + "KB";
            if (!dynamic)
            {
                return new MetricValue(text, Palette.Value);
            }

            return new MetricValue(text, _gcKbPerFrame <= 64f ? Palette.Green : (_gcKbPerFrame <= 256f ? Palette.Yellow : Palette.Red));
        }

        private MetricValue GcCollectionsValue(bool dynamic)
        {
            string text = _gcCollections.ToString(CultureInfo.InvariantCulture);
            return new MetricValue(text, dynamic ? Palette.Cyan : Palette.Value);
        }

        private MetricValue RenderStatValue(long value, bool dynamic)
        {
            if (value < 0)
            {
                return NotAvailable;
            }

            string text = FormatCount(value);
            return new MetricValue(text, dynamic ? Palette.Cyan : Palette.Value);
        }

        private static string FormatCount(long value)
        {
            if (value >= 10000000L)
            {
                return (value / 1000000.0).ToString("0.0", CultureInfo.InvariantCulture) + "M";
            }
            if (value >= 1000000L)
            {
                return (value / 1000000.0).ToString("0.00", CultureInfo.InvariantCulture) + "M";
            }
            if (value >= 10000L)
            {
                return (value / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + "K";
            }
            return value.ToString(CultureInfo.InvariantCulture);
        }

        private static Color FrameTimeColor(float ms, bool dynamic)
        {
            if (!dynamic)
            {
                return Palette.Value;
            }

            float hz = HardwareInfo.GetRefreshRate();
            float target = hz > 0f ? 1000f / hz : 11.11f;
            return ms <= target * 1.15f ? Palette.Green : (ms <= target * 1.6f ? Palette.Yellow : Palette.Red);
        }

        public void Dispose()
        {
            if (Active == this)
            {
                Active = null;
            }
        }

        private MetricValue AswValue(bool dynamic)
        {
            int state = HardwareInfo.GetAswState();
            if (state < 0)
            {
                return NotAvailable;
            }

            string text = state == 1 ? "ON" : "OFF";
            if (!dynamic)
            {
                return new MetricValue(text, Palette.Value);
            }
            return new MetricValue(text, state == 1 ? Palette.Cyan : Palette.Muted);
        }

        private static MetricValue BatteryValue(float percent, bool dynamic)
        {
            if (percent < 0f)
            {
                return NotAvailable;
            }

            int rounded = Mathf.Clamp(Mathf.RoundToInt(percent), 0, 100);
            string text = rounded.ToString(CultureInfo.InvariantCulture) + "%";
            if (!dynamic)
            {
                return new MetricValue(text, Palette.Value);
            }
            return new MetricValue(text, rounded >= 50 ? Palette.Green : (rounded >= 20 ? Palette.Yellow : Palette.Red));
        }

        private static MetricValue ResolutionValue(bool dynamic)
        {
            int width;
            int height;
            HardwareInfo.GetEyeResolution(out width, out height);
            if (width <= 0 || height <= 0)
            {
                return NotAvailable;
            }
            return new MetricValue(
                width.ToString(CultureInfo.InvariantCulture) + "x" + height.ToString(CultureInfo.InvariantCulture),
                dynamic ? Palette.Cyan : Palette.Value);
        }

        private static MetricValue ResolutionWidthValue(bool dynamic)
        {
            int width;
            int height;
            HardwareInfo.GetEyeResolution(out width, out height);
            if (width <= 0 || height <= 0)
            {
                return NotAvailable;
            }
            return new MetricValue(width.ToString(CultureInfo.InvariantCulture),
                dynamic ? Palette.Cyan : Palette.Value);
        }

        private static MetricValue ResolutionHeightValue(bool dynamic)
        {
            int width;
            int height;
            HardwareInfo.GetEyeResolution(out width, out height);
            if (width <= 0 || height <= 0)
            {
                return NotAvailable;
            }
            return new MetricValue(height.ToString(CultureInfo.InvariantCulture),
                dynamic ? Palette.Cyan : Palette.Value);
        }

        private static MetricValue PercentValue(float percent, bool dynamic)
        {
            if (percent < 0f)
            {
                return NotAvailable;
            }

            int rounded = Mathf.Clamp(Mathf.RoundToInt(percent), 0, 100);
            string text = rounded.ToString(CultureInfo.InvariantCulture) + "%";
            if (!dynamic)
            {
                return new MetricValue(text, Palette.Value);
            }
            return new MetricValue(text, rounded < 50 ? Palette.Green : (rounded < 80 ? Palette.Yellow : Palette.Red));
        }

        private static MetricValue AvailableMemoryValue(bool dynamic)
        {
            ulong total = HardwareStats.GetTotalRam();
            ulong available = HardwareStats.GetAvailableRam();
            if (total == 0)
            {
                return NotAvailable;
            }

            string text = FormatBytes(available);
            if (!dynamic)
            {
                return new MetricValue(text, Palette.Value);
            }

            double ratio = available / (double)total;
            return new MetricValue(text, ratio > 0.3 ? Palette.Green : (ratio > 0.15 ? Palette.Yellow : Palette.Red));
        }

        private static MetricValue RamUsedValue(bool dynamic)
        {
            ulong total = HardwareStats.GetTotalRam();
            ulong available = HardwareStats.GetAvailableRam();
            if (total == 0 || available > total)
            {
                return NotAvailable;
            }
            return BytesValue(total - available, dynamic ? Palette.Cyan : Palette.Value);
        }

        private static MetricValue RamUsageValue(bool dynamic)
        {
            ulong total = HardwareStats.GetTotalRam();
            ulong available = HardwareStats.GetAvailableRam();
            if (total == 0 || available > total)
            {
                return NotAvailable;
            }

            float percent = (float)((total - available) / (double)total * 100.0);
            return PercentValue(percent, dynamic);
        }

        private static MetricValue VramUsedValue(bool dynamic)
        {
            if (HardwareStats.GetTotalVram() == 0)
            {
                return NotAvailable;
            }

            ulong used;
            if (!HardwareStats.TryGetUsedVram(out used))
            {
                return NotAvailable;
            }

            return new MetricValue(FormatBytes(used), dynamic ? Palette.Cyan : Palette.Value);
        }

        private static MetricValue VramUsageValue(bool dynamic)
        {
            ulong total = HardwareStats.GetTotalVram();
            ulong used;
            if (total == 0 || !HardwareStats.TryGetUsedVram(out used))
            {
                return NotAvailable;
            }

            float percent = (float)(used / (double)total * 100.0);
            return PercentValue(percent, dynamic);
        }

        private static MetricValue ClockValue(float mhz, bool dynamic)
        {
            if (mhz <= 0f)
            {
                return NotAvailable;
            }

            string text = (mhz / 1000f).ToString("0.00", CultureInfo.InvariantCulture) + "GHZ";
            return new MetricValue(text, dynamic ? Palette.Cyan : Palette.Value);
        }

        private MetricValue CosmeticsOwnedValue(bool dynamic)
        {
            try
            {
                CosmeticsController controller = CosmeticsController.instance;
                if (controller == null || controller.unlockedCosmetics == null)
                {
                    return NotAvailable;
                }

                float now = Time.unscaledTime;
                if (_ownedCosmeticsCount < 0 || now - _ownedCosmeticsStamp >= 5f)
                {
                    _ownedCosmeticsStamp = now;
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    for (int i = 0; i < controller.unlockedCosmetics.Count; i++)
                    {
                        CosmeticsController.CosmeticItem item = controller.unlockedCosmetics[i];
                        if (!item.isNullItem && !string.IsNullOrEmpty(item.itemName))
                        {
                            seen.Add(item.itemName);
                        }
                    }
                    _ownedCosmeticsCount = seen.Count;
                }

                return new MetricValue(_ownedCosmeticsCount.ToString(CultureInfo.InvariantCulture),
                    dynamic ? Palette.Cyan : Palette.Value);
            }
            catch
            {
                return NotAvailable;
            }
        }

        private static MetricValue CosmeticsEquippedValue(bool dynamic)
        {
            try
            {
                CosmeticsController controller = CosmeticsController.instance;
                if (controller == null || controller.currentWornSet == null ||
                    controller.currentWornSet.items == null)
                {
                    return NotAvailable;
                }

                int count = 0;
                CosmeticsController.CosmeticItem[] items = controller.currentWornSet.items;
                for (int i = 0; i < items.Length; i++)
                {
                    CosmeticsController.CosmeticItem item = items[i];
                    if (!item.isNullItem && !string.IsNullOrEmpty(item.itemName))
                    {
                        count++;
                    }
                }

                return new MetricValue(count.ToString(CultureInfo.InvariantCulture),
                    dynamic ? Palette.Green : Palette.Value);
            }
            catch
            {
                return NotAvailable;
            }
        }

        private static MetricValue RgbValue()
        {
            try
            {
                VRRig rig = VRRig.LocalRig;
                if (rig == null || !rig.colorInitialized)
                {
                    return NotAvailable;
                }

                Color color = rig.playerColor;
                int r = Mathf.Clamp(Mathf.RoundToInt(color.r * 9f), 0, 9);
                int g = Mathf.Clamp(Mathf.RoundToInt(color.g * 9f), 0, 9);
                int b = Mathf.Clamp(Mathf.RoundToInt(color.b * 9f), 0, 9);
                string text = r.ToString(CultureInfo.InvariantCulture) + ", " +
                              g.ToString(CultureInfo.InvariantCulture) + ", " +
                              b.ToString(CultureInfo.InvariantCulture);
                return new MetricValue(text, new Color(color.r, color.g, color.b, 1f));
            }
            catch
            {
                return NotAvailable;
            }
        }

        private static MetricValue BytesValue(ulong bytes, Color color)
        {
            if (bytes == 0)
            {
                return NotAvailable;
            }
            return new MetricValue(FormatBytes(bytes), color);
        }

        private static string FormatBytes(ulong bytes)
        {
            if (bytes >= 1073741824UL)
            {
                double gb = bytes / 1073741824.0;
                return gb >= 100.0
                    ? gb.ToString("0", CultureInfo.InvariantCulture) + "G"
                    : gb.ToString("0.0", CultureInfo.InvariantCulture) + "G";
            }

            double mb = bytes / 1048576.0;
            return mb.ToString("0", CultureInfo.InvariantCulture) + "M";
        }

        private static string GetGameVersion()
        {
            try
            {
                string version = Application.version;
                if (!string.IsNullOrEmpty(version))
                {
                    return version.Trim().ToUpperInvariant();
                }
            }
            catch
            {
                // ignored
            }

            return "N/A";
        }

        private static string GetName()
        {
            try
            {
                NetworkSystem ns = NetworkSystem.Instance;
                if (ns != null)
                {
                    NetPlayer local = ns.LocalPlayer;
                    if (local != null && !string.IsNullOrEmpty(local.NickName))
                    {
                        return local.NickName.ToUpperInvariant();
                    }
                }
            }
            catch
            {
                // ignored
            }

            try
            {
                GorillaComputer computer = GorillaComputer.instance;
                if (computer != null)
                {
                    object saved = ReflectionUtil.GetInstanceField(computer, "savedName");
                    string name = saved as string;
                    if (!string.IsNullOrEmpty(name))
                    {
                        return name.ToUpperInvariant();
                    }
                }
            }
            catch
            {
                // ignored
            }

            return "N/A";
        }

        private static string GetPosition()
        {
            try
            {
                GTPlayer player = GTPlayer.Instance;
                if (player == null)
                {
                    return "N/A";
                }

                Vector3 p = player.transform.position;
                return Mathf.RoundToInt(p.x).ToString(CultureInfo.InvariantCulture) + ", " +
                       Mathf.RoundToInt(p.y).ToString(CultureInfo.InvariantCulture) + ", " +
                       Mathf.RoundToInt(p.z).ToString(CultureInfo.InvariantCulture);
            }
            catch
            {
                return "N/A";
            }
        }

        private static string GetRotation()
        {
            Transform head = null;

            try
            {
                GorillaTagger tagger = GorillaTagger.Instance;
                if (tagger != null && tagger.headCollider != null)
                {
                    head = tagger.headCollider.transform;
                }
            }
            catch
            {
                // ignored
            }

            if (head == null)
            {
                try
                {
                    GTPlayer player = GTPlayer.Instance;
                    if (player != null && player.mainCamera != null)
                    {
                        head = player.mainCamera.transform;
                    }
                }
                catch
                {
                    // ignored
                }
            }

            if (head == null)
            {
                try
                {
                    Camera main = Camera.main;
                    if (main != null)
                    {
                        head = main.transform;
                    }
                }
                catch
                {
                    // ignored
                }
            }

            if (head == null)
            {
                return "N/A";
            }

            Vector3 euler = head.eulerAngles;
            return Mathf.RoundToInt(Mathf.DeltaAngle(0f, euler.x)).ToString(CultureInfo.InvariantCulture) + ", " +
                   Mathf.RoundToInt(Mathf.DeltaAngle(0f, euler.y)).ToString(CultureInfo.InvariantCulture) + ", " +
                   Mathf.RoundToInt(Mathf.DeltaAngle(0f, euler.z)).ToString(CultureInfo.InvariantCulture);
        }

        private static Vector3 GetVelocity()
        {
            try
            {
                GTPlayer player = GTPlayer.Instance;
                return player != null ? player.InstantaneousVelocity : Vector3.zero;
            }
            catch
            {
                return Vector3.zero;
            }
        }

        private static float GetHandSpeed(bool left)
        {
            try
            {
                ControllerInputPoller poller = ControllerInputPoller.instance;
                if (poller == null)
                {
                    return 0f;
                }
                return left ? poller.leftVelocity.magnitude : poller.rightVelocity.magnitude;
            }
            catch
            {
                return 0f;
            }
        }

        private static string GetMaterial()
        {
            try
            {
                GTPlayer player = GTPlayer.Instance;
                if (player != null)
                {
                    string direct = MaterialNameAt(player.currentMaterialIndex);
                    if (direct != null)
                    {
                        return direct;
                    }

                    RaycastHit hit;
                    Vector3 origin = player.transform.position + Vector3.up * 0.4f;
                    if (Physics.Raycast(origin, Vector3.down, out hit, 6f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        GorillaSurfaceOverride surface = hit.collider.GetComponentInParent<GorillaSurfaceOverride>();
                        if (surface != null)
                        {
                            string name = MaterialNameAt(surface.overrideIndex);
                            if (name != null)
                            {
                                return name;
                            }
                        }
                    }
                }
            }
            catch
            {
                // ignored
            }

            return "DEFAULT";
        }

        private static string MaterialNameAt(int index)
        {
            try
            {
                GTPlayer player = GTPlayer.Instance;
                if (player == null || index < 0)
                {
                    return null;
                }

                var data = player.materialData;
                if (data == null || index >= data.Count)
                {
                    return null;
                }

                string name = data[index].matName;
                if (string.IsNullOrEmpty(name))
                {
                    return null;
                }

                name = name.Replace('_', ' ').Trim().ToUpperInvariant();
                return name.Length == 0 ? null : name;
            }
            catch
            {
                return null;
            }
        }

        private static string GetStatus()
        {
            try
            {
                GorillaGameManager manager = GorillaGameManager.instance;
                NetPlayer local = GetLocalPlayer();
                if (manager == null || local == null)
                {
                    return "N/A";
                }

                VRRig localRig = VRRig.LocalRig;
                if (localRig != null && localRig.IsFrozen)
                {
                    return "FROZEN";
                }

                GameModeType type = manager.GameType();

                if (type == GameModeType.FreezeTag)
                {
                    GorillaFreezeTagManager freeze = manager as GorillaFreezeTagManager;
                    if (freeze != null)
                    {
                        if (freeze.IsFrozen(local))
                        {
                            return "FROZEN";
                        }
                        if (freeze.IsInfected(local))
                        {
                            return "INFECTED";
                        }
                        return "RUNNER";
                    }
                }

                if (type == GameModeType.Infection || type == GameModeType.InfectionCompetitive || type == GameModeType.SuperInfect)
                {
                    GorillaTagManager tag = manager as GorillaTagManager;
                    if (tag != null)
                    {
                        if (tag.currentIt != null && tag.currentIt.ActorNumber == local.ActorNumber)
                        {
                            return "IT";
                        }
                        if (tag.IsInfected(local))
                        {
                            return "INFECTED";
                        }
                        return "RUNNER";
                    }
                }

                if (type == GameModeType.HuntDown)
                {
                    GorillaHuntManager hunt = manager as GorillaHuntManager;
                    if (hunt != null)
                    {
                        if (ContainsPlayer(hunt.currentHunted, local))
                        {
                            return "HUNTED";
                        }
                        if (ContainsPlayer(hunt.currentTarget, local))
                        {
                            return "TARGET";
                        }
                        return "HUNTER";
                    }
                }

                if (type == GameModeType.Casual || type == GameModeType.SuperCasual)
                {
                    return "SAFE";
                }

                if (manager.LocalIsTagged(local))
                {
                    return "TAGGED";
                }
                return "RUNNER";
            }
            catch
            {
                return "N/A";
            }
        }

        private static bool IsTagGameMode(GameModeType type)
        {
            switch (type)
            {
                case GameModeType.Casual:
                case GameModeType.Infection:
                case GameModeType.HuntDown:
                case GameModeType.Ambush:
                case GameModeType.FreezeTag:
                case GameModeType.Ghost:
                case GameModeType.Custom:
                case GameModeType.Guardian:
                case GameModeType.PropHunt:
                case GameModeType.InfectionCompetitive:
                case GameModeType.SuperInfect:
                case GameModeType.SuperCasual:
                    return true;
                default:
                    return false;
            }
        }

        private static string GetFreeze()
        {
            try
            {
                // Tag modes apply a local Frozen (tag cooldown) or Slowed
                // (freeze/slow effect) status. It is the common timer across
                // Infection, Hunt, Ambush, Freeze Tag, Ghost, Prop Hunt,
                // Casual, Guardian, and custom tag modes.
                GorillaTagger tagger = GorillaTagger.Instance;
                if (tagger != null &&
                    (tagger.currentStatus == GorillaTagger.StatusEffect.Frozen ||
                     tagger.currentStatus == GorillaTagger.StatusEffect.Slowed))
                {
                    float statusRemaining = tagger.statusEndTime - Time.time;
                    if (statusRemaining > 0f)
                    {
                        return statusRemaining.ToString("0.0", CultureInfo.InvariantCulture) + "S";
                    }
                }

                GorillaGameManager manager = GorillaGameManager.instance;
                if (manager == null || !IsTagGameMode(manager.GameType()))
                {
                    return "N/A";
                }

                GorillaFreezeTagManager freeze = manager as GorillaFreezeTagManager;
                if (freeze == null)
                {
                    return "READY";
                }

                NetPlayer local = GetLocalPlayer();
                if (local == null)
                {
                    return "N/A";
                }

                if (!freeze.IsFrozen(local))
                {
                    return "READY";
                }

                float duration = freeze.freezeDuration;
                float elapsed = 0f;

                float stamp;
                if (freeze.currentFrozen != null && freeze.currentFrozen.TryGetValue(local, out stamp))
                {
                    elapsed = Mathf.Max(0f, Time.time - stamp);
                }

                if (duration <= 0f)
                {
                    return "FROZEN";
                }

                float remaining = Mathf.Max(0f, duration - elapsed);
                return remaining.ToString("0.0", CultureInfo.InvariantCulture) + "S";
            }
            catch
            {
                return "N/A";
            }
        }

        private static string GetShinyRocks()
        {
            try
            {
                CosmeticsController controller = CosmeticsController.instance;
                if (controller == null)
                {
                    return "N/A";
                }

                int balance = controller.CurrencyBalance;
                return balance < 0 ? "N/A" : balance.ToString(CultureInfo.InvariantCulture);
            }
            catch
            {
                return "N/A";
            }
        }

        private static string GetRoom()
        {
            if (!IsInRoom())
            {
                return "N/A";
            }
            string room = SafeRoomName();
            return string.IsNullOrEmpty(room) ? "N/A" : room.ToUpperInvariant();
        }

        private static string GetLobby()
        {
            if (!IsInRoom())
            {
                return "N/A";
            }

            try
            {
                return NetworkSystem.Instance.SessionIsPrivate ? "PRIVATE" : "PUBLIC";
            }
            catch
            {
                return "N/A";
            }
        }

        private static string GetRegion()
        {
            if (!IsInRoom())
            {
                return "N/A";
            }

            try
            {
                string region = NetworkSystem.Instance.CurrentRegion;
                if (string.IsNullOrEmpty(region))
                {
                    return "N/A";
                }

                string lower = region.ToLowerInvariant();
                if (lower.StartsWith("us", StringComparison.Ordinal)) return "NA";
                if (lower.StartsWith("eu", StringComparison.Ordinal)) return "EU";
                if (lower.StartsWith("asia", StringComparison.Ordinal) || lower == "as") return "AS";
                if (lower.StartsWith("au", StringComparison.Ordinal)) return "AU";
                if (lower.StartsWith("jp", StringComparison.Ordinal)) return "JP";
                if (lower.StartsWith("sa", StringComparison.Ordinal)) return "SA";
                if (lower.StartsWith("ca", StringComparison.Ordinal)) return "CA";
                if (lower.StartsWith("kr", StringComparison.Ordinal)) return "KR";
                if (lower.StartsWith("in", StringComparison.Ordinal)) return "IN";
                return region.ToUpperInvariant();
            }
            catch
            {
                return "N/A";
            }
        }

        private static string GetQueue()
        {
            try
            {
                GorillaComputer computer = GorillaComputer.instance;
                if (computer == null)
                {
                    return "N/A";
                }

                string queue = ReflectionUtil.GetInstanceField(computer, "currentQueue") as string;
                if (string.IsNullOrEmpty(queue))
                {
                    return "N/A";
                }
                return queue.ToUpperInvariant();
            }
            catch
            {
                return "N/A";
            }
        }

        private static string GetGameMode()
        {
            try
            {
                GorillaGameManager manager = GorillaGameManager.instance;
                if (manager != null)
                {
                    string mode = manager.GameModeName();
                    if (!string.IsNullOrEmpty(mode))
                    {
                        return mode.ToUpperInvariant();
                    }
                }
            }
            catch
            {
                // ignored
            }

            try
            {
                NetworkSystem ns = NetworkSystem.Instance;
                if (ns != null && !string.IsNullOrEmpty(ns.GameModeString))
                {
                    return ns.GameModeString.ToUpperInvariant();
                }
            }
            catch
            {
                // ignored
            }

            return "N/A";
        }

        private static string GetMap()
        {
            try
            {
                ZoneManagement zones = ZoneManagement.instance;
                if (zones != null && zones.activeZones != null && zones.activeZones.Count > 0)
                {
                    for (int i = 0; i < zones.activeZones.Count; i++)
                    {
                        GTZone zone = zones.activeZones[i];
                        if (zone != GTZone.none)
                        {
                            return ZoneName(zone);
                        }
                    }
                }
            }
            catch
            {
                // ignored
            }

            try
            {
                string scene = SceneManager.GetActiveScene().name;
                if (string.IsNullOrEmpty(scene) || scene.IndexOf("loading", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    scene.IndexOf("gorilla tag", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return "N/A";
                }
                return scene.ToUpperInvariant();
            }
            catch
            {
                return "N/A";
            }
        }

        private static string ZoneName(GTZone zone)
        {
            switch (zone)
            {
                case GTZone.Metropolis: return "METROPOLIS";
                case GTZone.cityWithSkyJungle: return "CITY + SKY JUNGLE";
                case GTZone.skyJungle: return "SKY JUNGLE";
                case GTZone.cityNoBuildings: return "CITY (NO BUILDINGS)";
                case GTZone.customMaps: return "CUSTOM MAP";
                case GTZone.monkeBlocks:
                case GTZone.monkeBlocksShared:
                case GTZone.monkeBlocksFeaturedA:
                case GTZone.monkeBlocksFeaturedB: return "MONKE BLOCKS";
                case GTZone.ghostReactor:
                case GTZone.ghostReactorTunnel:
                case GTZone.ghostReactorDrill: return "GHOST REACTOR";
                default:
                    return SplitPascal(zone.ToString());
            }
        }

        private static string SplitPascal(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return "N/A";
            }

            var sb = new StringBuilder(text.Length + 8);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (i > 0 && char.IsUpper(c) && (char.IsLower(text[i - 1]) || (i + 1 < text.Length && char.IsLower(text[i + 1]))))
                {
                    sb.Append(' ');
                }
                sb.Append(c);
            }
            return sb.ToString().ToUpperInvariant();
        }

        private static string GetPlayersInRoom()
        {
            if (!IsInRoom())
            {
                return "N/A";
            }

            try
            {
                return NetworkSystem.Instance.RoomPlayerCount.ToString(CultureInfo.InvariantCulture);
            }
            catch
            {
                return "N/A";
            }
        }

        private static string GetAlive()
        {
            if (!IsInRoom())
            {
                return "N/A";
            }

            try
            {
                NetworkSystem ns = NetworkSystem.Instance;
                int total = ns.RoomPlayerCount;
                if (total <= 0)
                {
                    return "N/A";
                }

                GorillaGameManager manager = GorillaGameManager.instance;
                if (manager == null)
                {
                    return total.ToString(CultureInfo.InvariantCulture) + "/" + total.ToString(CultureInfo.InvariantCulture);
                }

                var taggedIds = new HashSet<int>();
                GorillaFreezeTagManager freeze = manager as GorillaFreezeTagManager;
                if (freeze != null)
                {
                    AddTagged(taggedIds, freeze.currentInfected);
                    if (freeze.currentFrozen != null)
                    {
                        foreach (NetPlayer player in freeze.currentFrozen.Keys)
                        {
                            AddTagged(taggedIds, player);
                        }
                    }
                }
                else
                {
                    GorillaTagManager tag = manager as GorillaTagManager;
                    if (tag != null)
                    {
                        AddTagged(taggedIds, tag.currentInfected);
                        AddTagged(taggedIds, tag.currentIt);
                    }
                    else
                    {
                        GorillaHuntManager hunt = manager as GorillaHuntManager;
                        if (hunt != null)
                        {
                            AddTagged(taggedIds, hunt.currentHunted);
                        }
                    }
                }

                int alive = Mathf.Clamp(total - taggedIds.Count, 0, total);
                return alive.ToString(CultureInfo.InvariantCulture) + "/" + total.ToString(CultureInfo.InvariantCulture);
            }
            catch
            {
                return "N/A";
            }
        }

        private static void AddTagged(HashSet<int> set, List<NetPlayer> players)
        {
            if (players == null)
            {
                return;
            }

            for (int i = 0; i < players.Count; i++)
            {
                AddTagged(set, players[i]);
            }
        }

        private static void AddTagged(HashSet<int> set, NetPlayer player)
        {
            if (player == null)
            {
                return;
            }

            int id = player.ActorNumber;
            set.Add(id != 0 ? id : player.GetHashCode());
        }

        private static bool ContainsPlayer(List<NetPlayer> players, NetPlayer player)
        {
            if (players == null || player == null)
            {
                return false;
            }

            for (int i = 0; i < players.Count; i++)
            {
                NetPlayer candidate = players[i];
                if (candidate != null && candidate.ActorNumber == player.ActorNumber)
                {
                    return true;
                }
            }

            return false;
        }

        private string GetTimeInLobby()
        {
            if (!IsInRoom() || _lobbyStart <= 0f)
            {
                return "N/A";
            }
            return FormatDuration(Time.realtimeSinceStartup - _lobbyStart);
        }

        private static string GetPlayerId()
        {
            string userId = null;

            try
            {
                NetworkSystem ns = NetworkSystem.Instance;
                if (ns != null)
                {
                    int id = ns.LocalPlayerID;
                    if (id <= 0 && ns.LocalPlayer != null)
                    {
                        id = ns.LocalPlayer.ActorNumber;
                    }
                    if (id > 0)
                    {
                        return id.ToString(CultureInfo.InvariantCulture);
                    }

                    try
                    {
                        userId = ns.GetMyUserID();
                    }
                    catch
                    {
                        // ignored
                    }
                }
            }
            catch
            {
                // ignored
            }

            if (string.IsNullOrEmpty(userId))
            {
                try
                {
                    PlayFabAuthenticator auth = PlayFabAuthenticator.instance;
                    if (auth != null)
                    {
                        userId = auth.GetPlayFabPlayerId();
                        if (string.IsNullOrEmpty(userId))
                        {
                            userId = auth.GetUserID();
                        }
                    }
                }
                catch
                {
                    // ignored
                }
            }

            if (string.IsNullOrEmpty(userId))
            {
                try
                {
                    userId = PhotonNetwork.LocalPlayer.UserId;
                }
                catch
                {
                    // ignored
                }
            }

            if (string.IsNullOrEmpty(userId))
            {
                return "N/A";
            }

            userId = userId.Trim();
            if (userId.Length > 26)
            {
                userId = userId.Substring(0, 24) + "..";
            }
            return userId;
        }

        private string GetPatchCount()
        {
            float now = Time.realtimeSinceStartup;
            if (_patchCount < 0 || now - _patchStamp > 5f)
            {
                _patchStamp = now;
                try
                {
                    _patchCount = Harmony.GetAllPatchedMethods().Count();
                }
                catch
                {
                    _patchCount = -1;
                }
            }
            return _patchCount < 0 ? "N/A" : _patchCount.ToString(CultureInfo.InvariantCulture);
        }

        private bool IsModdedLobby()
        {
            float now = Time.realtimeSinceStartup;
            string room = SafeRoomName();
            if (now - _modsStamp < 1f && string.Equals(room, _modsCacheRoom, StringComparison.Ordinal))
            {
                return _modsCached;
            }

            _modsStamp = now;
            _modsCacheRoom = room;
            _modsCached = false;

            try
            {
                NetworkSystem ns = NetworkSystem.Instance;
                if (ns == null || !ns.InRoom)
                {
                    return false;
                }

                string gameMode = ns.GameModeString ?? "";
                if (gameMode.IndexOf("MODDED", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _modsCached = true;
                    return true;
                }

                GorillaGameManager manager = GorillaGameManager.instance;
                if (manager != null)
                {
                    try
                    {
                        if (manager.GameType() == GameModeType.Custom)
                        {
                            _modsCached = true;
                            return true;
                        }
                    }
                    catch
                    {
                        // ignored
                    }
                }

                var photonRoom = PhotonNetwork.CurrentRoom;
                if (photonRoom != null && photonRoom.CustomProperties != null)
                {
                    foreach (DictionaryEntry entry in photonRoom.CustomProperties)
                    {
                        string key = entry.Key != null ? entry.Key.ToString() : "";
                        string value = entry.Value != null ? entry.Value.ToString() : "";
                        if (ContainsModMarker(key) || ContainsModMarker(value))
                        {
                            _modsCached = true;
                            return true;
                        }
                    }
                }
            }
            catch
            {
                // ignored
            }

            return false;
        }

        private static bool ContainsModMarker(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }
            return text.IndexOf("utilla", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("gorillalibrary", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("gllib", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("modded", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsInRoom()
        {
            try
            {
                NetworkSystem ns = NetworkSystem.Instance;
                return ns != null && ns.InRoom;
            }
            catch
            {
                return false;
            }
        }

        private static string SafeRoomName()
        {
            try
            {
                NetworkSystem ns = NetworkSystem.Instance;
                return ns != null ? ns.RoomName : null;
            }
            catch
            {
                return null;
            }
        }

        private static NetPlayer GetLocalPlayer()
        {
            try
            {
                NetworkSystem ns = NetworkSystem.Instance;
                return ns != null ? ns.LocalPlayer : null;
            }
            catch
            {
                return null;
            }
        }

        private static string FormatSpeed(float value)
        {
            return value.ToString("0.0", CultureInfo.InvariantCulture);
        }

        private static string FormatSignedSpeed(float value)
        {
            return value.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture);
        }

        public static string FormatDuration(float seconds)
        {
            int total = Mathf.Max(0, Mathf.FloorToInt(seconds));
            int h = total / 3600;
            int m = (total % 3600) / 60;
            int s = total % 60;
            return h.ToString("00", CultureInfo.InvariantCulture) + ":" +
                   m.ToString("00", CultureInfo.InvariantCulture) + ":" +
                   s.ToString("00", CultureInfo.InvariantCulture);
        }
    }
}
