using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using BepInEx;
using UnityEngine;

namespace GVRMetrics
{
    [Serializable]
    public sealed class PresetData
    {
        public string Name;
        public string[] Metrics;
        public bool HasLayout;
        public string Anchor;
        public string WristHand;
        public int MaxMetricsPerColumn;
        public float OffsetX;
        public float OffsetY;
        public float Pitch;
        public float Yaw;
        public float Distance;
        public float TextScale;
        public float BgOpacity;
        public float PollInterval;
        public float GraphScale;
        public int GraphSamples;
        public int MaxGraphsPerColumn;
        public bool FixedRollLock;
        public bool Shadow;
        public bool TextOutline;
        public bool DynamicColors;
        public bool Graphs;
        public bool GraphFps;
        public bool GraphFrameTime;
        public bool GraphPing;
        public bool GraphGpuFrameTime;
        public bool GraphCpuFrameTime;
        public bool GraphVelocity;
        public bool GraphGcAllocation;
        public bool GraphCpuUsage;
        public bool GraphGpuUsage;
        public bool OverlayEnabled;
        public bool ShowHeader;
        public int SortMode;
    }

    [Serializable]
    public sealed class SettingsData
    {
        public int SettingsVersion;
        public bool OverlayEnabled = true;
        public bool ShowHeader = true;
        public string Anchor = "FIXED";
        public string WristHand = "LEFT";
        public int MaxMetricsPerColumn = 10;
        public float OffsetX;
        public float OffsetY;
        public float Pitch;
        public float Yaw;
        public float Distance = 1f;
        public float TextScale = 1f;
        public float BgOpacity = 0.35f;
        public bool Shadow = true;
        public bool TextOutline;
        public bool FixedRollLock;
        public bool DynamicColors = true;
        public float PollInterval = 0.25f;
        public int SortMode;
        public bool Graphs = true;
        public bool GraphFps = true;
        public bool GraphFrameTime = true;
        public bool GraphPing = true;
        public bool GraphGpuFrameTime;
        public bool GraphCpuFrameTime;
        public bool GraphVelocity;
        public bool GraphGcAllocation;
        public bool GraphCpuUsage;
        public bool GraphGpuUsage;
        public float GraphScale = 1f;
        public int GraphSamples = 120;
        public int MaxGraphsPerColumn = 3;
        public string[] EnabledMetrics;
        public PresetData[] Presets;
    }

    public sealed class Settings
    {
        public readonly SettingsData Data;
        public readonly HashSet<string> EnabledMetricsSet = new HashSet<string>();
        public readonly string FilePath;

        private static readonly string[] ValidAnchors =
        {
            "FIXED", "SPACE", "WRIST"
        };

        private static readonly string[] MinimalMetrics =
        {
            "Name", "Velocity", "Status", "Room", "GameMode", "Fps", "Ping", "SystemTime"
        };

        // Competitive set documented in the README: identity, position and
        // speeds, lobby state, and the core performance numbers.
        private static readonly string[] CompMetrics =
        {
            "Name", "Position",
            "Velocity", "MaxVelocity", "HVelocity", "VVelocity", "LVelocity", "RVelocity",
            "Grounded", "Status", "Freeze",
            "Room", "Lobby", "Region", "Queue", "GameMode", "Map",
            "PlayersInRoom", "Alive", "TimeInLobby", "Ping", "Loss", "MasterClient", "Mods",
            "Fps", "Hz", "FrameTime", "Battery", "SystemTime"
        };

        private const int CustomSlotCount = 3;

        // Older builds wrote display labels into settings instead of enum
        // names. Map them so saved selections are not lost on upgrade.
        private static readonly Dictionary<string, MetricId> LegacyMetricNames =
            new Dictionary<string, MetricId>(StringComparer.OrdinalIgnoreCase)
            {
                { "GFT", MetricId.GpuFrameTime },
                { "CFT", MetricId.CpuFrameTime },
                { "FTV", MetricId.FrameTimeVariance },
                { "DROP", MetricId.DroppedFrames },
                { "CTemp", MetricId.CpuTemperature },
                { "GTemp", MetricId.GpuTemperature },
                { "GCALLOC", MetricId.GcAllocation },
                { "GCCOL", MetricId.GcCollections },
                { "DRAWS", MetricId.DrawCalls },
                { "BATCH", MetricId.Batches },
                { "SPC", MetricId.SetPassCalls },
                { "TRIS", MetricId.Triangles },
                { "MCL", MetricId.MasterClient },
                { "MASTER CLIENT", MetricId.MasterClient },
                { "MODS", MetricId.Mods },
                { "MODDED LOBBY", MetricId.Mods }
            };

