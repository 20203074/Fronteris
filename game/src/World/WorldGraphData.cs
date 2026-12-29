#nullable enable
using System;
using System.Collections.Generic;

namespace Fronteris.World;

public enum WorldExitKind
{
    Boundary = 0,
    Interactable = 1,
    Portal = 2,
}

public sealed class WorldEdgeDef
{
    public string TargetRegionId { get; init; } = string.Empty;
    public WorldExitKind ExitKind { get; init; }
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
    public List<WorldEdgeDef> Edges { get; init; } = new();
    public List<string> RegionStructureIds { get; init; } = new();
    public List<string> RegionCampfireIds { get; init; } = new();
    public List<string> RegionLandmarkIds { get; init; } = new();
    public List<string> RegionRouteIds { get; init; } = new();
}

/// <summary>
/// Semi-open Fronteris world graph:
/// tutorial (시작 공터) <-> town (거점 마을) <-> plains (개척 들판)
/// and 3 semi-open frontier branches from plains:
///   - Mountain branch: mountain -> snowfield
///   - Forest branch:   forest_lake -> final_zone
///   - Eastern branch:  desert -> ruins (+ ancient ruins portal shortcut from plains)
/// Total: 1 starting glade + 8 open-world regions (9 graph nodes).
/// </summary>
public sealed class WorldGraphData
{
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

    public IReadOnlyDictionary<string, WorldRegionDef> Regions => _regions;
    public IReadOnlyList<WorldRegionDef> OrderedRegions => _ordered;

    private readonly Dictionary<string, WorldRegionDef> _regions = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<WorldRegionDef> _ordered = new();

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
