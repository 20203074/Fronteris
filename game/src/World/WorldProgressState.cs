#nullable enable
using System;
using System.Collections.Generic;

namespace Fronteris.World;

public enum WaystoneUnlockScope
{
    Personal = 0, // 개인 개척
    Party = 1,    // 파티 개척
    Guild = 2,    // 길드 개척
    Server = 3,   // 서버 개척
}

public sealed class WaystoneRecord
{
    public string WaystoneId { get; init; } = string.Empty;
    public string RegionId { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public WaystoneUnlockScope Scope { get; set; } = WaystoneUnlockScope.Personal;
    public string PioneerName { get; set; } = "프론테리스 여행자";
    public bool IsUnlocked { get; set; }
    public DateTimeOffset? UnlockedAt { get; set; }
}

public sealed class ShopItemDef
{
    public string Id { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public int GoldCost { get; init; }
    public bool IsConsumable { get; init; }
    public int AttackBonus { get; init; }
    public int DefenseBonus { get; init; }
    public bool IsWeapon { get; init; }
}

public sealed class CraftRecipeDef
{
    public string Id { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public int WoodCost { get; init; }
    public int StoneCost { get; init; }
    public int SlimeGelCost { get; init; }
    public int HideCost { get; init; }
    public int AttackBonus { get; init; }
    public int DefenseBonus { get; init; }
    public bool IsWeapon { get; init; }
}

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
/// Persistent player-driven MMORPG world state preserved across all map transitions.
/// Pure C# (zero Godot node dependency) so W_T1..W_T8 unit tests run cleanly via dotnet fsi.
/// Includes:
///   - Concentric 3-Ring Waystone records & 4-scope MMORPG unlock model (Personal/Party/Guild/Server)
///   - Uncharted Fog clearing state
///   - Diegetic Capital Merchant Shop, Blacksmith Equipment Crafting & Combat Growth (Gold/EXP/Level/ATK/DEF)
///   - Legacy gathering, hub construction, campfire lighting, relic & bookmark persistence
/// </summary>
public sealed class WorldProgressState
{
    public const string ResourceWood = "wood";
    public const string ResourceStone = "stone";
    public const string ResourceSlimeGel = "slime_gel";
    public const string ResourceHide = "hide";

    public static readonly IReadOnlyList<ShopItemDef> CapitalShopCatalog = new[]
    {
        new ShopItemDef { Id = "item_potion_red", DisplayName = "여행자 회복 물약", Description = "체력 즉시 회복 (소모품)", GoldCost = 30, IsConsumable = true },
        new ShopItemDef { Id = "shop_steel_dagger", DisplayName = "개척자 보조 단검", Description = "공격력 +12 (장착)", GoldCost = 85, AttackBonus = 12, IsWeapon = true },
        new ShopItemDef { Id = "shop_traveler_cloak", DisplayName = "바람막이 여행 망토", Description = "방어력 +8 (장착)", GoldCost = 75, DefenseBonus = 8, IsWeapon = false },
    };

    public static readonly IReadOnlyList<CraftRecipeDef> BlacksmithRecipes = new[]
    {
        new CraftRecipeDef { Id = "craft_frontier_blade", DisplayName = "개척자의 강철 검", Description = "공격력 +18 · 대장간 단조 무기", WoodCost = 2, StoneCost = 2, AttackBonus = 18, IsWeapon = true },
        new CraftRecipeDef { Id = "craft_gel_buckler", DisplayName = "정제 젤 수호 방패", Description = "방어력 +14 · 슬라임 젤 강화 코팅", WoodCost = 1, SlimeGelCost = 2, DefenseBonus = 14, IsWeapon = false },
        new CraftRecipeDef { Id = "craft_boar_pauldron", DisplayName = "야수 가죽 견갑", Description = "공격력 +10 · 방어력 +12", StoneCost = 1, HideCost = 2, AttackBonus = 10, DefenseBonus = 12, IsWeapon = false },
    };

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

    // MMORPG Waystone Registry (4 unlock scopes supported: Personal, Party, Guild, Server)
    public Dictionary<string, WaystoneRecord> Waystones { get; } = new(StringComparer.OrdinalIgnoreCase);