        public Settings()
        {
            Data = new SettingsData();
            FilePath = Path.Combine(Paths.ConfigPath, "GVRMetrics", "settings.json");
            Load();
        }

        // Kept as an alias so the collector always reads the live set. The
        // previous copy silently diverged from EnabledMetricsSet.
        public HashSet<string> Enabled
        {
            get { return EnabledMetricsSet; }
        }

        // Text rendering effect: 0 = SOLID (no shadow), 1 = SHADOW,
        // 2 = OUTLINE. Stored as the legacy Shadow bool plus
        // TextOutline so older settings files keep working.
        public int TextEffect
        {
            get { return Data.TextOutline ? 2 : (Data.Shadow ? 1 : 0); }
            set
            {
                int mode = Mathf.Clamp(value, 0, 2);
                Data.TextOutline = mode == 2;
                Data.Shadow = mode != 0;
            }
        }

        public void Load()
        {
            bool isNew = !File.Exists(FilePath);
            try
            {
                string dir = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                if (File.Exists(FilePath))
                {
                    string json = File.ReadAllText(FilePath);
                    if (!string.IsNullOrEmpty(json))
                    {
                        JsonUtility.FromJsonOverwrite(json, Data);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[GVRMetrics] Could not read settings: " + ex.Message);
            }

            bool migrated = isNew;
            if (isNew)
            {
                // Brand-new installs start with the minimal metric set.
                Data.SettingsVersion = 6;
            }

            // Populate the live set before any migration can call Save(), and
            // never auto-add metrics that were not in the saved file.
            LoadEnabledMetrics();

            // A version 4 file can predate the wrist/column fields. Force a
            // save after Clamp fills their defaults so they persist.
            bool needsV4Defaults = Data.SettingsVersion >= 6 &&
                (string.IsNullOrEmpty(Data.WristHand) || Data.MaxMetricsPerColumn <= 0);

            if (Data.SettingsVersion < 1)
            {
                Data.Graphs = true;
                if (!Data.GraphFps && !Data.GraphFrameTime && !Data.GraphPing)
                {
                    Data.GraphFps = true;
                }
                Data.SettingsVersion = 1;
                migrated = true;
            }

            if (Data.SettingsVersion < 2)
            {
                // Enabled.Add(MetricId.Rotation);
                Data.SettingsVersion = 2;
                migrated = true;
            }

            if (Data.SettingsVersion < 3)
            {
                // Enabled.Add(MetricId.Resolution);
                // Enabled.Add(MetricId.ResolutionHeight);
                // Enabled.Add(MetricId.ResolutionWidth);
                // Enabled.Add(MetricId.CpuUsage);
                // Enabled.Add(MetricId.GpuUsage);
                // Enabled.Add(MetricId.MemoryAvailable);
                // Enabled.Add(MetricId.RamTotal);
                // Enabled.Add(MetricId.RamUsed);
                // Enabled.Add(MetricId.RamUsage);
                // Enabled.Add(MetricId.VramTotal);
                // Enabled.Add(MetricId.VramUsed);
                // Enabled.Add(MetricId.VramUsage);
                // Enabled.Add(MetricId.CpuName);
                // Enabled.Add(MetricId.GpuName);
                // Enabled.Add(MetricId.CpuCores);
                // Enabled.Add(MetricId.SystemTime);
                Data.SettingsVersion = 3;
                migrated = true;
            }

            if (Data.SettingsVersion < 4)
            {
                // 1.3.1 adds wrist hand selection and per-column row limits.
                // Existing metric selections and layout values are preserved.
                Data.SettingsVersion = 4;
                migrated = true;
            }

            if (Data.SettingsVersion < 5)
            {
                // v1.0 adds current CPU/GPU clocks, cosmetic counts, and the player color code.
                // Enabled.Add(MetricId.CpuClock);
                // Enabled.Add(MetricId.GpuClock);
                // Enabled.Add(MetricId.CosmeticsOwned);
                // Enabled.Add(MetricId.CosmeticsEquipped);
                // Enabled.Add(MetricId.Rgb);
                Data.SettingsVersion = 5;
                migrated = true;
            }

            if (Data.SettingsVersion < 6)
            {
                // v1.1 adds frame timing, thermal, GC, and render statistics.
                // DO NOT auto-add metrics here - user preference respected.
                Data.SettingsVersion = 6;
                migrated = true;
            }

            if (needsV4Defaults)
            {
                migrated = true;
            }

            if (migrated)
            {
                Save();
            }
        }

        private void LoadEnabledMetrics()
        {
            EnabledMetricsSet.Clear();

            string[] saved = Data.EnabledMetrics;
            if (saved == null)
            {
                // Older files had no selection array. Fall back to the core
                // set rather than silently showing every metric.
                for (int i = 0; i < MinimalMetrics.Length; i++)
                {
                    EnabledMetricsSet.Add(MinimalMetrics[i]);
                }
                return;
            }

            for (int i = 0; i < saved.Length; i++)
            {
                string name = saved[i];
                if (string.IsNullOrEmpty(name))
                {
                    continue;
                }

                MetricId id;
                if (TryResolveMetric(name, out id))
                {
                    // Normalise to the enum spelling and drop duplicates.
                    EnabledMetricsSet.Add(id.ToString());
                }
            }

            if (EnabledMetricsSet.Count == 0 && saved.Length > 0)
            {
                // The file named metrics but none of them resolved (renamed
                // or corrupt entries). Repair with the core set instead of
                // showing an empty overlay forever. A deliberately empty
                // array (saved.Length == 0, e.g. after NONE) is respected
                // and stays empty.
                for (int i = 0; i < MinimalMetrics.Length; i++)
                {
                    EnabledMetricsSet.Add(MinimalMetrics[i]);
                }
            }
        }

        private static bool TryResolveMetric(string name, out MetricId id)
        {
            if (Enum.TryParse(name, true, out id) && Enum.IsDefined(typeof(MetricId), id))
            {
                return true;
            }

            if (LegacyMetricNames.TryGetValue(name, out id))
            {
                return true;
            }

            for (int i = 0; i < MetricCatalog.All.Length; i++)
            {
                if (string.Equals(MetricCatalog.All[i].Label, name, StringComparison.OrdinalIgnoreCase))
                {
                    id = MetricCatalog.All[i].Id;
                    return true;
                }
            }

            id = default(MetricId);
            return false;
        }

        public void Save()
        {
            try
            {
                Clamp();

                var names = new List<string>(EnabledMetricsSet.Count);
                for (int i = 0; i < EnabledMetricsSet.Count; i++)
                {
                    names.Add(EnabledMetricsSet.ElementAt(i));
                }
                Data.EnabledMetrics = names.ToArray();

                string dir = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                File.WriteAllText(FilePath, JsonUtility.ToJson(Data, true));
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[GVRMetrics] Could not save settings: " + ex.Message);
            }
        }

        public void Clamp()
        {
            if (string.Equals(Data.Anchor, "CENTER", StringComparison.OrdinalIgnoreCase))
            {
                Data.Anchor = "FIXED";
            }
            if (Array.IndexOf(ValidAnchors, Data.Anchor) < 0)
            {
                Data.Anchor = "FIXED";
            }

            Data.WristHand = string.Equals(Data.WristHand, "RIGHT", StringComparison.OrdinalIgnoreCase)
                ? "RIGHT"
                : "LEFT";
            Data.MaxMetricsPerColumn = Data.MaxMetricsPerColumn <= 0
                ? 10
                : Mathf.Clamp(Data.MaxMetricsPerColumn, 1, 20);
            Data.OffsetX = Mathf.Clamp(Data.OffsetX, -2f, 2f);
            Data.OffsetY = Mathf.Clamp(Data.OffsetY, -2f, 2f);
            Data.Pitch = Mathf.Clamp(Data.Pitch, -89f, 89f);
            Data.Yaw = Mathf.Repeat(Data.Yaw, 360f);
            Data.Distance = Mathf.Clamp(Data.Distance, 0.10f, 4f);
            Data.TextScale = Mathf.Clamp(Data.TextScale, 0.10f, 4f);
            Data.BgOpacity = Mathf.Clamp(Data.BgOpacity, 0f, 1f);
            Data.PollInterval = Mathf.Clamp(Data.PollInterval, 0.1f, 2f);
            Data.GraphScale = Mathf.Clamp(Data.GraphScale, 0.5f, 2f);
            Data.GraphSamples = Data.GraphSamples <= 0 ? 120 : Mathf.Clamp(Data.GraphSamples, 50, 200);
            Data.MaxGraphsPerColumn = Data.MaxGraphsPerColumn <= 0 ? 3 : Mathf.Clamp(Data.MaxGraphsPerColumn, 1, 5);
            Data.SortMode = Mathf.Clamp(Data.SortMode, 0, 2);
        }

        public MetricId[] GetSortedIds()
        {
            var ids = new List<MetricId>();
            foreach (string s in EnabledMetricsSet)
            {
                if (Enum.TryParse<MetricId>(s, true, out MetricId id))
                {
                    ids.Add(id);
                }
            }

            switch (Data.SortMode)
            {
                case 1:
                    ids.Sort((a, b) =>
                    {
                        MetricDef da = MetricCatalog.Get(a);
                        MetricDef db = MetricCatalog.Get(b);
                        int byCategory = string.CompareOrdinal(da.Category, db.Category);
                        return byCategory != 0 ? byCategory : da.SpecOrder.CompareTo(db.SpecOrder);
                    });
                    break;

                case 2:
                    ids.Sort((a, b) => MetricCatalog.Get(a).SpecOrder.CompareTo(MetricCatalog.Get(b).SpecOrder));
                    break;

                default:
                    ids.Sort((a, b) => string.CompareOrdinal(MetricCatalog.Get(a).Label, MetricCatalog.Get(b).Label));
                    break;
            }

            return ids.ToArray();
        }

        public bool IsEnabled(string metricId)
        {
            return EnabledMetricsSet.Contains(metricId);
        }

        public void Toggle(string metricId)
        {
            if (!EnabledMetricsSet.Contains(metricId))
            {
                EnabledMetricsSet.Add(metricId);
            }
            else
            {
                EnabledMetricsSet.Remove(metricId);
            }
        }

        public void SetAll(bool on)
        {
            EnabledMetricsSet.Clear();
            if (on)
            {
                EnableAllMetrics();
            }
            // With on == false the selection stays empty: NONE means no
            // metrics. ResetAll() seeds the minimal set explicitly.
        }

        private void EnableAllMetrics()
        {
            MetricId[] all = MetricCatalog.AllIds();
            for (int i = 0; i < all.Length; i++)
            {
                EnabledMetricsSet.Add(all[i].ToString());
            }
        }

        public void ResetLayout()
        {
            Data.Anchor = "FIXED";
            Data.WristHand = "LEFT";
            Data.MaxMetricsPerColumn = 10;
            Data.OffsetX = 0f;
            Data.OffsetY = 0f;
            Data.Pitch = 0f;
            Data.Yaw = 0f;
            Data.Distance = 1f;
            Data.TextScale = 1f;
            Data.BgOpacity = 0.35f;
            Data.Shadow = true;
            Data.DynamicColors = true;
            Data.PollInterval = 0.25f;
            Data.GraphScale = 1f;
            Data.GraphSamples = 120;
            Data.MaxGraphsPerColumn = 3;
            Data.SortMode = 0;
            Data.Graphs = true;
            Data.GraphFps = true;
            Data.GraphFrameTime = true;
            Data.GraphPing = true;
            Data.GraphGpuFrameTime = false;
            Data.GraphCpuFrameTime = false;
            Data.GraphVelocity = false;
            Data.GraphGcAllocation = false;
            Data.GraphCpuUsage = false;
            Data.GraphGpuUsage = false;
            Data.TextOutline = false;
            Data.FixedRollLock = false;
            Data.OverlayEnabled = true;
            Data.ShowHeader = true;
        }

        public void ResetAll()
        {
            ResetLayout();
            EnabledMetricsSet.Clear();
            for (int i = 0; i < MinimalMetrics.Length; i++)
            {
                EnabledMetricsSet.Add(MinimalMetrics[i]);
            }
        }

        private void ApplyPresetLayout(int maxMetricsPerColumn)
        {
            Data.Anchor = "FIXED";
            Data.WristHand = "LEFT";
            Data.MaxMetricsPerColumn = maxMetricsPerColumn;
            Data.OffsetX = 0f;
            Data.OffsetY = 0f;
            Data.Pitch = 0f;
            Data.Yaw = 0f;
            Data.Distance = 1f;
            Data.TextScale = 1f;
            Data.BgOpacity = 0.35f;
            Data.Shadow = true;
            Data.DynamicColors = true;
            Data.PollInterval = 0.25f;
            Data.GraphScale = 1f;
            Data.GraphSamples = 120;
            Data.MaxGraphsPerColumn = 3;
            Data.SortMode = 0;
            Data.Graphs = true;
            Data.GraphFps = true;
            Data.GraphFrameTime = true;
            Data.GraphPing = true;
            Data.GraphGpuFrameTime = false;
            Data.GraphCpuFrameTime = false;
            Data.GraphVelocity = false;
            Data.GraphGcAllocation = false;
            Data.GraphCpuUsage = false;
            Data.GraphGpuUsage = false;
            Data.TextOutline = false;
            Data.FixedRollLock = false;
            Data.OverlayEnabled = true;
            Data.ShowHeader = true;
        }

        private void SetEnabledMetrics(string[] metrics)
        {
            EnabledMetricsSet.Clear();
            for (int i = 0; i < metrics.Length; i++)
            {
                EnabledMetricsSet.Add(metrics[i]);
            }
        }

        /// <summary>
        /// Applies a built-in preset (MINIMAL/COMP/FULL) or a custom slot
        /// (CUSTOM 1..3). Returns false without changing anything when the
        /// name is unknown or the custom slot has never been saved, so a
        /// bad preset can never silently wipe the current selection.
        /// </summary>
        public bool ApplyPreset(string presetName)
        {
            if (string.IsNullOrEmpty(presetName))
            {
                return false;
            }

            switch (presetName)
            {
                case "MINIMAL":
                    ApplyPresetLayout(10);
                    SetEnabledMetrics(MinimalMetrics);
                    break;

                case "COMP":
                    ApplyPresetLayout(10);
                    SetEnabledMetrics(CompMetrics);
                    break;

                case "FULL":
                    ApplyPresetLayout(20);
                    EnabledMetricsSet.Clear();
                    EnableAllMetrics();
                    break;

                default:
                    int slot;
                    if (TryParseCustomSlot(presetName, out slot))
                    {
                        return ApplyCustomSlot(slot);
                    }
                    return false;
            }

            Data.SettingsVersion = 6;
            return true;
        }

        private static bool TryParseCustomSlot(string presetName, out int slotIndex)
        {
            slotIndex = -1;
            if (presetName == null || !presetName.StartsWith("CUSTOM", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string suffix = presetName.Substring("CUSTOM".Length).Trim();
            int number;
            if (!int.TryParse(suffix, out number) || number < 1 || number > CustomSlotCount)
            {
                return false;
            }

            slotIndex = number - 1;
            return true;
        }

        public bool HasCustomSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= CustomSlotCount || Data.Presets == null ||
                slotIndex >= Data.Presets.Length)
            {
                return false;
            }

            PresetData preset = Data.Presets[slotIndex];
            // A snapshot written by SaveCustomSlot always carries its metric
            // list (possibly empty) and its layout. Default instances
            // created by an old file have neither.
            return preset != null && (preset.Metrics != null || preset.HasLayout);
        }

        public bool SaveCustomSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= CustomSlotCount)
            {
                return false;
            }

            Clamp();

            var preset = new PresetData();
            preset.Name = "CUSTOM " + (slotIndex + 1);
            preset.HasLayout = true;

            // Store the selection in catalog order so the file is stable
            // across saves (HashSet iteration order is not).
            MetricId[] all = MetricCatalog.AllIds();
            var metrics = new List<string>();
            for (int i = 0; i < all.Length; i++)
            {
                string name = all[i].ToString();
                if (EnabledMetricsSet.Contains(name))
                {
                    metrics.Add(name);
                }
            }
            preset.Metrics = metrics.ToArray();

            CopyLayoutToPreset(preset);

            if (Data.Presets == null || Data.Presets.Length < CustomSlotCount)
            {
                var resized = new PresetData[CustomSlotCount];
                if (Data.Presets != null)
                {
                    Array.Copy(Data.Presets, resized, Math.Min(Data.Presets.Length, CustomSlotCount));
                }
                Data.Presets = resized;
            }

            Data.Presets[slotIndex] = preset;
            Save();
            return true;
        }

