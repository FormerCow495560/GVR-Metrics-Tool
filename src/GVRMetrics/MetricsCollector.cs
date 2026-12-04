using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using GorillaGameModes;
using GorillaLocomotion;
using GorillaNetworking;
using GorillaTagScripts;
using HarmonyLib;
using Photon.Pun;
using UnityEngine;
using UnityEngine.SceneManagement;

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
        private readonly float _sessionStart;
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

        private static readonly MetricValue NotAvailable = new MetricValue("N/A", Palette.Muted);

        public MetricsCollector(Settings settings)
        {
            _settings = settings;
            _sessionStart = Time.realtimeSinceStartup;
        }

        public float CurrentFps
        {
            get { return _fps; }
        }

        public float CurrentFrameTime
        {
            get { return _frameTimeMs; }
        }

        public float MaxVelocity
        {
            get { return _maxVelocity; }
        }

        public void ResetCounters()
        {
            _maxVelocity = 0f;
            _lobbyStart = Time.realtimeSinceStartup;
            _fpsWindowTime = 0f;
            _fpsWindowFrames = 0;
        }

        public void UpdateFrame()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f)
            {
                dt = 0.0001f;
            }

            bool needFps = _settings.Enabled.Contains(MetricId.Fps) ||
                           (_settings.Data.Graphs && _settings.Data.GraphFps);
            bool needFrameTime = _settings.Enabled.Contains(MetricId.FrameTime) ||
                                 (_settings.Data.Graphs && _settings.Data.GraphFrameTime);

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

            if (_settings.Enabled.Contains(MetricId.MaxVelocity))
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
                }
            }
            else
            {
                _lastRoom = null;
                _lobbyStart = 0f;
            }
            _lastInRoom = inRoom;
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
                case MetricId.Mods: return ModsValue(dynamicColors);
                case MetricId.Fps: return FpsValue(dynamicColors);
                case MetricId.Hz: return HzValue(dynamicColors);
                case MetricId.FrameTime: return FrameTimeValue(dynamicColors);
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
                default: return NotAvailable;
            }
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
            return new MetricValue(fps.ToString(CultureInfo.InvariantCulture), fps >= 72 ? Palette.Green : (fps >= 45 ? Palette.Yellow : Palette.Red));
        }

        private MetricValue HzValue(bool dynamic)
        {
            float hz = HardwareInfo.GetRefreshRate();
            if (hz <= 0f)
            {
                return NotAvailable;
            }

            string text = Mathf.RoundToInt(hz).ToString(CultureInfo.InvariantCulture);
            return new MetricValue(text, dynamic ? Palette.Cyan : Palette.Value);
        }

        private MetricValue FrameTimeValue(bool dynamic)
        {
            if (_frameTimeMs <= 0f)
            {
                return NotAvailable;
            }

            string text = _frameTimeMs.ToString("0.0", CultureInfo.InvariantCulture);
            if (!dynamic)
            {
                return new MetricValue(text, Palette.Value);
            }

            float hz = HardwareInfo.GetRefreshRate();
            float target = hz > 0f ? 1000f / hz : 11.11f;
            return new MetricValue(text, _frameTimeMs <= target * 1.15f ? Palette.Green : (_frameTimeMs <= target * 1.6f ? Palette.Yellow : Palette.Red));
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

                if (_ownedCosmeticsCount <= 0)
                {
                    return NotAvailable;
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
