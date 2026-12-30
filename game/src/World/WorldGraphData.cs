#nullable enable
using System;
using System.Collections.Generic;

namespace Fronteris.World;

public enum WorldExitKind
{
    Boundary = 0,
    Interactable = 1,
    Portal = 2,
    Transport = 3,
    Waystone = 4,
}

public enum WorldCardinal
{
    Center = 0,
    North = 1,
    East = 2,
    South = 3,
    West = 4,
}

public enum MapTransportMode
{
    Foot = 0,
    Stagecoach = 1,
    CableCar = 2,
    Ferryboat = 3,
    RuneLift = 4,
    Waystone = 5,
}

public sealed class WorldEdgeDef
{
    public string TargetRegionId { get; init; } = string.Empty;
    public WorldExitKind ExitKind { get; init; }
    public MapTransportMode TransportMode { get; init; } = MapTransportMode.Foot;
    public string RouteId { get; init; } = string.Empty;
    public string? RequiredRelicId { get; init; }
    public string Label { get; init; } = string.Empty;
}

public sealed class WorldRegionDef
{
    public string Id { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public string? ScenePath { get; init; }
    public bool IsPlayable => !string.IsNullOrEmpty(ScenePath);
    public bool IsStarterEntry { get; init; }
    public float MapNormX { get; init; }
    public float MapNormY { get; init; }
    public string AccentHex { get; init; } = "#e8c474";

    // Concentric 3-Ring MMORPG World Metadata (Ring 0 Capital -> Ring 1 Frontiers -> Ring 2+ Uncharted)
    public int RingIndex { get; init; }
    public WorldCardinal Cardinal { get; init; } = WorldCardinal.Center;
    public int DangerLevel { get; init; }
    public int TravelerTracePercent { get; init; } = 100;
    public MapTransportMode TransportFromCapital { get; init; } = MapTransportMode.Foot;
    public bool StartsInUnchartedFog { get; init; }
    public string? WaystoneId { get; init; }
    public bool HasDefaultActiveWaystone { get; init; }

    public List<WorldEdgeDef> Edges { get; init; } = new();
    public List<string> RegionStructureIds { get; init; } = new();
    public List<string> RegionCampfireIds { get; init; } = new();
    public List<string> RegionLandmarkIds { get; init; } = new();
    public List<string> RegionRouteIds { get; init; } = new();
}

/// <summary>
/// Fronteris World Graph:
/// - CreateConcentricFrontier(): Official MMORPG 3-Ring Concentric World (Ring 0 World Tree Capital ->
///   Ring 1 N/E/S/W Frontiers -> Ring 2+ Uncharted World) with monotonic Danger/Trace gradient.
/// - CreateDefault(): Legacy 9-node vertical-slice graph preserved 100% for W_T1..W_T4 regression tests.
/// </summary>
public sealed class WorldGraphData
{
    // Legacy region constants (preserved for W_T1..W_T4 compatibility)
    public const string RegionTutorial = "tutorial";
    public const string RegionTown = "town";
    public const string RegionPlains = "plains";
    public const string RegionMountain = "mountain";
    public const string RegionSnowfield = "snowfield";
    public const string RegionForestLake = "forest_lake";
    public const string RegionFinalZone = "final_zone";
    public const string RegionDesert = "desert";
    public const string RegionRuins = "ruins";

    public const string RoutePlainsToMountain = "route_plains_mountain";
    public const string RoutePlainsToRuinsPortal = "route_plains_ruins_portal";
    public const string RoutePlainsToForest = "route_plains_forest";
    public const string RelicForestSeal = "relic_forest_seal";

    // Concentric 3-Ring Fronteris World Constants
    public const string RegionCapital = "world_tree_capital";
    public const string RegionEastFrontier = "east_frontier";
    public const string RegionNorthFrontier = "north_frontier";
    public const string RegionSouthFrontier = "south_frontier";
    public const string RegionWestFrontier = "west_frontier";
    public const string RegionNorthUncharted = "north_uncharted";
    public const string RegionEastUncharted = "east_uncharted";
    public const string RegionSouthUncharted = "south_uncharted";
    public const string RegionWestUncharted = "west_uncharted";

    public const string WaystoneCapital = "ws_world_tree_capital";
    public const string WaystoneEastFrontier = "ws_east_frontier";
    public const string WaystoneNorthUncharted = "ws_north_uncharted";

    public bool IsConcentricLayout { get; private set; }
    public IReadOnlyDictionary<string, WorldRegionDef> Regions => _regions;
    public IReadOnlyList<WorldRegionDef> OrderedRegions => _ordered;

