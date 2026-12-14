using System;
using System.Collections.Generic;

namespace GVRMetrics
{
    public enum MetricId
    {
        Name,
        Position,
        Rotation,
        Velocity,
        MaxVelocity,
        HVelocity,
        VVelocity,
        LVelocity,
        RVelocity,
        Grounded,
        Material,
        Status,
        Freeze,
        ShinyRocks,
        Room,
        Lobby,
        Region,
        Queue,
        GameMode,
        Map,
        PlayersInRoom,
        Alive,
        TimeInLobby,
        Ping,
        Loss,
        MasterClient,
        Mods,
        Fps,
        Hz,
        FrameTime,
        Asw,
        Battery,
        Resolution,
        ResolutionHeight,
        ResolutionWidth,
        CpuUsage,
        GpuUsage,
        MemoryAvailable,
        RamTotal,
        RamUsed,
        RamUsage,
        VramTotal,
        VramUsed,
        VramUsage,
        CpuName,
        GpuName,
        CpuCores,
        SystemTime,
        Session,
        PlayerId,
        Patches,
        CpuClock,
        GpuClock,
        CosmeticsOwned,
        CosmeticsEquipped,
        Rgb,
        GpuFrameTime,
        CpuFrameTime,
        FrameTimeVariance,
        DroppedFrames,
        CpuTemperature,
        GpuTemperature,
        GcAllocation,
        GcCollections,
        DrawCalls,
        Batches,
        SetPassCalls,
        Triangles,
        CurrentMasterClient,
        GameVersion,
        TagsGivenLobby,
        TagsReceivedLobby,
        TagsGivenSession,
        TagsReceivedSession,
        DistanceTravelled,
        VerticalDistanceTravelled,
        HorizontalDistanceTravelled,
        AverageVelocity,
        LobbiesJoined,
        SurvivalTime
    }

    public sealed class MetricDef
    {
        public readonly MetricId Id;
        public readonly string Label;
        public readonly string FullName;
        public readonly string Category;
        public readonly bool FrameMetric;
        public readonly int SpecOrder;

        public MetricDef(MetricId id, string label, string fullName, string category, bool frameMetric, int specOrder)
        {
            Id = id;
            Label = label;
            FullName = fullName;
            Category = category;
            FrameMetric = frameMetric;
            SpecOrder = specOrder;
        }
    }