        private void CopyLayoutToPreset(PresetData preset)
        {
            preset.Anchor = Data.Anchor;
            preset.WristHand = Data.WristHand;
            preset.MaxMetricsPerColumn = Data.MaxMetricsPerColumn;
            preset.OffsetX = Data.OffsetX;
            preset.OffsetY = Data.OffsetY;
            preset.Pitch = Data.Pitch;
            preset.Yaw = Data.Yaw;
            preset.Distance = Data.Distance;
            preset.TextScale = Data.TextScale;
            preset.BgOpacity = Data.BgOpacity;
            preset.PollInterval = Data.PollInterval;
            preset.GraphScale = Data.GraphScale;
            preset.GraphSamples = Data.GraphSamples;
            preset.MaxGraphsPerColumn = Data.MaxGraphsPerColumn;
            preset.Shadow = Data.Shadow;
            preset.TextOutline = Data.TextOutline;
            preset.FixedRollLock = Data.FixedRollLock;
            preset.DynamicColors = Data.DynamicColors;
            preset.Graphs = Data.Graphs;
            preset.GraphFps = Data.GraphFps;
            preset.GraphFrameTime = Data.GraphFrameTime;
            preset.GraphPing = Data.GraphPing;
            preset.GraphGpuFrameTime = Data.GraphGpuFrameTime;
            preset.GraphCpuFrameTime = Data.GraphCpuFrameTime;
            preset.GraphVelocity = Data.GraphVelocity;
            preset.GraphGcAllocation = Data.GraphGcAllocation;
            preset.GraphCpuUsage = Data.GraphCpuUsage;
            preset.GraphGpuUsage = Data.GraphGpuUsage;
            preset.OverlayEnabled = Data.OverlayEnabled;
            preset.ShowHeader = Data.ShowHeader;
            preset.SortMode = Data.SortMode;
        }

