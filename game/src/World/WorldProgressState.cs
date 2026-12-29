#nullable enable
using System;
using System.Collections.Generic;

namespace Fronteris.World;

public sealed class RegionFootprintSummary
{
    public int BuiltCount { get; init; }
    public int TotalBuildSlots { get; init; }
    public int LitCampfires { get; init; }
    public int TotalCampfires { get; init; }
    public int DiscoveredLandmarks { get; init; }
    public int TotalLandmarks { get; init; }
    public int UnlockedRoutes { get; init; }
    public int TotalRoutes { get; init; }
}

/// <summary>
/// Persistent player-driven world state preserved across all map transitions.
/// Pure C# so it can be unit-tested independently and queried by every map node on load.
/// </summary>
public sealed class WorldProgressState
{
    public const string ResourceWood = "wood";
    public const string ResourceStone = "stone";
    public const string ResourceSlimeGel = "slime_gel";
    public const string ResourceHide = "hide";

    public event Action? StateChanged;

    public string CurrentRegionId { get; set; } = WorldGraphData.RegionTutorial;
    public HashSet<string> VisitedRegions { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> DiscoveredLandmarks { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, int> Resources { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        [ResourceWood] = 0,
        [ResourceStone] = 0,
        [ResourceSlimeGel] = 0,
        [ResourceHide] = 0,
    };
    public HashSet<string> ObtainedRelics { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> HarvestedNodeIds { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> LitCampfires { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> BuiltStructures { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> UnlockedRoutes { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? BookmarkedRegionId { get; private set; }

    public int Wood => GetResource(ResourceWood);
    public int Stone => GetResource(ResourceStone);
    public int SlimeGel => GetResource(ResourceSlimeGel);
    public int Hide => GetResource(ResourceHide);

    public static string GetResourceDisplayName(string resourceId) => resourceId switch
    {
        ResourceWood => "목재",
        ResourceStone => "석재",
        ResourceSlimeGel => "슬라임 젤",
        ResourceHide => "가죽",
        _ => resourceId,
    };

    public void MarkRegionVisited(string regionId)
    {
        if (string.IsNullOrWhiteSpace(regionId)) return;
        CurrentRegionId = regionId;
        VisitedRegions.Add(regionId);
        StateChanged?.Invoke();
    }

    public int GetResource(string resourceId)
    {
        return Resources.TryGetValue(resourceId, out int val) ? val : 0;
    }

    public void AddResource(string resourceId, int amount)
    {
        if (string.IsNullOrWhiteSpace(resourceId) || amount <= 0) return;
        Resources[resourceId] = GetResource(resourceId) + amount;
        StateChanged?.Invoke();
    }

    public bool HasResources(int woodCost, int stoneCost)
    {
        return Wood >= woodCost && Stone >= stoneCost;
    }

    public bool TrySpendResources(int woodCost, int stoneCost)
    {
        if (!HasResources(woodCost, stoneCost)) return false;
        if (woodCost > 0) Resources[ResourceWood] = Wood - woodCost;
        if (stoneCost > 0) Resources[ResourceStone] = Stone - stoneCost;
        StateChanged?.Invoke();
        return true;
    }

    public bool IsHarvested(string nodeId) => HarvestedNodeIds.Contains(nodeId);

    public bool TryHarvestNode(string nodeId, string resourceId, int yieldAmount)
    {
        if (string.IsNullOrWhiteSpace(nodeId) || HarvestedNodeIds.Contains(nodeId))
        {
            return false;
        }
        HarvestedNodeIds.Add(nodeId);
        if (yieldAmount > 0 && !string.IsNullOrWhiteSpace(resourceId))
        {
            Resources[resourceId] = GetResource(resourceId) + yieldAmount;
        }
        StateChanged?.Invoke();
        return true;
    }

    public bool IsCampfireLit(string campfireId) => LitCampfires.Contains(campfireId);

    public bool TryLightCampfire(string campfireId)
    {
        if (string.IsNullOrWhiteSpace(campfireId) || !LitCampfires.Add(campfireId))
        {
            return false;
        }
        StateChanged?.Invoke();
        return true;
    }

    public bool IsStructureBuilt(string slotId) => BuiltStructures.Contains(slotId);

    public bool TryBuildStructure(string slotId, int woodCost, int stoneCost)
    {
        if (string.IsNullOrWhiteSpace(slotId) || BuiltStructures.Contains(slotId))
        {
            return false;
        }
        if (!HasResources(woodCost, stoneCost))
        {
            return false;
        }
        if (woodCost > 0) Resources[ResourceWood] = Wood - woodCost;
        if (stoneCost > 0) Resources[ResourceStone] = Stone - stoneCost;
        BuiltStructures.Add(slotId);
        StateChanged?.Invoke();
        return true;
    }

    public bool HasRelic(string relicId)
    {
        return !string.IsNullOrWhiteSpace(relicId) && ObtainedRelics.Contains(relicId);
    }

    public bool TryCollectRelic(string relicId, string? landmarkId = null)
    {
        if (string.IsNullOrWhiteSpace(relicId) || !ObtainedRelics.Add(relicId))
        {
            return false;
        }
        if (!string.IsNullOrWhiteSpace(landmarkId))
        {
            DiscoveredLandmarks.Add(landmarkId);
        }
        StateChanged?.Invoke();
        return true;
    }

    public bool DiscoverLandmark(string landmarkId)
    {
        if (string.IsNullOrWhiteSpace(landmarkId) || !DiscoveredLandmarks.Add(landmarkId))
        {
            return false;
        }
        StateChanged?.Invoke();
        return true;
    }

    public bool IsRouteUnlocked(string routeId, string? requiredRelicId)
    {
        if (string.IsNullOrWhiteSpace(requiredRelicId)) return true;
        return !string.IsNullOrWhiteSpace(routeId) && UnlockedRoutes.Contains(routeId);
    }

    public bool TryUnlockRoute(string routeId, string? requiredRelicId, string? landmarkId = null)
    {
        if (string.IsNullOrWhiteSpace(routeId)) return false;
        if (UnlockedRoutes.Contains(routeId)) return true;
        if (!string.IsNullOrWhiteSpace(requiredRelicId) && !ObtainedRelics.Contains(requiredRelicId))
        {
            return false;
        }

        UnlockedRoutes.Add(routeId);
        if (!string.IsNullOrWhiteSpace(landmarkId))
        {
            DiscoveredLandmarks.Add(landmarkId);
        }
        StateChanged?.Invoke();
        return true;
    }

    public void ToggleBookmark(string regionId)
    {
        if (string.Equals(BookmarkedRegionId, regionId, StringComparison.OrdinalIgnoreCase))
        {
            BookmarkedRegionId = null;
        }
        else
        {
            BookmarkedRegionId = regionId;
        }
        StateChanged?.Invoke();
    }

    public RegionFootprintSummary GetRegionFootprints(WorldRegionDef region)
    {
        int built = 0;
        foreach (string id in region.RegionStructureIds)
        {
            if (BuiltStructures.Contains(id)) built++;
        }

        int lit = 0;
        foreach (string id in region.RegionCampfireIds)
        {
            if (LitCampfires.Contains(id)) lit++;
        }

        int landmarks = 0;
        foreach (string id in region.RegionLandmarkIds)
        {
            if (DiscoveredLandmarks.Contains(id)) landmarks++;
        }

        int routes = 0;
        foreach (string id in region.RegionRouteIds)
        {
            if (UnlockedRoutes.Contains(id)) routes++;
        }

        return new RegionFootprintSummary
        {
            BuiltCount = built,
            TotalBuildSlots = region.RegionStructureIds.Count,
            LitCampfires = lit,
            TotalCampfires = region.RegionCampfireIds.Count,
            DiscoveredLandmarks = landmarks,
            TotalLandmarks = region.RegionLandmarkIds.Count,
            UnlockedRoutes = routes,
            TotalRoutes = region.RegionRouteIds.Count,
        };
    }
}