    public static class MetricCatalog
    {
        public static readonly MetricDef[] All =
        {
            new MetricDef(MetricId.Name, "NAME", "PLAYER NAME", "PLAYER", false, 0),
            new MetricDef(MetricId.Position, "XYZ", "POSITION (XYZ)", "PLAYER", true, 1),
            new MetricDef(MetricId.Rotation, "ROT", "HEAD ROTATION (XYZ)", "PLAYER", true, 2),
            new MetricDef(MetricId.Velocity, "VEL", "CURRENT SPEED (M/S)", "PLAYER", true, 3),
            new MetricDef(MetricId.MaxVelocity, "MAX VEL", "PEAK SPEED (M/S)", "PLAYER", true, 4),
            new MetricDef(MetricId.HVelocity, "H-VEL", "HORIZONTAL SPEED", "PLAYER", true, 5),
            new MetricDef(MetricId.VVelocity, "V-VEL", "VERTICAL VELOCITY", "PLAYER", true, 6),
            new MetricDef(MetricId.LVelocity, "L-VEL", "LEFT HAND VELOCITY", "PLAYER", true, 7),
            new MetricDef(MetricId.RVelocity, "R-VEL", "RIGHT HAND VELOCITY", "PLAYER", true, 8),
            new MetricDef(MetricId.Grounded, "GND", "GROUNDED STATE", "PLAYER", true, 9),
            new MetricDef(MetricId.Material, "MAT", "CURRENT SURFACE MATERIAL", "PLAYER", false, 10),
            new MetricDef(MetricId.Status, "STAT", "GAME MODE STATUS", "PLAYER", false, 11),
            new MetricDef(MetricId.Freeze, "FREEZE", "TAG / FREEZE TIMER", "PLAYER", true, 12),
            new MetricDef(MetricId.ShinyRocks, "SR", "SHINY ROCKS", "PLAYER", false, 13),
            new MetricDef(MetricId.Room, "ROOM", "ROOM CODE", "LOBBY", false, 14),
            new MetricDef(MetricId.Lobby, "LOBBY", "LOBBY TYPE", "LOBBY", false, 15),
            new MetricDef(MetricId.Region, "REG", "SERVER REGION", "LOBBY", false, 16),
            new MetricDef(MetricId.Queue, "QUEUE", "MATCHMAKING QUEUE", "LOBBY", false, 17),
            new MetricDef(MetricId.GameMode, "GM", "GAME MODE", "LOBBY", false, 18),
            new MetricDef(MetricId.Map, "MAP", "CURRENT MAP", "LOBBY", false, 19),
            new MetricDef(MetricId.PlayersInRoom, "PIR", "PLAYERS IN ROOM", "LOBBY", false, 20),
            new MetricDef(MetricId.Alive, "ALIVE", "ALIVE / UNTAGGED", "LOBBY", false, 21),
            new MetricDef(MetricId.TimeInLobby, "TIL", "TIME IN LOBBY", "LOBBY", false, 22),
            new MetricDef(MetricId.Ping, "PING", "SERVER LATENCY", "LOBBY", false, 23),
            new MetricDef(MetricId.Loss, "LOSS", "PACKET LOSS / JITTER", "LOBBY", false, 24),
            new MetricDef(MetricId.MasterClient, "MSTAT", "MASTER CLIENT STATUS", "LOBBY", false, 25),
            new MetricDef(MetricId.Mods, "MODDED", "MODDED LOBBY STATUS", "LOBBY", false, 26),
            new MetricDef(MetricId.Fps, "FPS", "FRAMES PER SECOND", "HARDWARE", true, 27),
            new MetricDef(MetricId.Hz, "HZ", "HEADSET REFRESH RATE", "HARDWARE", false, 28),
            new MetricDef(MetricId.FrameTime, "FT", "FRAME TIME (MS)", "HARDWARE", true, 29),
            new MetricDef(MetricId.GpuFrameTime, "GFT", "GPU FRAME TIME (MS)", "HARDWARE", true, 30),
            new MetricDef(MetricId.CpuFrameTime, "CFT", "CPU FRAME TIME (MS)", "HARDWARE", true, 31),
            new MetricDef(MetricId.FrameTimeVariance, "FTV", "FRAME TIME VARIANCE (MS)", "HARDWARE", true, 32),
            new MetricDef(MetricId.DroppedFrames, "DROP", "DROPPED FRAMES", "HARDWARE", true, 33),
            new MetricDef(MetricId.CpuTemperature, "CPU TEMP", "CPU TEMPERATURE (C)", "HARDWARE", false, 34),
            new MetricDef(MetricId.GpuTemperature, "GPU TEMP", "GPU TEMPERATURE (C)", "HARDWARE", false, 35),
            new MetricDef(MetricId.GcAllocation, "GC ALC", "GC ALLOCATION (KB/FRAME)", "HARDWARE", false, 36),
            new MetricDef(MetricId.GcCollections, "GC COL", "GC COLLECTIONS", "HARDWARE", false, 37),
            new MetricDef(MetricId.DrawCalls, "DRAWS", "DRAW CALLS", "HARDWARE", false, 38),
            new MetricDef(MetricId.Batches, "BATCH", "RENDER BATCHES", "HARDWARE", false, 39),
            new MetricDef(MetricId.SetPassCalls, "SPC", "SETPASS CALLS", "HARDWARE", false, 40),
            new MetricDef(MetricId.Triangles, "TRIS", "RENDERED TRIANGLES", "HARDWARE", false, 41),
            new MetricDef(MetricId.Asw, "ASW", "REPROJECTION / ASW", "HARDWARE", false, 42),
            new MetricDef(MetricId.Battery, "BAT", "HEADSET BATTERY", "HARDWARE", false, 43),
            new MetricDef(MetricId.Resolution, "RES", "PER-EYE RESOLUTION", "HARDWARE", false, 44),
            new MetricDef(MetricId.ResolutionHeight, "H-RES", "PER-EYE HEIGHT", "HARDWARE", false, 45),
            new MetricDef(MetricId.ResolutionWidth, "W-RES", "PER-EYE WIDTH", "HARDWARE", false, 46),
            new MetricDef(MetricId.CpuUsage, "CPU", "CPU UTILIZATION", "HARDWARE", false, 47),
            new MetricDef(MetricId.GpuUsage, "GPU", "GPU UTILIZATION", "HARDWARE", false, 48),
            new MetricDef(MetricId.MemoryAvailable, "MEM", "AVAILABLE MEMORY", "HARDWARE", false, 49),
            new MetricDef(MetricId.RamTotal, "RAM", "TOTAL RAM", "HARDWARE", false, 50),
            new MetricDef(MetricId.RamUsed, "RAM U", "USED RAM", "HARDWARE", false, 51),
            new MetricDef(MetricId.RamUsage, "RAM %", "RAM UTILIZATION", "HARDWARE", false, 52),
            new MetricDef(MetricId.VramTotal, "VRAM", "TOTAL VRAM", "HARDWARE", false, 53),
            new MetricDef(MetricId.VramUsed, "VRAM U", "USED VRAM", "HARDWARE", false, 54),
            new MetricDef(MetricId.VramUsage, "VRAM %", "VRAM UTILIZATION", "HARDWARE", false, 55),
            new MetricDef(MetricId.CpuName, "CPU NAME", "PROCESSOR NAME", "HARDWARE", false, 56),
            new MetricDef(MetricId.GpuName, "GPU NAME", "GRAPHICS ADAPTER NAME", "HARDWARE", false, 57),
            new MetricDef(MetricId.CpuCores, "CORES", "LOGICAL CPU CORES", "HARDWARE", false, 58),
            new MetricDef(MetricId.SystemTime, "TIME", "SYSTEM TIME", "HARDWARE", false, 59),
            new MetricDef(MetricId.Session, "SESS", "SESSION PLAYTIME", "HARDWARE", false, 60),
            new MetricDef(MetricId.PlayerId, "PID", "PLAYER / ACTOR ID", "DEVELOPER", false, 61),
            new MetricDef(MetricId.Patches, "PATCHES", "ACTIVE HARMONY PATCHES", "DEVELOPER", false, 62),
            new MetricDef(MetricId.CpuClock, "CCS", "CPU CURRENT CLOCK (GHZ)", "HARDWARE", false, 63),
            new MetricDef(MetricId.GpuClock, "GCS", "GPU CURRENT CLOCK (GHZ)", "HARDWARE", false, 64),
            new MetricDef(MetricId.CosmeticsOwned, "COS", "COSMETICS OWNED", "PLAYER", false, 65),
            new MetricDef(MetricId.CosmeticsEquipped, "EC", "COSMETICS EQUIPPED", "PLAYER", false, 66),
            new MetricDef(MetricId.Rgb, "RGB", "PLAYER COLOR CODE", "PLAYER", false, 67),
            new MetricDef(MetricId.CurrentMasterClient, "MASTER", "CURRENT MASTER CLIENT", "LOBBY", false, 68),
            new MetricDef(MetricId.GameVersion, "VER", "GAME VERSION", "DEVELOPER", false, 69),
            new MetricDef(MetricId.TagsGivenLobby, "TAGS", "TAGS GIVEN IN LOBBY", "LOBBY", false, 70),
            new MetricDef(MetricId.TagsReceivedLobby, "TAGGED", "TIMES TAGGED IN LOBBY", "LOBBY", false, 71),
            new MetricDef(MetricId.TagsGivenSession, "S TAGS", "TAGS GIVEN IN SESSION", "LOBBY", false, 72),
            new MetricDef(MetricId.TagsReceivedSession, "S TGD", "TIMES TAGGED IN SESSION", "LOBBY", false, 73),
            new MetricDef(MetricId.DistanceTravelled, "DIST", "DISTANCE TRAVELLED", "PLAYER", false, 74),
            new MetricDef(MetricId.VerticalDistanceTravelled, "V DIST", "VERTICAL DISTANCE TRAVELLED", "PLAYER", false, 75),
            new MetricDef(MetricId.HorizontalDistanceTravelled, "H DIST", "HORIZONTAL DISTANCE TRAVELLED", "PLAYER", false, 76),
            new MetricDef(MetricId.AverageVelocity, "AVG VEL", "AVERAGE VELOCITY", "PLAYER", false, 77),
            new MetricDef(MetricId.LobbiesJoined, "JOINS", "LOBBIES JOINED IN SESSION", "LOBBY", false, 78),
            new MetricDef(MetricId.SurvivalTime, "SRV T", "SURVIVAL TIME", "LOBBY", false, 79)
        };

        private static readonly Dictionary<MetricId, MetricDef> ById = BuildIndex();

        private static Dictionary<MetricId, MetricDef> BuildIndex()
        {
            var result = new Dictionary<MetricId, MetricDef>();
            for (int i = 0; i < All.Length; i++)
            {
                result[All[i].Id] = All[i];
            }
            return result;
        }

        public static MetricDef Get(MetricId id)
        {
            MetricDef def;
            return ById.TryGetValue(id, out def) ? def : All[0];
        }

        public static string Label(MetricId id)
        {
            return Get(id).Label;
        }

        public static MetricId[] AllIds()
        {
            var result = new MetricId[All.Length];
            for (int i = 0; i < All.Length; i++)
            {
                result[i] = All[i].Id;
            }
            return result;
        }
    }
}