        private bool ApplyCustomSlot(int slotIndex)
        {
            if (!HasCustomSlot(slotIndex))
            {
                return false;
            }

            PresetData preset = Data.Presets[slotIndex];

            EnabledMetricsSet.Clear();
            string[] metrics = preset.Metrics;
            if (metrics != null)
            {
                for (int i = 0; i < metrics.Length; i++)
                {
                    MetricId id;
                    if (!string.IsNullOrEmpty(metrics[i]) && TryResolveMetric(metrics[i], out id))
                    {
                        EnabledMetricsSet.Add(id.ToString());
                    }
                }

                if (EnabledMetricsSet.Count == 0 && metrics.Length > 0)
                {
                    // Stored names no longer resolve; mirror the load-time
                    // repair instead of applying an accidental empty set.
                    for (int i = 0; i < MinimalMetrics.Length; i++)
                    {
                        EnabledMetricsSet.Add(MinimalMetrics[i]);
                    }
                }
            }

            if (preset.HasLayout)
            {
                Data.Anchor = preset.Anchor;
                Data.WristHand = preset.WristHand;
                Data.MaxMetricsPerColumn = preset.MaxMetricsPerColumn;
                Data.OffsetX = preset.OffsetX;
                Data.OffsetY = preset.OffsetY;
                Data.Pitch = preset.Pitch;
                Data.Yaw = preset.Yaw;
                Data.Distance = preset.Distance;
                Data.TextScale = preset.TextScale;
                Data.BgOpacity = preset.BgOpacity;
                Data.PollInterval = preset.PollInterval;
                Data.GraphScale = preset.GraphScale;
                Data.GraphSamples = preset.GraphSamples;
                Data.MaxGraphsPerColumn = preset.MaxGraphsPerColumn;
                Data.Shadow = preset.Shadow;
                Data.TextOutline = preset.TextOutline;
                Data.FixedRollLock = preset.FixedRollLock;
                Data.DynamicColors = preset.DynamicColors;
                Data.Graphs = preset.Graphs;
                Data.GraphFps = preset.GraphFps;
                Data.GraphFrameTime = preset.GraphFrameTime;
                Data.GraphPing = preset.GraphPing;
                Data.GraphGpuFrameTime = preset.GraphGpuFrameTime;
                Data.GraphCpuFrameTime = preset.GraphCpuFrameTime;
                Data.GraphVelocity = preset.GraphVelocity;
                Data.GraphGcAllocation = preset.GraphGcAllocation;
                Data.GraphCpuUsage = preset.GraphCpuUsage;
                Data.GraphGpuUsage = preset.GraphGpuUsage;
                Data.OverlayEnabled = preset.OverlayEnabled;
                Data.ShowHeader = preset.ShowHeader;
                Data.SortMode = preset.SortMode;
            }

            Data.SettingsVersion = 6;
            return true;
        }
    }
}