    // Diegetic RPG Progression (Shop / Blacksmith / Combat Drops & EXP)
    public int Gold { get; private set; } = 120;
    public int Potions { get; private set; } = 2;
    public int PlayerLevel { get; private set; } = 1;
    public int PlayerExp { get; private set; }
    public int ExpToNextLevel => 100 + (PlayerLevel - 1) * 60;
    public int BonusSkillPoints { get; private set; }
    public bool HasUnseenSkillGrowthBadge { get; private set; }
    public int EquippedAttackBonus { get; private set; }
    public int EquippedDefenseBonus { get; private set; }
    public string EquippedWeaponName { get; private set; } = "기본 무장";
    public string EquippedArmorName { get; private set; } = "여행자 복장";
    public HashSet<string> OwnedEquipmentIds { get; } = new(StringComparer.OrdinalIgnoreCase);

    public int Wood => GetResource(ResourceWood);
    public int Stone => GetResource(ResourceStone);
    public int SlimeGel => GetResource(ResourceSlimeGel);
    public int Hide => GetResource(ResourceHide);

    public WorldProgressState()
    {
        // Initialize Ring 0 & Ring 1 pre-established blue Waystones + Ring 2 dormant socket
        Waystones[WorldGraphData.WaystoneCapital] = new WaystoneRecord
        {
            WaystoneId = WorldGraphData.WaystoneCapital,
            RegionId = WorldGraphData.RegionCapital,
            DisplayName = "중앙 대도시 세계수 전이석",
            Scope = WaystoneUnlockScope.Server,
            PioneerName = "선대 개척단",
            IsUnlocked = true,
            UnlockedAt = DateTimeOffset.UtcNow,
        };
        Waystones[WorldGraphData.WaystoneEastFrontier] = new WaystoneRecord
        {
            WaystoneId = WorldGraphData.WaystoneEastFrontier,
            RegionId = WorldGraphData.RegionEastFrontier,
            DisplayName = "동부 개척지 전이석",
            Scope = WaystoneUnlockScope.Server,
            PioneerName = "선대 개척단",
            IsUnlocked = true,
            UnlockedAt = DateTimeOffset.UtcNow,
        };
        Waystones[WorldGraphData.WaystoneNorthUncharted] = new WaystoneRecord
        {
            WaystoneId = WorldGraphData.WaystoneNorthUncharted,
            RegionId = WorldGraphData.RegionNorthUncharted,
            DisplayName = "북부 미개척 협곡 전이석",
            Scope = WaystoneUnlockScope.Personal,
            PioneerName = string.Empty,
            IsUnlocked = false,
            UnlockedAt = null,
        };
    }

    public static string GetWaystoneScopeLabel(WaystoneUnlockScope scope) => scope switch
    {
        WaystoneUnlockScope.Personal => "개인 개척",
        WaystoneUnlockScope.Party => "파티 개척",
        WaystoneUnlockScope.Guild => "길드 개척",
        WaystoneUnlockScope.Server => "서버 개척",
        _ => "개인 개척",
    };

    public static string GetResourceDisplayName(string resourceId) => resourceId switch
    {
        ResourceWood => "목재",
        ResourceStone => "석재",
        ResourceSlimeGel => "슬라임 젤",
        ResourceHide => "가죽",
        _ => resourceId,
    };

    // =========================================================================
    // WAYSTONE & UNCHARTED FOG SYSTEM
    // =========================================================================
    public bool IsWaystoneUnlocked(string waystoneId)
    {
        return !string.IsNullOrWhiteSpace(waystoneId)
            && Waystones.TryGetValue(waystoneId, out WaystoneRecord? rec)
            && rec.IsUnlocked;
    }

    public WaystoneRecord? GetRegionWaystone(string regionId)
    {
        foreach (WaystoneRecord rec in Waystones.Values)
        {
            if (string.Equals(rec.RegionId, regionId, StringComparison.OrdinalIgnoreCase))
            {
                return rec;
            }
        }
        return null;
    }

    public bool IsRegionWaystoneUnlocked(string regionId)
    {
        WaystoneRecord? rec = GetRegionWaystone(regionId);
        return rec != null && rec.IsUnlocked;
    }

    public bool IsRegionInUnchartedFog(string regionId, WorldGraphData? graph = null)
    {
        if (graph != null && graph.TryGetRegion(regionId, out WorldRegionDef? def) && def != null)
        {
            if (!def.StartsInUnchartedFog) return false;
            return !IsRegionWaystoneUnlocked(regionId);
        }
        if (string.Equals(regionId, WorldGraphData.RegionNorthUncharted, StringComparison.OrdinalIgnoreCase))
        {
            return !IsWaystoneUnlocked(WorldGraphData.WaystoneNorthUncharted);
        }
        return false;
    }