    private readonly Dictionary<string, WorldRegionDef> _regions = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<WorldRegionDef> _ordered = new();

    public static string GetTransportLabel(MapTransportMode mode) => mode switch
    {
        MapTransportMode.Stagecoach => "가로등 역마차",
        MapTransportMode.CableCar => "절벽 케이블카",
        MapTransportMode.Ferryboat => "등불 나룻배",
        MapTransportMode.RuneLift => "고대 부유석 승강기",
        MapTransportMode.Waystone => "파란 전이석",
        _ => "도보 이동",
    };

    public static WorldGraphData CreateConcentricFrontier()
    {
        var g = new WorldGraphData { IsConcentricLayout = true };

        // RING 0 — Central World Tree Capital (Danger Lv.0, Traveler Trace 100%, Central Active Waystone)
        g.Add(new WorldRegionDef
        {
            Id = RegionCapital,
            DisplayName = "중앙 대도시",
            Subtitle = "거대한 세계수와 4방위 이동 거점이 모이는 여행자의 출발지",
            ScenePath = "res://scenes/world/maps/00_world_tree_capital.tscn",
            IsStarterEntry = true,
            MapNormX = 0.50f,
            MapNormY = 0.50f,
            AccentHex = "#f4cb68",
            RingIndex = 0,
            Cardinal = WorldCardinal.Center,
            DangerLevel = 0,
            TravelerTracePercent = 100,
            TransportFromCapital = MapTransportMode.Waystone,
            StartsInUnchartedFog = false,
            WaystoneId = WaystoneCapital,
            HasDefaultActiveWaystone = true,
            RegionStructureIds = { "capital_training_rack", "capital_plaza_lantern" },
            RegionLandmarkIds = { "capital_world_tree", "capital_waystone" },
            Edges =
            {
                new WorldEdgeDef { TargetRegionId = RegionEastFrontier, ExitKind = WorldExitKind.Transport, TransportMode = MapTransportMode.Stagecoach, RouteId = "route_cap_east", Label = "가로등 역마차" },
                new WorldEdgeDef { TargetRegionId = RegionNorthFrontier, ExitKind = WorldExitKind.Transport, TransportMode = MapTransportMode.CableCar, RouteId = "route_cap_north", Label = "절벽 케이블카" },
                new WorldEdgeDef { TargetRegionId = RegionNorthUncharted, ExitKind = WorldExitKind.Transport, TransportMode = MapTransportMode.CableCar, RouteId = "route_cap_north_uncharted", Label = "절벽 케이블카" },
                new WorldEdgeDef { TargetRegionId = RegionSouthFrontier, ExitKind = WorldExitKind.Transport, TransportMode = MapTransportMode.Ferryboat, RouteId = "route_cap_south", Label = "등불 나룻배" },
                new WorldEdgeDef { TargetRegionId = RegionWestFrontier, ExitKind = WorldExitKind.Transport, TransportMode = MapTransportMode.RuneLift, RouteId = "route_cap_west", Label = "고대 부유석 승강기" },
            },
        });

        // RING 1 — 4 Cardinal Frontier Zones (Danger Lv.2, Trace 50~60%, Existing Active Blue Waystones)
        g.Add(new WorldRegionDef
        {
            Id = RegionNorthFrontier,
            DisplayName = "북부 개척지",
            Subtitle = "북측 산악 관문 너머의 전초 고원 (예정)",
            ScenePath = null,
            MapNormX = 0.50f,
            MapNormY = 0.28f,
            AccentHex = "#78c8b0",
            RingIndex = 1,
            Cardinal = WorldCardinal.North,
            DangerLevel = 2,
            TravelerTracePercent = 50,
            TransportFromCapital = MapTransportMode.CableCar,
            StartsInUnchartedFog = false,
            WaystoneId = "ws_north_frontier",
            HasDefaultActiveWaystone = true,
            Edges =
            {
                new WorldEdgeDef { TargetRegionId = RegionCapital, ExitKind = WorldExitKind.Transport, TransportMode = MapTransportMode.CableCar, RouteId = "route_cap_north", Label = "중앙 대도시" },
                new WorldEdgeDef { TargetRegionId = RegionNorthUncharted, ExitKind = WorldExitKind.Transport, TransportMode = MapTransportMode.CableCar, RouteId = "route_north_uncharted", Label = "북부 미개척 협곡" },
            },
        });

        g.Add(new WorldRegionDef
        {
            Id = RegionEastFrontier,
            DisplayName = "동부 개척지",
            Subtitle = "가로등 역마차로 이어진 초원 사냥터와 동쪽 '세계의 경계'",
            ScenePath = "res://scenes/world/maps/01_east_frontier.tscn",
            MapNormX = 0.72f,
            MapNormY = 0.50f,
            AccentHex = "#86d68c",
            RingIndex = 1,
            Cardinal = WorldCardinal.East,
            DangerLevel = 2,
            TravelerTracePercent = 55,
            TransportFromCapital = MapTransportMode.Stagecoach,
            StartsInUnchartedFog = false,
            WaystoneId = WaystoneEastFrontier,
            HasDefaultActiveWaystone = true,
            RegionCampfireIds = { "east_coach_campfire" },
            RegionLandmarkIds = { "east_world_boundary_stele", "east_windmill" },
            Edges =
            {
                new WorldEdgeDef { TargetRegionId = RegionCapital, ExitKind = WorldExitKind.Transport, TransportMode = MapTransportMode.Stagecoach, RouteId = "route_cap_east", Label = "중앙 대도시" },
                new WorldEdgeDef { TargetRegionId = RegionEastUncharted, ExitKind = WorldExitKind.Boundary, TransportMode = MapTransportMode.Foot, RouteId = "route_east_uncharted", Label = "세계의 경계" },
            },
        });

        g.Add(new WorldRegionDef
        {
            Id = RegionSouthFrontier,
            DisplayName = "남부 개척지",
            Subtitle = "등불 나룻배로 출항하는 호반 개척지 (항로 준비 중)",
            ScenePath = null,
            MapNormX = 0.50f,
            MapNormY = 0.72f,
            AccentHex = "#62b6d8",
            RingIndex = 1,
            Cardinal = WorldCardinal.South,
            DangerLevel = 2,
            TravelerTracePercent = 60,
            TransportFromCapital = MapTransportMode.Ferryboat,
            StartsInUnchartedFog = false,
            WaystoneId = "ws_south_frontier",
            HasDefaultActiveWaystone = true,
            Edges =
            {
                new WorldEdgeDef { TargetRegionId = RegionCapital, ExitKind = WorldExitKind.Transport, TransportMode = MapTransportMode.Ferryboat, RouteId = "route_cap_south", Label = "중앙 대도시" },
                new WorldEdgeDef { TargetRegionId = RegionSouthUncharted, ExitKind = WorldExitKind.Boundary, TransportMode = MapTransportMode.Ferryboat, RouteId = "route_south_uncharted", Label = "남부 미개척 군도" },
            },
        });

        g.Add(new WorldRegionDef
        {
            Id = RegionWestFrontier,
            DisplayName = "서부 개척지",
            Subtitle = "고대 부유석 승강기로 닿는 서부 숲 개척지 (노선 준비 중)",
            ScenePath = null,
            MapNormX = 0.28f,
            MapNormY = 0.50f,
            AccentHex = "#92c874",
            RingIndex = 1,
            Cardinal = WorldCardinal.West,
            DangerLevel = 2,
            TravelerTracePercent = 55,
            TransportFromCapital = MapTransportMode.RuneLift,
            StartsInUnchartedFog = false,
            WaystoneId = "ws_west_frontier",
            HasDefaultActiveWaystone = true,
            Edges =
            {
                new WorldEdgeDef { TargetRegionId = RegionCapital, ExitKind = WorldExitKind.Transport, TransportMode = MapTransportMode.RuneLift, RouteId = "route_cap_west", Label = "중앙 대도시" },
                new WorldEdgeDef { TargetRegionId = RegionWestUncharted, ExitKind = WorldExitKind.Boundary, TransportMode = MapTransportMode.Foot, RouteId = "route_west_uncharted", Label = "서부 미개척 고대림" },
            },
        });

        // RING 2+ — Outer Uncharted World (Danger Lv.5~6, Trace 0~10%, Fog-shrouded until Waystone installed!)
        g.Add(new WorldRegionDef
        {
            Id = RegionNorthUncharted,
            DisplayName = "북부 미개척 협곡",
            Subtitle = "여행자의 흔적이 끊긴 안개 협곡 — 최심부 제단에 최초의 전이석 설치",
            ScenePath = "res://scenes/world/maps/02_north_uncharted.tscn",
            MapNormX = 0.50f,
            MapNormY = 0.145f,
            AccentHex = "#62c6ff",
            RingIndex = 2,
            Cardinal = WorldCardinal.North,
            DangerLevel = 5,
            TravelerTracePercent = 10,
            TransportFromCapital = MapTransportMode.CableCar,
            StartsInUnchartedFog = true,
            WaystoneId = WaystoneNorthUncharted,
            HasDefaultActiveWaystone = false,
            RegionLandmarkIds = { "north_ruined_arch", "north_waystone_altar" },
            Edges =
            {
                new WorldEdgeDef { TargetRegionId = RegionCapital, ExitKind = WorldExitKind.Waystone, TransportMode = MapTransportMode.Waystone, RouteId = "route_north_waystone_return", Label = "중앙 대도시 전이석 귀환" },
                new WorldEdgeDef { TargetRegionId = RegionNorthFrontier, ExitKind = WorldExitKind.Transport, TransportMode = MapTransportMode.CableCar, RouteId = "route_north_uncharted", Label = "절벽 케이블카 귀환" },
            },
        });

        g.Add(new WorldRegionDef
        {
            Id = RegionEastUncharted,
            DisplayName = "동부 미개척 심연",
            Subtitle = "세계의 경계 너머 짙은 안개 지대 (미개척 세계)",
            ScenePath = null,
            MapNormX = 0.875f,
            MapNormY = 0.50f,
            AccentHex = "#c4846a",
            RingIndex = 2,
            Cardinal = WorldCardinal.East,
            DangerLevel = 6,
            TravelerTracePercent = 5,
            TransportFromCapital = MapTransportMode.Foot,
            StartsInUnchartedFog = true,
            WaystoneId = "ws_east_uncharted",
            HasDefaultActiveWaystone = false,
            Edges =
            {
                new WorldEdgeDef { TargetRegionId = RegionEastFrontier, ExitKind = WorldExitKind.Boundary, RouteId = "route_east_uncharted", Label = "동부 개척지" },
            },
        });

        g.Add(new WorldRegionDef
        {
            Id = RegionSouthUncharted,
            DisplayName = "남부 미개척 군도",
            Subtitle = "안개 바다 너머 미지 해역 (미개척 세계)",
            ScenePath = null,
            MapNormX = 0.50f,
            MapNormY = 0.86f,
            AccentHex = "#5e88b8",
            RingIndex = 2,
            Cardinal = WorldCardinal.South,
            DangerLevel = 6,
            TravelerTracePercent = 5,
            TransportFromCapital = MapTransportMode.Ferryboat,
            StartsInUnchartedFog = true,
            WaystoneId = "ws_south_uncharted",
            HasDefaultActiveWaystone = false,
            Edges =
            {
                new WorldEdgeDef { TargetRegionId = RegionSouthFrontier, ExitKind = WorldExitKind.Boundary, RouteId = "route_south_uncharted", Label = "남부 개척지" },
            },
        });

        g.Add(new WorldRegionDef
        {
            Id = RegionWestUncharted,
            DisplayName = "서부 미개척 고대림",
            Subtitle = "빛이 닿지 않는 원시 수림 (미개척 세계)",
            ScenePath = null,
            MapNormX = 0.125f,
            MapNormY = 0.50f,
            AccentHex = "#6c9e76",
            RingIndex = 2,
            Cardinal = WorldCardinal.West,
            DangerLevel = 6,
            TravelerTracePercent = 5,
            TransportFromCapital = MapTransportMode.RuneLift,
            StartsInUnchartedFog = true,
            WaystoneId = "ws_west_uncharted",
            HasDefaultActiveWaystone = false,
            Edges =
            {
                new WorldEdgeDef { TargetRegionId = RegionWestFrontier, ExitKind = WorldExitKind.Boundary, RouteId = "route_west_uncharted", Label = "서부 개척지" },
            },
        });

        return g;
    }

