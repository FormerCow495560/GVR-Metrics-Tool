using System;
using System.Collections.Generic;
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
        public bool Shadow;
        public bool DynamicColors;
        public bool Graphs;
        public bool GraphFps;
        public bool GraphFrameTime;
        public bool GraphPing;
        public bool OverlayEnabled;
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
        public bool DynamicColors = true;
        public float PollInterval = 0.25f;
        public int SortMode;
        public bool Graphs = true;
        public bool GraphFps = true;
        public bool GraphFrameTime = true;
        public bool GraphPing = true;
        public float GraphScale = 1f;
        public string[] EnabledMetrics;
        public PresetData[] Presets;
    }

    public sealed class Settings
    {
        public const string DefaultPreset = "FULL";

        private const int CurrentSettingsVersion = 5;

        public readonly SettingsData Data;
        public readonly HashSet<MetricId> Enabled = new HashSet<MetricId>();
        public readonly string FilePath;

        private static readonly string[] ValidAnchors =
        {
            "FIXED", "SPACE", "WRIST"
        };

        private static readonly MetricId[] MinimalMetrics =
        {
            MetricId.Name,
            MetricId.Velocity,
            MetricId.Status,
            MetricId.Room,
            MetricId.GameMode,
            MetricId.Fps,
            MetricId.Ping,
            MetricId.SystemTime
        };

        public Settings()
        {
            Data = new SettingsData();
            FilePath = Path.Combine(Paths.ConfigPath, "GVRMetrics", "settings.json");
            Load();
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
                Data.SettingsVersion = CurrentSettingsVersion;
            }

            // A version 4 file can predate the wrist/column fields. Force a
            // save after Clamp fills their defaults so they persist.
            bool needsV4Defaults = Data.SettingsVersion >= CurrentSettingsVersion &&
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

            EnsurePresets();
            Clamp();

            Enabled.Clear();
            if (Data.EnabledMetrics == null)
            {
                for (int i = 0; i < MinimalMetrics.Length; i++)
                {
                    Enabled.Add(MinimalMetrics[i]);
                }
            }
            else
            {
                for (int i = 0; i < Data.EnabledMetrics.Length; i++)
                {
                    MetricId id;
                    if (TryParseMetric(Data.EnabledMetrics[i], out id))
                    {
                        Enabled.Add(id);
                    }
                }
            }

            if (Data.SettingsVersion < 2)
            {
                Enabled.Add(MetricId.Rotation);
                Data.SettingsVersion = 2;
                migrated = true;
            }

            if (Data.SettingsVersion < 3)
            {
                Enabled.Add(MetricId.Resolution);
                Enabled.Add(MetricId.ResolutionHeight);
                Enabled.Add(MetricId.ResolutionWidth);
                Enabled.Add(MetricId.CpuUsage);
                Enabled.Add(MetricId.GpuUsage);
                Enabled.Add(MetricId.MemoryAvailable);
                Enabled.Add(MetricId.RamTotal);
                Enabled.Add(MetricId.RamUsed);
                Enabled.Add(MetricId.RamUsage);
                Enabled.Add(MetricId.VramTotal);
                Enabled.Add(MetricId.VramUsed);
                Enabled.Add(MetricId.VramUsage);
                Enabled.Add(MetricId.CpuName);
                Enabled.Add(MetricId.GpuName);
                Enabled.Add(MetricId.CpuCores);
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
                Enabled.Add(MetricId.CpuClock);
                Enabled.Add(MetricId.GpuClock);
                Enabled.Add(MetricId.CosmeticsOwned);
                Enabled.Add(MetricId.CosmeticsEquipped);
                Enabled.Add(MetricId.Rgb);
                Data.SettingsVersion = 5;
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

        public void Save()
        {
            try
            {
                Clamp();

                var names = new List<string>(Enabled.Count);
                for (int i = 0; i < MetricCatalog.All.Length; i++)
                {
                    MetricDef def = MetricCatalog.All[i];
                    if (Enabled.Contains(def.Id))
                    {
                        names.Add(def.Id.ToString());
                    }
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
            Data.SortMode = Mathf.Clamp(Data.SortMode, 0, 2);
        }

        public bool IsEnabled(MetricId id)
        {
            return Enabled.Contains(id);
        }

        public void Toggle(MetricId id)
        {
            if (!Enabled.Remove(id))
            {
                Enabled.Add(id);
            }
        }

        public void SetAll(bool on)
        {
            Enabled.Clear();
            if (on)
            {
                MetricId[] all = MetricCatalog.AllIds();
                for (int i = 0; i < all.Length; i++)
                {
                    Enabled.Add(all[i]);
                }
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
            Data.SortMode = 0;
            Data.Graphs = true;
            Data.GraphFps = true;
            Data.GraphFrameTime = true;
            Data.GraphPing = true;
            Data.GraphScale = 1f;
            Data.OverlayEnabled = true;
            Data.ShowHeader = true;
        }

        public void ResetAll()
        {
            ResetLayout();
            SetAll(true);
        }

        public MetricId[] GetSortedIds()
        {
            var list = new List<MetricId>(Enabled);
            list.Sort(CompareMetrics);
            return list.ToArray();
        }

        private int CompareMetrics(MetricId a, MetricId b)
        {
            MetricDef da = MetricCatalog.Get(a);
            MetricDef db = MetricCatalog.Get(b);

            if (Data.SortMode == 2)
            {
                return da.SpecOrder.CompareTo(db.SpecOrder);
            }

            if (Data.SortMode == 1)
            {
                int ca = CategoryRank(da.Category);
                int cb = CategoryRank(db.Category);
                if (ca != cb)
                {
                    return ca.CompareTo(cb);
                }
            }

            int cmp = string.Compare(da.Label, db.Label, StringComparison.OrdinalIgnoreCase);
            if (cmp != 0)
            {
                return cmp;
            }
            return da.SpecOrder.CompareTo(db.SpecOrder);
        }

        private static int CategoryRank(string category)
        {
            switch (category)
            {
                case "PLAYER": return 0;
                case "LOBBY": return 1;
                case "HARDWARE": return 2;
                default: return 3;
            }
        }

        public PresetData FindPreset(string name)
        {
            if (Data.Presets == null || string.IsNullOrEmpty(name))
            {
                return null;
            }

            for (int i = 0; i < Data.Presets.Length; i++)
            {
                PresetData p = Data.Presets[i];
                if (p != null && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return p;
                }
            }
            return null;
        }

        public void ApplyPreset(string name)
        {
            PresetData preset = FindPreset(name);
            if (preset == null)
            {
                return;
            }

            Enabled.Clear();
            if (preset.Metrics != null)
            {
                for (int i = 0; i < preset.Metrics.Length; i++)
                {
                    MetricId id;
                    if (TryParseMetric(preset.Metrics[i], out id))
                    {
                        Enabled.Add(id);
                    }
                }
            }

            if (preset.HasLayout)
            {
                Data.Anchor = preset.Anchor;
                Data.WristHand = string.IsNullOrEmpty(preset.WristHand) ? "LEFT" : preset.WristHand;
                Data.MaxMetricsPerColumn = preset.MaxMetricsPerColumn > 0 ? preset.MaxMetricsPerColumn : 10;
                Data.OffsetX = preset.OffsetX;
                Data.OffsetY = preset.OffsetY;
                Data.Pitch = preset.Pitch;
                Data.Yaw = preset.Yaw;
                Data.Distance = preset.Distance;
                Data.TextScale = preset.TextScale;
                Data.BgOpacity = preset.BgOpacity;
                Data.PollInterval = preset.PollInterval;
                Data.GraphScale = preset.GraphScale;
                Data.Shadow = preset.Shadow;
                Data.DynamicColors = preset.DynamicColors;
                Data.Graphs = preset.Graphs;
                Data.GraphFps = preset.GraphFps;
                Data.GraphFrameTime = preset.GraphFrameTime;
                Data.GraphPing = preset.GraphPing;
                Data.OverlayEnabled = preset.OverlayEnabled;
                Data.SortMode = preset.SortMode;
                Clamp();
            }

            Save();
        }

        public void SaveCustomSlot(int slot)
        {
            string name = "CUSTOM " + (slot + 1).ToString();
            PresetData preset = FindPreset(name);
            if (preset == null)
            {
                preset = new PresetData { Name = name };
                var list = new List<PresetData>();
                if (Data.Presets != null)
                {
                    list.AddRange(Data.Presets);
                }
                list.Add(preset);
                Data.Presets = list.ToArray();
            }

            var names = new List<string>();
            for (int i = 0; i < MetricCatalog.All.Length; i++)
            {
                MetricId id = MetricCatalog.All[i].Id;
                if (Enabled.Contains(id))
                {
                    names.Add(id.ToString());
                }
            }

            preset.Metrics = names.ToArray();
            preset.HasLayout = true;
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
            preset.Shadow = Data.Shadow;
            preset.DynamicColors = Data.DynamicColors;
            preset.Graphs = Data.Graphs;
            preset.GraphFps = Data.GraphFps;
            preset.GraphFrameTime = Data.GraphFrameTime;
            preset.GraphPing = Data.GraphPing;
            preset.OverlayEnabled = Data.OverlayEnabled;
            preset.SortMode = Data.SortMode;
            Save();
        }

        private void EnsurePresets()
        {
            var presets = new List<PresetData>();
            if (Data.Presets != null)
            {
                for (int i = 0; i < Data.Presets.Length; i++)
                {
                    PresetData preset = Data.Presets[i];
                    if (preset == null || string.IsNullOrEmpty(preset.Name) ||
                        string.Equals(preset.Name, "DEV", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    // 1.3.1 removes DEV and renames NORMAL/DEFAULT to FULL.
                    if (string.Equals(preset.Name, "NORMAL", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(preset.Name, "DEFAULT", StringComparison.OrdinalIgnoreCase))
                    {
                        preset.Name = "FULL";
                    }

                    presets.Add(preset);
                }
            }

            // Drop duplicates left over from the rename.
            var unique = new List<PresetData>(presets.Count);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < presets.Count; i++)
            {
                if (seen.Add(presets[i].Name))
                {
                    unique.Add(presets[i]);
                }
            }
            presets = unique;

            AddIfMissing(presets, "MINIMAL", MinimalMetrics);
            AddIfMissing(presets, "COMP", new[]
            {
                MetricId.Name, MetricId.Position, MetricId.Velocity, MetricId.MaxVelocity,
                MetricId.HVelocity, MetricId.VVelocity, MetricId.Grounded, MetricId.Status,
                MetricId.Freeze, MetricId.Room, MetricId.Lobby, MetricId.Region,
                MetricId.Queue, MetricId.GameMode, MetricId.Map, MetricId.PlayersInRoom,
                MetricId.Alive, MetricId.TimeInLobby, MetricId.Ping, MetricId.Loss,
                MetricId.MasterClient, MetricId.Mods, MetricId.Fps, MetricId.Hz,
                MetricId.FrameTime, MetricId.Battery, MetricId.SystemTime
            });
            AddIfMissing(presets, DefaultPreset, MetricCatalog.AllIds());
            AddIfMissing(presets, "CUSTOM 1", new MetricId[0]);
            AddIfMissing(presets, "CUSTOM 2", new MetricId[0]);
            AddIfMissing(presets, "CUSTOM 3", new MetricId[0]);

            for (int i = 0; i < presets.Count; i++)
            {
                PresetData preset = presets[i];
                if (string.Equals(preset.Name, DefaultPreset, StringComparison.OrdinalIgnoreCase))
                {
                    AddMissingMetricNames(preset, MetricCatalog.AllIds());
                }
                preset.Metrics = FilterMetricNames(preset.Metrics);
            }

            Data.Presets = presets.ToArray();
        }

        private static string[] FilterMetricNames(string[] names)
        {
            if (names == null || names.Length == 0)
            {
                return names;
            }

            var kept = new List<string>(names.Length);
            for (int i = 0; i < names.Length; i++)
            {
                MetricId id;
                if (TryParseMetric(names[i], out id))
                {
                    kept.Add(names[i]);
                }
            }
            return kept.ToArray();
        }

        private static void AddMissingMetricNames(PresetData preset, MetricId[] metrics)
        {
            if (preset == null)
            {
                return;
            }

            var names = new List<string>();
            if (preset.Metrics != null)
            {
                names.AddRange(preset.Metrics);
            }

            for (int i = 0; i < metrics.Length; i++)
            {
                string name = metrics[i].ToString();
                bool found = false;
                for (int n = 0; n < names.Count; n++)
                {
                    if (string.Equals(names[n], name, StringComparison.OrdinalIgnoreCase))
                    {
                        found = true;
                        break;
                    }
                }
                if (!found)
                {
                    names.Add(name);
                }
            }

            preset.Metrics = names.ToArray();
        }

        private static void AddIfMissing(List<PresetData> presets, string name, MetricId[] metrics)
        {
            for (int i = 0; i < presets.Count; i++)
            {
                if (string.Equals(presets[i].Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }

            var names = new string[metrics.Length];
            for (int i = 0; i < metrics.Length; i++)
            {
                names[i] = metrics[i].ToString();
            }

            presets.Add(new PresetData
            {
                Name = name,
                Metrics = names,
                HasLayout = false
            });
        }

        private static bool TryParseMetric(string name, out MetricId id)
        {
            id = default(MetricId);
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            try
            {
                id = (MetricId)Enum.Parse(typeof(MetricId), name, true);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