    public bool TryInstallWaystone(
        string waystoneId,
        string regionId,
        string displayName,
        WaystoneUnlockScope scope = WaystoneUnlockScope.Personal,
        string pioneerName = "프론테리스 여행자")
    {
        if (string.IsNullOrWhiteSpace(waystoneId) || string.IsNullOrWhiteSpace(regionId)) return false;

        if (Waystones.TryGetValue(waystoneId, out WaystoneRecord? existing) && existing.IsUnlocked)
        {
            return false;
        }

        Waystones[waystoneId] = new WaystoneRecord
        {
            WaystoneId = waystoneId,
            RegionId = regionId,
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? $"{regionId} 전이석" : displayName,
            Scope = scope,
            PioneerName = string.IsNullOrWhiteSpace(pioneerName) ? "프론테리스 여행자" : pioneerName,
            IsUnlocked = true,
            UnlockedAt = DateTimeOffset.UtcNow,
        };

        VisitedRegions.Add(regionId);
        DiscoveredLandmarks.Add($"{regionId}_waystone");
        UnlockedRoutes.Add($"route_{regionId}_waystone_return");
        StateChanged?.Invoke();
        return true;
    }

    public bool SetWaystoneScope(string waystoneId, WaystoneUnlockScope scope)
    {
        if (!Waystones.TryGetValue(waystoneId, out WaystoneRecord? rec)) return false;
        rec.Scope = scope;
        StateChanged?.Invoke();
        return true;
    }

    // =========================================================================
    // DIEGETIC ECONOMY, MERCHANT SHOP, BLACKSMITH CRAFTING & COMBAT GROWTH
    // =========================================================================
    public void AddGold(int amount)
    {
        if (amount <= 0) return;
        Gold += amount;
        StateChanged?.Invoke();
    }

    public bool AddExp(int amount)
    {
        if (amount <= 0) return false;
        PlayerExp += amount;
        bool leveled = false;
        while (PlayerExp >= ExpToNextLevel)
        {
            PlayerExp -= ExpToNextLevel;
            PlayerLevel++;
            BonusSkillPoints++;
            HasUnseenSkillGrowthBadge = true;
            leveled = true;
        }
        StateChanged?.Invoke();
        return leveled;
    }

    public void AcknowledgeSkillGrowthBadge()
    {
        if (!HasUnseenSkillGrowthBadge) return;
        HasUnseenSkillGrowthBadge = false;
        StateChanged?.Invoke();
    }

    public bool TryBuyShopItem(string itemId, out string message)
    {
        ShopItemDef? item = null;
        foreach (ShopItemDef s in CapitalShopCatalog)
        {
            if (string.Equals(s.Id, itemId, StringComparison.OrdinalIgnoreCase)) { item = s; break; }
        }
        if (item == null) { message = "알 수 없는 상품입니다."; return false; }
        if (!item.IsConsumable && OwnedEquipmentIds.Contains(item.Id)) { message = "이미 보유 중인 장비입니다."; return false; }
        if (Gold < item.GoldCost) { message = $"골드 부족 ({item.GoldCost} G 필요)"; return false; }

        Gold -= item.GoldCost;
        if (item.IsConsumable)
        {
            Potions++;
            message = $"{item.DisplayName} 구매 완료 (보유 {Potions}개)";
        }
        else
        {
            OwnedEquipmentIds.Add(item.Id);
            ApplyEquipmentBonuses(item.DisplayName, item.AttackBonus, item.DefenseBonus, item.IsWeapon);
            message = $"{item.DisplayName} 구매 및 장착 완료!";
        }
        StateChanged?.Invoke();
        return true;
    }

    public bool CanCraftRecipe(CraftRecipeDef r)
    {
        return !OwnedEquipmentIds.Contains(r.Id)
            && Wood >= r.WoodCost
            && Stone >= r.StoneCost
            && SlimeGel >= r.SlimeGelCost
            && Hide >= r.HideCost;
    }