    public bool ValidateMonotonicConcentricRings(out string error)
    {
        error = string.Empty;
        if (!TryGetRegion(RegionCapital, out WorldRegionDef? r0) || r0 == null)
        {
            error = "Missing Ring 0 capital.";
            return false;
        }
        foreach (WorldCardinal dir in new[] { WorldCardinal.North, WorldCardinal.East, WorldCardinal.South, WorldCardinal.West })
        {
            WorldRegionDef? r1 = null;
            WorldRegionDef? r2 = null;
            foreach (WorldRegionDef reg in _ordered)
            {
                if (reg.Cardinal == dir && reg.RingIndex == 1) r1 = reg;
                if (reg.Cardinal == dir && reg.RingIndex == 2) r2 = reg;
            }
            if (r1 == null || r2 == null)
            {
                error = $"Missing Ring 1 or Ring 2 region on cardinal {dir}.";
                return false;
            }
            if (!(r0.DangerLevel < r1.DangerLevel && r1.DangerLevel < r2.DangerLevel))
            {
                error = $"Non-monotonic DangerLevel on {dir}: {r0.DangerLevel}, {r1.DangerLevel}, {r2.DangerLevel}.";
                return false;
            }
            if (!(r0.TravelerTracePercent > r1.TravelerTracePercent && r1.TravelerTracePercent > r2.TravelerTracePercent))
            {
                error = $"Non-monotonic TravelerTracePercent on {dir}: {r0.TravelerTracePercent}, {r1.TravelerTracePercent}, {r2.TravelerTracePercent}.";
                return false;
            }
        }
        return true;
    }