    public bool TryCraftRecipe(string recipeId, out string message)
    {
        CraftRecipeDef? r = null;
        foreach (CraftRecipeDef c in BlacksmithRecipes)
        {
            if (string.Equals(c.Id, recipeId, StringComparison.OrdinalIgnoreCase)) { r = c; break; }
        }
        if (r == null) { message = "알 수 없는 제작법입니다."; return false; }
        if (OwnedEquipmentIds.Contains(r.Id)) { message = "이미 제작 완료한 장비입니다."; return false; }
        if (!CanCraftRecipe(r)) { message = "제작 재료가 부족합니다."; return false; }

        if (r.WoodCost > 0) Resources[ResourceWood] = Wood - r.WoodCost;
        if (r.StoneCost > 0) Resources[ResourceStone] = Stone - r.StoneCost;
        if (r.SlimeGelCost > 0) Resources[ResourceSlimeGel] = SlimeGel - r.SlimeGelCost;
        if (r.HideCost > 0) Resources[ResourceHide] = Hide - r.HideCost;

        OwnedEquipmentIds.Add(r.Id);
        ApplyEquipmentBonuses(r.DisplayName, r.AttackBonus, r.DefenseBonus, r.IsWeapon);
        message = $"{r.DisplayName} 단조 및 장착 완료!";
        StateChanged?.Invoke();
        return true;
    }

    private void ApplyEquipmentBonuses(string name, int atk, int def, bool isWeapon)
    {
        if (isWeapon)
        {
            EquippedWeaponName = name;
            EquippedAttackBonus = Math.Max(EquippedAttackBonus, atk);
            EquippedDefenseBonus += def;
        }
        else
        {
            EquippedArmorName = name;
            EquippedAttackBonus += atk;
            EquippedDefenseBonus = Math.Max(EquippedDefenseBonus, def);
        }
    }

    // =========================================================================
    // EXISTING PERSISTENT WORLD METHODS (100% W_T1..W_T6 COMPATIBLE!)
    // =========================================================================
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

    public bool HasResources(int woodCost, int stoneCost) => Wood >= woodCost && Stone >= stoneCost;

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
        if (string.IsNullOrWhiteSpace(nodeId) || HarvestedNodeIds.Contains(nodeId)) return false;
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
        if (string.IsNullOrWhiteSpace(campfireId) || !LitCampfires.Add(campfireId)) return false;
        StateChanged?.Invoke();
        return true;
    }

    public bool IsStructureBuilt(string slotId) => BuiltStructures.Contains(slotId);

    public bool TryBuildStructure(string slotId, int woodCost, int stoneCost)
    {
        if (string.IsNullOrWhiteSpace(slotId) || BuiltStructures.Contains(slotId)) return false;
        if (!HasResources(woodCost, stoneCost)) return false;
        if (woodCost > 0) Resources[ResourceWood] = Wood - woodCost;
        if (stoneCost > 0) Resources[ResourceStone] = Stone - stoneCost;
        BuiltStructures.Add(slotId);
        StateChanged?.Invoke();
        return true;
    }

    public bool HasRelic(string relicId) => !string.IsNullOrWhiteSpace(relicId) && ObtainedRelics.Contains(relicId);

    public bool TryCollectRelic(string relicId, string? landmarkId = null)
    {
        if (string.IsNullOrWhiteSpace(relicId) || !ObtainedRelics.Add(relicId)) return false;
        if (!string.IsNullOrWhiteSpace(landmarkId)) DiscoveredLandmarks.Add(landmarkId);
        StateChanged?.Invoke();
        return true;
    }

    public bool DiscoverLandmark(string landmarkId)
    {
        if (string.IsNullOrWhiteSpace(landmarkId) || !DiscoveredLandmarks.Add(landmarkId)) return false;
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
        if (!string.IsNullOrWhiteSpace(requiredRelicId) && !ObtainedRelics.Contains(requiredRelicId)) return false;
        UnlockedRoutes.Add(routeId);
        if (!string.IsNullOrWhiteSpace(landmarkId)) DiscoveredLandmarks.Add(landmarkId);
        StateChanged?.Invoke();
        return true;
    }

    public void ToggleBookmark(string regionId)
    {
        BookmarkedRegionId = string.Equals(BookmarkedRegionId, regionId, StringComparison.OrdinalIgnoreCase) ? null : regionId;
        StateChanged?.Invoke();
    }

    public RegionFootprintSummary GetRegionFootprints(WorldRegionDef region)
    {
        int built = 0;
        foreach (string id in region.RegionStructureIds) if (BuiltStructures.Contains(id)) built++;
        int lit = 0;
        foreach (string id in region.RegionCampfireIds) if (LitCampfires.Contains(id)) lit++;
        int landmarks = 0;
        foreach (string id in region.RegionLandmarkIds) if (DiscoveredLandmarks.Contains(id)) landmarks++;
        int routes = 0;
        foreach (string id in region.RegionRouteIds) if (UnlockedRoutes.Contains(id)) routes++;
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