    public static WorldGraphData CreateDefault()
    {
        var g = new WorldGraphData();

        g.Add(new WorldRegionDef
        {
            Id = RegionTutorial,
            DisplayName = "시작 공터",
            Subtitle = "바람이 잦아드는 낡은 관문 앞",
            ScenePath = "res://scenes/world/maps/01_tutorial_glade.tscn",
            IsStarterEntry = true,
            MapNormX = 0.50f,
            MapNormY = 0.10f,
            AccentHex = "#a8d88a",
            Edges =
            {
                new WorldEdgeDef { TargetRegionId = RegionTown, ExitKind = WorldExitKind.Interactable, RouteId = "route_tutorial_town", Label = "거점 마을 관문" },
            },
        });

        g.Add(new WorldRegionDef
        {
            Id = RegionTown,
            DisplayName = "거점 마을",
            Subtitle = "플레이어의 손길로 다시 켜지는 광장",
            ScenePath = "res://scenes/world/maps/02_starter_town.tscn",
            MapNormX = 0.50f,
            MapNormY = 0.28f,
            AccentHex = "#f4be6a",
            RegionStructureIds = { "town_hub_campfire", "town_hub_training", "town_hub_lantern" },
            Edges =
            {
                new WorldEdgeDef { TargetRegionId = RegionTutorial, ExitKind = WorldExitKind.Interactable, RouteId = "route_tutorial_town", Label = "시작 공터" },
                new WorldEdgeDef { TargetRegionId = RegionPlains, ExitKind = WorldExitKind.Boundary, RouteId = "route_town_plains", Label = "개척 들판" },
            },
        });

        g.Add(new WorldRegionDef
        {
            Id = RegionPlains,
            DisplayName = "개척 들판",
            Subtitle = "네 갈래 길이 모이는 바람의 초원",
            ScenePath = "res://scenes/world/maps/03_frontier_plains.tscn",
            MapNormX = 0.50f,
            MapNormY = 0.48f,
            AccentHex = "#78d49c",
            RegionCampfireIds = { "plains_central_campfire" },
            RegionLandmarkIds = { "plains_hidden_forest", "plains_lake", "plains_ruins_portal" },
            RegionRouteIds = { RoutePlainsToMountain, RoutePlainsToRuinsPortal, RoutePlainsToForest },
            Edges =
            {
                new WorldEdgeDef { TargetRegionId = RegionTown, ExitKind = WorldExitKind.Boundary, RouteId = "route_town_plains", Label = "거점 마을" },
                new WorldEdgeDef { TargetRegionId = RegionMountain, ExitKind = WorldExitKind.Boundary, RouteId = RoutePlainsToMountain, RequiredRelicId = RelicForestSeal, Label = "산길 관문" },
                new WorldEdgeDef { TargetRegionId = RegionForestLake, ExitKind = WorldExitKind.Boundary, RouteId = RoutePlainsToForest, Label = "깊은 숲길" },
                new WorldEdgeDef { TargetRegionId = RegionDesert, ExitKind = WorldExitKind.Boundary, RouteId = "route_plains_desert", Label = "황혼 사막길" },
                new WorldEdgeDef { TargetRegionId = RegionRuins, ExitKind = WorldExitKind.Portal, RouteId = RoutePlainsToRuinsPortal, RequiredRelicId = RelicForestSeal, Label = "고대 유적 포탈" },
            },
        });

        g.Add(new WorldRegionDef
        {
            Id = RegionMountain,
            DisplayName = "바위 산길",
            Subtitle = "중반 탐험 지역 (예정)",
            ScenePath = null,
            MapNormX = 0.18f,
            MapNormY = 0.48f,
            AccentHex = "#b8a898",
            Edges =
            {
                new WorldEdgeDef { TargetRegionId = RegionPlains, ExitKind = WorldExitKind.Boundary, RouteId = RoutePlainsToMountain, Label = "개척 들판" },
                new WorldEdgeDef { TargetRegionId = RegionSnowfield, ExitKind = WorldExitKind.Boundary, RouteId = "route_mountain_snowfield", Label = "설원 고개" },
            },
        });

        g.Add(new WorldRegionDef
        {
            Id = RegionSnowfield,
            DisplayName = "설원 고개",
            Subtitle = "고지대 탐험 지역 (예정)",
            ScenePath = null,
            MapNormX = 0.18f,
            MapNormY = 0.68f,
            AccentHex = "#9ed8f4",
            Edges =
            {
                new WorldEdgeDef { TargetRegionId = RegionMountain, ExitKind = WorldExitKind.Boundary, RouteId = "route_mountain_snowfield", Label = "바위 산길" },
            },
        });

        g.Add(new WorldRegionDef
        {
            Id = RegionForestLake,
            DisplayName = "깊은 숲 호수",
            Subtitle = "남쪽 탐험 지역 (예정)",
            ScenePath = null,
            MapNormX = 0.50f,
            MapNormY = 0.68f,
            AccentHex = "#5cbca4",
            Edges =
            {
                new WorldEdgeDef { TargetRegionId = RegionPlains, ExitKind = WorldExitKind.Boundary, RouteId = RoutePlainsToForest, Label = "개척 들판" },
                new WorldEdgeDef { TargetRegionId = RegionFinalZone, ExitKind = WorldExitKind.Interactable, RouteId = "route_forest_final", Label = "일식의 제단" },
            },
        });

        g.Add(new WorldRegionDef
        {
            Id = RegionFinalZone,
            DisplayName = "일식의 제단",
            Subtitle = "최심부 결전 지역 (예정)",
            ScenePath = null,
            MapNormX = 0.50f,
            MapNormY = 0.88f,
            AccentHex = "#d86464",
            Edges =
            {
                new WorldEdgeDef { TargetRegionId = RegionForestLake, ExitKind = WorldExitKind.Interactable, RouteId = "route_forest_final", Label = "깊은 숲 호수" },
            },
        });

        g.Add(new WorldRegionDef
        {
            Id = RegionDesert,
            DisplayName = "열풍 사막",
            Subtitle = "동쪽 모래 지대 (예정)",
            ScenePath = null,
            MapNormX = 0.82f,
            MapNormY = 0.48f,
            AccentHex = "#e8a85c",
            Edges =
            {
                new WorldEdgeDef { TargetRegionId = RegionPlains, ExitKind = WorldExitKind.Boundary, RouteId = "route_plains_desert", Label = "개척 들판" },
                new WorldEdgeDef { TargetRegionId = RegionRuins, ExitKind = WorldExitKind.Interactable, RouteId = "route_desert_ruins", Label = "고대 유적" },
            },
        });

        g.Add(new WorldRegionDef
        {
            Id = RegionRuins,
            DisplayName = "고대 유적",
            Subtitle = "포탈로 연결되는 후반 지역 (예정)",
            ScenePath = null,
            MapNormX = 0.82f,
            MapNormY = 0.68f,
            AccentHex = "#b892f8",
            Edges =
            {
                new WorldEdgeDef { TargetRegionId = RegionPlains, ExitKind = WorldExitKind.Portal, RouteId = RoutePlainsToRuinsPortal, Label = "개척 들판 포탈" },
                new WorldEdgeDef { TargetRegionId = RegionDesert, ExitKind = WorldExitKind.Interactable, RouteId = "route_desert_ruins", Label = "황혼 사막" },
            },
        });

        return g;
    }

    private void Add(WorldRegionDef region)
    {
        _regions[region.Id] = region;
        _ordered.Add(region);
    }

    public bool TryGetRegion(string regionId, out WorldRegionDef? region)
    {
        return _regions.TryGetValue(regionId, out region);
    }

    public int CountOpenWorldRegions()
    {
        int count = 0;
        foreach (WorldRegionDef r in _ordered)
        {
            if (!r.IsStarterEntry) count++;
        }
        return count;
    }

    public bool AreConnected(string fromId, string toId)
    {
        if (!_regions.TryGetValue(fromId, out WorldRegionDef? from)) return false;
        foreach (WorldEdgeDef edge in from.Edges)
        {
            if (string.Equals(edge.TargetRegionId, toId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }
}
