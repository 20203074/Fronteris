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
    public RankUnlockFlags RequiredRankUnlock { get; init; } = RankUnlockFlags.UnlockBasicForge;
    public int WoodCost { get; init; }
    public int StoneCost { get; init; }
    public int SlimeGelCost { get; init; }
    public int HideCost { get; init; }
    public string SpecialResourceId { get; init; } = string.Empty;
    public int SpecialResourceCost { get; init; }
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
/// Persistent Personal + Party Host World state preserved across all map transitions & JSON save slots.
/// Pure C# (zero Godot node dependency) so W_T1..W_T11 unit tests run cleanly via dotnet fsi.
/// Economy & Progression Model:
///   - ZERO direct gold or EXP dropped from monsters/world bosses (0G byproduct economy!)
///   - Players hunt monster byproducts -> turn in at Adventurer's Guild / NPCs for Gold + Guild Contribution
///   - 18-Tier Adventurer Rank System (E- through S+) unlocking Forge tiers, Boss Bounties, Shop Discounts & Gold Bonuses
/// </summary>
public sealed class WorldProgressState
{
    public const string ResourceWood = "wood";
    public const string ResourceStone = "stone";
    public const string ResourceSlimeGel = "slime_gel";
    public const string ResourceHide = "hide";
    public const string ResourceHornShard = "horn_shard";
    public const string ResourceBossGoldenTusk = "boss_golden_tusk";
    public const string ResourceBossRuneCore = "boss_rune_core";

    public static readonly IReadOnlyList<ShopItemDef> CapitalShopCatalog = new[]
    {
        new ShopItemDef { Id = "item_potion_red", DisplayName = "여행자 회복 물약", Description = "체력 즉시 회복 (소모품)", GoldCost = 50, IsConsumable = true },
        new ShopItemDef { Id = "shop_steel_dagger", DisplayName = "개척자 보조 단검", Description = "공격력 +12 (장착)", GoldCost = 100, AttackBonus = 12, IsWeapon = true },
        new ShopItemDef { Id = "shop_traveler_cloak", DisplayName = "바람막이 여행 망토", Description = "방어력 +8 (장착)", GoldCost = 85, DefenseBonus = 8, IsWeapon = false },
    };

    public static readonly IReadOnlyList<CraftRecipeDef> BlacksmithRecipes = new[]
    {
        new CraftRecipeDef
        {
            Id = "craft_frontier_blade",
            DisplayName = "개척자의 강철 검",
            Description = "공격력 +18 · 대장간 기본 단조 무기",
            RequiredRankUnlock = RankUnlockFlags.UnlockBasicForge,
            WoodCost = 2,
            StoneCost = 2,
            AttackBonus = 18,
            IsWeapon = true,
        },
        new CraftRecipeDef
        {
            Id = "craft_gel_buckler",
            DisplayName = "정제 젤 수호 방패",
            Description = "방어력 +14 · 슬라임 젤 강화 코팅",
            RequiredRankUnlock = RankUnlockFlags.UnlockBasicForge,
            WoodCost = 1,
            SlimeGelCost = 2,
            DefenseBonus = 14,
            IsWeapon = false,
        },
        new CraftRecipeDef
        {
            Id = "craft_boar_pauldron",
            DisplayName = "야수 가죽 견갑",
            Description = "공격력 +10 · 방어력 +12",
            RequiredRankUnlock = RankUnlockFlags.UnlockBasicForge,
            StoneCost = 1,
            HideCost = 2,
            AttackBonus = 10,
            DefenseBonus = 12,
            IsWeapon = false,
        },
        new CraftRecipeDef
        {
            Id = "craft_sovereign_greatsword",
            DisplayName = "군주 엄니 대검",
            Description = "공격력 +34 · 동부 월드 보스 희귀 소재 단조",
            RequiredRankUnlock = RankUnlockFlags.UnlockNorthExpeditionAndBossForge,
            StoneCost = 2,
            SpecialResourceId = ResourceBossGoldenTusk,
            SpecialResourceCost = 1,
            AttackBonus = 34,
            IsWeapon = true,
        },
        new CraftRecipeDef
        {
            Id = "craft_warden_aegis_armor",
            DisplayName = "고대 룬 수호갑옷",
            Description = "방어력 +28 · 공격력 +8 · 북부 월드 보스 희귀 소재 단조",
            RequiredRankUnlock = RankUnlockFlags.UnlockNorthExpeditionAndBossForge,
            HideCost = 2,
            SpecialResourceId = ResourceBossRuneCore,
            SpecialResourceCost = 1,
            AttackBonus = 8,
            DefenseBonus = 28,
            IsWeapon = false,
        },
    };

    public event Action? StateChanged;
    public event Action<RankPromotionResult>? RankPromoted;

    // Host World & Party Session Metadata
    public string WorldName { get; set; } = "프론테리스 자유 개척 월드";
    public string HostPlayerName { get; set; } = "호스트 개척자";
    public string HostInviteCode { get; set; } = "FRN742";
    public WaystoneUnlockScope SessionDefaultWaystoneScope { get; set; } = WaystoneUnlockScope.Personal;
    public int MaxPartySize { get; set; } = 4;
    public DateTimeOffset? LastSavedAtUtc { get; set; }

    public string CurrentRegionId { get; set; } = WorldGraphData.RegionTutorial;
    public HashSet<string> VisitedRegions { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> DiscoveredLandmarks { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, int> Resources { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        [ResourceWood] = 0,
        [ResourceStone] = 0,
        [ResourceSlimeGel] = 0,
        [ResourceHide] = 0,
        [ResourceHornShard] = 0,
        [ResourceBossGoldenTusk] = 0,
        [ResourceBossRuneCore] = 0,
    };
    public HashSet<string> ObtainedRelics { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> HarvestedNodeIds { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> LitCampfires { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> BuiltStructures { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> UnlockedRoutes { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? BookmarkedRegionId { get; private set; }

    // Waystone Registry (4 unlock scopes supported: Personal, Party, Guild, Server)
    public Dictionary<string, WaystoneRecord> Waystones { get; } = new(StringComparer.OrdinalIgnoreCase);

    // Adventurer's Guild & NPC Short Story Quests + Repeatable Delivery Counters
    public Dictionary<string, QuestProgressEntry> Quests { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, int> RepeatableDeliveryCounts { get; } = new(StringComparer.OrdinalIgnoreCase);

    // Regional World Boss Defeat Counts (first & cumulative kills)
    public Dictionary<string, int> BossDefeatCounts { get; } = new(StringComparer.OrdinalIgnoreCase);

    // 18-Tier Adventurer Rank & Guild Contribution Progression (E- through S+, zero Lv/EXP!)
    public int Gold { get; private set; } = 120;
    public int Potions { get; private set; } = 2;
    public int CurrentRankIndex { get; private set; }
    public int Contribution { get; private set; }
    public AdventurerRankDef CurrentRank => AdventurerRankCatalog.GetByIndex(CurrentRankIndex);
    public string CurrentRankCode => CurrentRank.Code;
    public string CurrentRankTitle => CurrentRank.Title;
    public int ShopDiscountPercent => CurrentRank.ShopDiscountPercent;
    public int QuestGoldBonusPercent => CurrentRank.QuestGoldBonusPercent;
    public int? NextRankContribution => AdventurerRankCatalog.GetNextRank(CurrentRankIndex)?.RequiredContribution;
    public string? NextRankCode => AdventurerRankCatalog.GetNextRank(CurrentRankIndex)?.Code;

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
    public int HornShard => GetResource(ResourceHornShard);
    public int BossGoldenTusk => GetResource(ResourceBossGoldenTusk);
    public int BossRuneCore => GetResource(ResourceBossRuneCore);

    public WorldProgressState()
    {
        InitDefaultWaystones();
    }

    private void InitDefaultWaystones()
    {
        Waystones.Clear();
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
        ResourceHide => "야수 가죽",
        ResourceHornShard => "거친 뿔 조각",
        ResourceBossGoldenTusk => "군주의 황금 엄니",
        ResourceBossRuneCore => "고대 룬 핵심",
        _ => resourceId,
    };

    public void SetHostSessionMetadata(string worldName, string hostPlayerName, string inviteCode, WaystoneUnlockScope defaultScope)
    {
        if (!string.IsNullOrWhiteSpace(worldName)) WorldName = worldName.Trim();
        if (!string.IsNullOrWhiteSpace(hostPlayerName)) HostPlayerName = hostPlayerName.Trim();
        if (!string.IsNullOrWhiteSpace(inviteCode)) HostInviteCode = inviteCode.Trim().ToUpperInvariant();
        SessionDefaultWaystoneScope = defaultScope;
        StateChanged?.Invoke();
    }

    // =========================================================================
    // 18-TIER ADVENTURER RANK & CONTRIBUTION ENGINE (E- ~ S+)
    // =========================================================================
    public bool HasRankUnlock(RankUnlockFlags flag) => AdventurerRankCatalog.HasUnlock(CurrentRankIndex, flag);

    public bool IsQuestUnlockedByRank(QuestDef def) => CurrentRankIndex >= def.RequiredRankIndex;

    public bool IsRecipeUnlockedByRank(CraftRecipeDef r) => HasRankUnlock(r.RequiredRankUnlock);

    public int GetDiscountedShopPrice(ShopItemDef item) => AdventurerRankCatalog.ApplyShopDiscount(item.GoldCost, CurrentRankIndex);

    public int GetBoostedQuestGold(QuestDef def) => AdventurerRankCatalog.ApplyQuestGoldBonus(def.RewardGold, CurrentRankIndex);

    public string FormatRankProgressShort()
    {
        int? next = NextRankContribution;
        return next.HasValue
            ? $"모험가 등급 [{CurrentRankCode}] (기여도 {Contribution}/{next.Value})"
            : $"모험가 등급 [{CurrentRankCode}] (기여도 {Contribution} · MAX)";
    }

    public RankPromotionResult AddContribution(int amount)
    {
        int oldIdx = CurrentRankIndex;
        AdventurerRankDef oldDef = AdventurerRankCatalog.GetByIndex(oldIdx);

        if (amount > 0)
        {
            Contribution += amount;
            int resolved = AdventurerRankCatalog.ResolveRankIndexForContribution(Contribution);
            if (resolved > CurrentRankIndex)
            {
                int gainedRanks = resolved - CurrentRankIndex;
                CurrentRankIndex = resolved;
                BonusSkillPoints += gainedRanks;
                HasUnseenSkillGrowthBadge = true;
            }
        }

        AdventurerRankDef newDef = AdventurerRankCatalog.GetByIndex(CurrentRankIndex);
        var result = new RankPromotionResult
        {
            Promoted = CurrentRankIndex > oldIdx,
            OldRankIndex = oldIdx,
            NewRankIndex = CurrentRankIndex,
            OldRankCode = oldDef.Code,
            NewRankCode = newDef.Code,
            NewTitle = newDef.Title,
            NewShopDiscountPercent = newDef.ShopDiscountPercent,
            NewQuestGoldBonusPercent = newDef.QuestGoldBonusPercent,
        };

        if (result.Promoted)
        {
            for (int r = oldIdx + 1; r <= CurrentRankIndex; r++)
            {
                string headline = AdventurerRankCatalog.GetByIndex(r).PromotionHeadline;
                if (!string.IsNullOrWhiteSpace(headline))
                {
                    result.NewlyUnlockedSummaries.Add(headline);
                }
            }
            RankPromoted?.Invoke(result);
        }

        StateChanged?.Invoke();
        return result;
    }

    // =========================================================================
    // ADVENTURER'S GUILD DELIVERIES, RANK-GATED CONTRACTS & NPC SHORT QUESTS
    // =========================================================================
    public QuestStatus GetQuestStatus(string questId)
    {
        if (!QuestCatalog.TryGet(questId, out QuestDef? def) || def == null) return QuestStatus.Available;
        if (def.IsRepeatable)
        {
            if (!IsQuestUnlockedByRank(def)) return QuestStatus.Available;
            return IsQuestObjectiveMet(def) ? QuestStatus.ReadyToTurnIn : QuestStatus.Available;
        }
        if (!Quests.TryGetValue(questId, out QuestProgressEntry? entry)) return QuestStatus.Available;
        if (entry.Status == QuestStatus.Completed) return QuestStatus.Completed;
        if (entry.Status == QuestStatus.Active || entry.Status == QuestStatus.ReadyToTurnIn)
        {
            return IsQuestObjectiveMet(def) ? QuestStatus.ReadyToTurnIn : QuestStatus.Active;
        }
        return QuestStatus.Available;
    }

    public int GetRepeatableDeliveryCount(string questId)
    {
        return RepeatableDeliveryCounts.TryGetValue(questId, out int c) ? c : 0;
    }

    public bool IsQuestObjectiveMet(QuestDef def)
    {
        switch (def.ObjectiveKind)
        {
            case QuestObjectiveKind.CollectResources:
                bool okA = string.IsNullOrEmpty(def.RequiredResourceA) || GetResource(def.RequiredResourceA) >= def.RequiredAmountA;
                bool okB = string.IsNullOrEmpty(def.RequiredResourceB) || GetResource(def.RequiredResourceB) >= def.RequiredAmountB;
                return okA && okB;

            case QuestObjectiveKind.DefeatBoss:
                return GetBossDefeatCount(def.TargetBossId) > 0;

            case QuestObjectiveKind.InstallWaystoneOrDefeatBoss:
                return IsWaystoneUnlocked(def.TargetWaystoneId) || GetBossDefeatCount(def.TargetBossId) > 0;

            case QuestObjectiveKind.DiscoverLandmarkOrRegion:
                bool hitLm = !string.IsNullOrEmpty(def.TargetLandmarkId) && DiscoveredLandmarks.Contains(def.TargetLandmarkId);
                bool hitReg = !string.IsNullOrEmpty(def.TargetRegionVisitId) && VisitedRegions.Contains(def.TargetRegionVisitId);
                return hitLm || hitReg;

            default:
                return false;
        }
    }

    public string GetQuestProgressText(QuestDef def)
    {
        if (!IsQuestUnlockedByRank(def))
        {
            string reqCode = AdventurerRankCatalog.GetByIndex(def.RequiredRankIndex).Code;
            return $"모험가 등급 [{reqCode}] 이상 해금";
        }
        if (!def.IsRepeatable && GetQuestStatus(def.Id) == QuestStatus.Completed) return "완료됨";

        switch (def.ObjectiveKind)
        {
            case QuestObjectiveKind.CollectResources:
            {
                var parts = new List<string>();
                if (!string.IsNullOrEmpty(def.RequiredResourceA))
                {
                    int cur = GetResource(def.RequiredResourceA);
                    parts.Add($"{GetResourceDisplayName(def.RequiredResourceA)} {cur}/{def.RequiredAmountA}");
                }
                if (!string.IsNullOrEmpty(def.RequiredResourceB))
                {
                    int cur = GetResource(def.RequiredResourceB);
                    parts.Add($"{GetResourceDisplayName(def.RequiredResourceB)} {cur}/{def.RequiredAmountB}");
                }
                string baseStr = string.Join(" · ", parts);
                if (def.IsRepeatable)
                {
                    int cnt = GetRepeatableDeliveryCount(def.Id);
                    return cnt > 0 ? $"{baseStr} (누적 {cnt}회 납품)" : baseStr;
                }
                return baseStr;
            }
            case QuestObjectiveKind.DefeatBoss:
                return GetBossDefeatCount(def.TargetBossId) > 0 ? "토벌 완료 (1/1)" : "토벌 대기 (0/1)";

            case QuestObjectiveKind.InstallWaystoneOrDefeatBoss:
            {
                bool ws = IsWaystoneUnlocked(def.TargetWaystoneId);
                bool boss = GetBossDefeatCount(def.TargetBossId) > 0;
                if (ws && boss) return "전이석 & 보스 토벌 완료";
                if (ws) return "북부 전이석 설치 완료 (보고 가능)";
                if (boss) return "룬 수호자 토벌 완료 (보고 가능)";
                return "전이석 설치 또는 보스 토벌 (0/1)";
            }
            case QuestObjectiveKind.DiscoverLandmarkOrRegion:
                return IsQuestObjectiveMet(def) ? "확인 완료 (보고 가능)" : "현장 확인 대기 (0/1)";

            default:
                return string.Empty;
        }
    }

    public bool TryAcceptQuest(string questId, out string message)
    {
        if (!QuestCatalog.TryGet(questId, out QuestDef? def) || def == null)
        {
            message = "알 수 없는 의뢰입니다.";
            return false;
        }
        if (!IsQuestUnlockedByRank(def))
        {
            string reqCode = AdventurerRankCatalog.GetByIndex(def.RequiredRankIndex).Code;
            message = $"모험가 등급 [{reqCode}] 이상부터 수주할 수 있습니다.";
            return false;
        }
        if (def.IsRepeatable)
        {
            message = "반복 납품 의뢰는 부산물을 모으면 바로 납품할 수 있습니다.";
            return false;
        }
        QuestStatus cur = GetQuestStatus(questId);
        if (cur == QuestStatus.Completed) { message = "이미 완료한 의뢰입니다."; return false; }
        if (cur == QuestStatus.Active || cur == QuestStatus.ReadyToTurnIn) { message = "이미 진행 중인 의뢰입니다."; return false; }

        Quests[def.Id] = new QuestProgressEntry
        {
            QuestId = def.Id,
            Status = IsQuestObjectiveMet(def) ? QuestStatus.ReadyToTurnIn : QuestStatus.Active,
            AcceptedAtUtc = DateTimeOffset.UtcNow,
        };
        message = $"{def.TagLabel} {def.Title} 수주 완료!";
        StateChanged?.Invoke();
        return true;
    }

    public bool TryCompleteQuest(string questId, out string message)
    {
        return TryCompleteQuest(questId, out message, out _);
    }

    public bool TryCompleteQuest(string questId, out string message, out RankPromotionResult? promotion)
    {
        promotion = null;
        if (!QuestCatalog.TryGet(questId, out QuestDef? def) || def == null)
        {
            message = "알 수 없는 의뢰입니다.";
            return false;
        }
        if (!IsQuestUnlockedByRank(def))
        {
            string reqCode = AdventurerRankCatalog.GetByIndex(def.RequiredRankIndex).Code;
            message = $"모험가 등급 [{reqCode}] 이상부터 보고할 수 있습니다.";
            return false;
        }

        if (!def.IsRepeatable)
        {
            QuestStatus cur = GetQuestStatus(questId);
            if (cur == QuestStatus.Completed) { message = "이미 완료한 의뢰입니다."; return false; }
            if (cur == QuestStatus.Available) { message = "먼저 의뢰를 수주해 주세요."; return false; }
        }
        if (!IsQuestObjectiveMet(def))
        {
            message = "아직 의뢰 목표(부산물/조건)를 달성하지 못했습니다.";
            return false;
        }

        if (def.ConsumeResourcesOnTurnIn && def.ObjectiveKind == QuestObjectiveKind.CollectResources)
        {
            if (!string.IsNullOrEmpty(def.RequiredResourceA) && def.RequiredAmountA > 0)
            {
                Resources[def.RequiredResourceA] = Math.Max(0, GetResource(def.RequiredResourceA) - def.RequiredAmountA);
            }
            if (!string.IsNullOrEmpty(def.RequiredResourceB) && def.RequiredAmountB > 0)
            {
                Resources[def.RequiredResourceB] = Math.Max(0, GetResource(def.RequiredResourceB) - def.RequiredAmountB);
            }
        }

        if (def.IsRepeatable)
        {
            RepeatableDeliveryCounts[def.Id] = GetRepeatableDeliveryCount(def.Id) + 1;
        }
        else
        {
            if (!Quests.TryGetValue(def.Id, out QuestProgressEntry? entry))
            {
                entry = new QuestProgressEntry { QuestId = def.Id, AcceptedAtUtc = DateTimeOffset.UtcNow };
                Quests[def.Id] = entry;
            }
            entry.Status = QuestStatus.Completed;
            entry.CompletedAtUtc = DateTimeOffset.UtcNow;
        }

        // Apply current Adventurer Rank's Guild Gold Bonus!
        int awardedGold = GetBoostedQuestGold(def);
        if (awardedGold > 0) Gold += awardedGold;
        if (def.RewardPotions > 0) Potions += def.RewardPotions;
        if (!string.IsNullOrEmpty(def.RewardResourceId) && def.RewardResourceAmount > 0)
        {
            Resources[def.RewardResourceId] = GetResource(def.RewardResourceId) + def.RewardResourceAmount;
        }

        if (def.RewardContribution > 0)
        {
            promotion = AddContribution(def.RewardContribution);
        }
        else
        {
            StateChanged?.Invoke();
        }

        string bonusTag = QuestGoldBonusPercent > 0 ? $" (등급 보너스 +{QuestGoldBonusPercent}%)" : "";
        message = $"{def.Title} 완료! +{awardedGold}G{bonusTag} · 기여도 +{def.RewardContribution}";
        return true;
    }

    public List<QuestDef> GetTrackedActiveQuests(int maxCount = 3)
    {
        var list = new List<QuestDef>();
        foreach (QuestDef q in QuestCatalog.All)
        {
            if (q.IsRepeatable) continue;
            if (GetQuestStatus(q.Id) == QuestStatus.ReadyToTurnIn)
            {
                list.Add(q);
                if (list.Count >= maxCount) return list;
            }
        }
        foreach (QuestDef q in QuestCatalog.All)
        {
            if (q.IsRepeatable) continue;
            if (GetQuestStatus(q.Id) == QuestStatus.Active)
            {
                list.Add(q);
                if (list.Count >= maxCount) return list;
            }
        }
        return list;
    }

    public string GetOverheadMarkerForBoard()
    {
        bool hasAvailable = false;
        foreach (QuestDef q in QuestCatalog.GetBoardQuests())
        {
            if (!IsQuestUnlockedByRank(q)) continue;
            QuestStatus st = GetQuestStatus(q.Id);
            if (st == QuestStatus.ReadyToTurnIn) return "?";
            if (st == QuestStatus.Available && !q.IsRepeatable) hasAvailable = true;
        }
        return hasAvailable ? "!" : string.Empty;
    }

    public string GetOverheadMarkerForNpc(string giverNpcId)
    {
        if (string.IsNullOrWhiteSpace(giverNpcId)) return string.Empty;
        bool hasAvailable = false;
        foreach (QuestDef q in QuestCatalog.GetNpcQuests(giverNpcId))
        {
            if (!IsQuestUnlockedByRank(q)) continue;
            QuestStatus st = GetQuestStatus(q.Id);
            if (st == QuestStatus.ReadyToTurnIn) return "?";
            if (st == QuestStatus.Available) hasAvailable = true;
        }
        return hasAvailable ? "!" : string.Empty;
    }

    // =========================================================================
    // 0G MONSTER & REGIONAL WORLD BOSS BYPRODUCT DROPS (ZERO DIRECT GOLD / EXP!)
    // =========================================================================
    public void RecordMonsterByproductDrop(
        string primaryResourceId,
        int primaryAmount,
        string? secondaryResourceId = null,
        int secondaryAmount = 0)
    {
        if (!string.IsNullOrWhiteSpace(primaryResourceId) && primaryAmount > 0)
        {
            Resources[primaryResourceId] = GetResource(primaryResourceId) + primaryAmount;
        }
        if (!string.IsNullOrWhiteSpace(secondaryResourceId) && secondaryAmount > 0)
        {
            Resources[secondaryResourceId] = GetResource(secondaryResourceId) + secondaryAmount;
        }
        StateChanged?.Invoke();
    }

    public int GetBossDefeatCount(string bossId)
    {
        return !string.IsNullOrWhiteSpace(bossId) && BossDefeatCounts.TryGetValue(bossId, out int c) ? c : 0;
    }

    public void RecordBossDefeat(
        string bossId,
        string rareMaterialId,
        string? bonusMaterialId,
        int bonusMaterialAmount,
        out bool isFirstClear)
    {
        isFirstClear = false;
        if (string.IsNullOrWhiteSpace(bossId)) return;
        int prev = GetBossDefeatCount(bossId);
        isFirstClear = prev == 0;
        BossDefeatCounts[bossId] = prev + 1;

        // Strictly 0G & 0 direct Contribution — only rare & bonus boss byproducts drop!
        if (!string.IsNullOrWhiteSpace(rareMaterialId))
        {
            Resources[rareMaterialId] = GetResource(rareMaterialId) + 1;
        }
        if (!string.IsNullOrWhiteSpace(bonusMaterialId) && bonusMaterialAmount > 0)
        {
            Resources[bonusMaterialId] = GetResource(bonusMaterialId) + bonusMaterialAmount;
        }

        StateChanged?.Invoke();
    }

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
    // RANK-DISCOUNTED MERCHANT SHOP & RANK-GATED BLACKSMITH FORGE
    // =========================================================================
    public void AddGold(int amount)
    {
        if (amount <= 0) return;
        Gold += amount;
        StateChanged?.Invoke();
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

        int effectiveCost = GetDiscountedShopPrice(item);
        if (Gold < effectiveCost) { message = $"골드 부족 ({effectiveCost} G 필요)"; return false; }

        Gold -= effectiveCost;
        string discTag = ShopDiscountPercent > 0 ? $" (등급 할인 -{ShopDiscountPercent}%)" : "";
        if (item.IsConsumable)
        {
            Potions++;
            message = $"{item.DisplayName} {effectiveCost}G 구매 완료{discTag} (보유 {Potions}개)";
        }
        else
        {
            OwnedEquipmentIds.Add(item.Id);
            ApplyEquipmentBonuses(item.DisplayName, item.AttackBonus, item.DefenseBonus, item.IsWeapon);
            message = $"{item.DisplayName} {effectiveCost}G 구매 및 장착 완료{discTag}!";
        }
        StateChanged?.Invoke();
        return true;
    }

    public bool CanCraftRecipe(CraftRecipeDef r)
    {
        if (!IsRecipeUnlockedByRank(r)) return false;
        bool specialOk = string.IsNullOrEmpty(r.SpecialResourceId)
            || GetResource(r.SpecialResourceId) >= r.SpecialResourceCost;
        return !OwnedEquipmentIds.Contains(r.Id)
            && Wood >= r.WoodCost
            && Stone >= r.StoneCost
            && SlimeGel >= r.SlimeGelCost
            && Hide >= r.HideCost
            && specialOk;
    }

    public bool TryCraftRecipe(string recipeId, out string message)
    {
        CraftRecipeDef? r = null;
        foreach (CraftRecipeDef c in BlacksmithRecipes)
        {
            if (string.Equals(c.Id, recipeId, StringComparison.OrdinalIgnoreCase)) { r = c; break; }
        }
        if (r == null) { message = "알 수 없는 제작법입니다."; return false; }
        if (!IsRecipeUnlockedByRank(r))
        {
            int reqIdx = AdventurerRankCatalog.GetRequiredRankIndexForUnlock(r.RequiredRankUnlock);
            string reqCode = AdventurerRankCatalog.GetByIndex(reqIdx).Code;
            message = $"모험가 등급 [{reqCode}] 이상에서 해금되는 단조 레시피입니다.";
            return false;
        }
        if (OwnedEquipmentIds.Contains(r.Id)) { message = "이미 제작 완료한 장비입니다."; return false; }
        if (!CanCraftRecipe(r)) { message = "제작 재료가 부족합니다."; return false; }

        if (r.WoodCost > 0) Resources[ResourceWood] = Wood - r.WoodCost;
        if (r.StoneCost > 0) Resources[ResourceStone] = Stone - r.StoneCost;
        if (r.SlimeGelCost > 0) Resources[ResourceSlimeGel] = SlimeGel - r.SlimeGelCost;
        if (r.HideCost > 0) Resources[ResourceHide] = Hide - r.HideCost;
        if (!string.IsNullOrEmpty(r.SpecialResourceId) && r.SpecialResourceCost > 0)
        {
            Resources[r.SpecialResourceId] = GetResource(r.SpecialResourceId) - r.SpecialResourceCost;
        }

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
    // SNAPSHOT / RESTORE FOR ATOMIC HOST WORLD JSON SAVE v2 (WITH SAFE v1 MIGRATION!)
    // =========================================================================
    public HostWorldSaveData CreateSnapshot()
    {
        var dto = new HostWorldSaveData
        {
            SchemaVersion = HostWorldSaveData.CurrentSchemaVersion,
            WorldName = WorldName,
            HostPlayerName = HostPlayerName,
            InviteCode = HostInviteCode,
            DefaultWaystoneScope = SessionDefaultWaystoneScope,
            MaxPartySize = MaxPartySize,
            SavedAtUtc = DateTimeOffset.UtcNow,
            CurrentRegionId = CurrentRegionId,
            Gold = Gold,
            Potions = Potions,
            AdventurerRankIndex = CurrentRankIndex,
            Contribution = Contribution,
            BonusSkillPoints = BonusSkillPoints,
            EquippedAttackBonus = EquippedAttackBonus,
            EquippedDefenseBonus = EquippedDefenseBonus,
            EquippedWeaponName = EquippedWeaponName,
            EquippedArmorName = EquippedArmorName,
            BookmarkedRegionId = BookmarkedRegionId,
            Resources = new Dictionary<string, int>(Resources, StringComparer.OrdinalIgnoreCase),
            OwnedEquipmentIds = new List<string>(OwnedEquipmentIds),
            VisitedRegions = new List<string>(VisitedRegions),
            DiscoveredLandmarks = new List<string>(DiscoveredLandmarks),
            ObtainedRelics = new List<string>(ObtainedRelics),
            HarvestedNodeIds = new List<string>(HarvestedNodeIds),
            LitCampfires = new List<string>(LitCampfires),
            BuiltStructures = new List<string>(BuiltStructures),
            UnlockedRoutes = new List<string>(UnlockedRoutes),
            RepeatableDeliveryCounts = new Dictionary<string, int>(RepeatableDeliveryCounts, StringComparer.OrdinalIgnoreCase),
            BossDefeatCounts = new Dictionary<string, int>(BossDefeatCounts, StringComparer.OrdinalIgnoreCase),
        };

        foreach (WaystoneRecord w in Waystones.Values)
        {
            dto.Waystones.Add(new SavedWaystoneDto
            {
                WaystoneId = w.WaystoneId,
                RegionId = w.RegionId,
                DisplayName = w.DisplayName,
                Scope = w.Scope,
                PioneerName = w.PioneerName,
                IsUnlocked = w.IsUnlocked,
                UnlockedAtUtc = w.UnlockedAt,
            });
        }

        foreach (QuestProgressEntry q in Quests.Values)
        {
            dto.Quests.Add(new SavedQuestDto
            {
                QuestId = q.QuestId,
                Status = GetQuestStatus(q.QuestId),
                AcceptedAtUtc = q.AcceptedAtUtc,
                CompletedAtUtc = q.CompletedAtUtc,
            });
        }

        return dto;
    }

    public void RestoreFromSnapshot(HostWorldSaveData dto)
    {
        WorldName = string.IsNullOrWhiteSpace(dto.WorldName) ? "프론테리스 자유 개척 월드" : dto.WorldName;
        HostPlayerName = string.IsNullOrWhiteSpace(dto.HostPlayerName) ? "호스트 개척자" : dto.HostPlayerName;
        HostInviteCode = string.IsNullOrWhiteSpace(dto.InviteCode) ? "FRN742" : dto.InviteCode;
        SessionDefaultWaystoneScope = dto.DefaultWaystoneScope;
        MaxPartySize = Math.Clamp(dto.MaxPartySize <= 0 ? 4 : dto.MaxPartySize, 1, 4);
        LastSavedAtUtc = dto.SavedAtUtc;

        CurrentRegionId = string.IsNullOrWhiteSpace(dto.CurrentRegionId) ? WorldGraphData.RegionCapital : dto.CurrentRegionId;
        Gold = Math.Max(0, dto.Gold);
        Potions = Math.Max(0, dto.Potions);

        // Safe backward migration from legacy SchemaVersion 1 (PlayerLevel / PlayerExp -> AdventurerRank v2)
        if (dto.SchemaVersion < 2 && dto.Contribution == 0 && dto.AdventurerRankIndex == 0
            && (dto.LegacyPlayerLevel.HasValue || dto.LegacyPlayerExp.HasValue))
        {
            int oldLvl = Math.Max(1, dto.LegacyPlayerLevel ?? 1);
            int oldExp = Math.Max(0, dto.LegacyPlayerExp ?? 0);
            Contribution = Math.Max(0, (oldLvl - 1) * 110 + oldExp);
            CurrentRankIndex = AdventurerRankCatalog.ResolveRankIndexForContribution(Contribution);
        }
        else
        {
            Contribution = Math.Max(0, dto.Contribution);
            int resolved = AdventurerRankCatalog.ResolveRankIndexForContribution(Contribution);
            CurrentRankIndex = Math.Clamp(Math.Max(dto.AdventurerRankIndex, resolved), 0, AdventurerRankCatalog.RankIndexSPlus);
        }

        BonusSkillPoints = Math.Max(0, dto.BonusSkillPoints);
        EquippedAttackBonus = Math.Max(0, dto.EquippedAttackBonus);
        EquippedDefenseBonus = Math.Max(0, dto.EquippedDefenseBonus);
        EquippedWeaponName = string.IsNullOrWhiteSpace(dto.EquippedWeaponName) ? "기본 무장" : dto.EquippedWeaponName;
        EquippedArmorName = string.IsNullOrWhiteSpace(dto.EquippedArmorName) ? "여행자 복장" : dto.EquippedArmorName;
        BookmarkedRegionId = dto.BookmarkedRegionId;

        Resources.Clear();
        Resources[ResourceWood] = 0;
        Resources[ResourceStone] = 0;
        Resources[ResourceSlimeGel] = 0;
        Resources[ResourceHide] = 0;
        Resources[ResourceHornShard] = 0;
        Resources[ResourceBossGoldenTusk] = 0;
        Resources[ResourceBossRuneCore] = 0;
        if (dto.Resources != null)
        {
            foreach (KeyValuePair<string, int> kv in dto.Resources)
            {
                Resources[kv.Key] = Math.Max(0, kv.Value);
            }
        }

        ReplaceSet(OwnedEquipmentIds, dto.OwnedEquipmentIds);
        ReplaceSet(VisitedRegions, dto.VisitedRegions);
        ReplaceSet(DiscoveredLandmarks, dto.DiscoveredLandmarks);
        ReplaceSet(ObtainedRelics, dto.ObtainedRelics);
        ReplaceSet(HarvestedNodeIds, dto.HarvestedNodeIds);
        ReplaceSet(LitCampfires, dto.LitCampfires);
        ReplaceSet(BuiltStructures, dto.BuiltStructures);
        ReplaceSet(UnlockedRoutes, dto.UnlockedRoutes);

        InitDefaultWaystones();
        if (dto.Waystones != null)
        {
            foreach (SavedWaystoneDto w in dto.Waystones)
            {
                if (string.IsNullOrWhiteSpace(w.WaystoneId)) continue;
                Waystones[w.WaystoneId] = new WaystoneRecord
                {
                    WaystoneId = w.WaystoneId,
                    RegionId = w.RegionId,
                    DisplayName = w.DisplayName,
                    Scope = w.Scope,
                    PioneerName = w.PioneerName,
                    IsUnlocked = w.IsUnlocked,
                    UnlockedAt = w.UnlockedAtUtc,
                };
            }
        }

        Quests.Clear();
        if (dto.Quests != null)
        {
            foreach (SavedQuestDto q in dto.Quests)
            {
                if (string.IsNullOrWhiteSpace(q.QuestId)) continue;
                Quests[q.QuestId] = new QuestProgressEntry
                {
                    QuestId = q.QuestId,
                    Status = q.Status,
                    AcceptedAtUtc = q.AcceptedAtUtc,
                    CompletedAtUtc = q.CompletedAtUtc,
                };
            }
        }

        RepeatableDeliveryCounts.Clear();
        if (dto.RepeatableDeliveryCounts != null)
        {
            foreach (KeyValuePair<string, int> kv in dto.RepeatableDeliveryCounts)
            {
                RepeatableDeliveryCounts[kv.Key] = Math.Max(0, kv.Value);
            }
        }

        BossDefeatCounts.Clear();
        if (dto.BossDefeatCounts != null)
        {
            foreach (KeyValuePair<string, int> kv in dto.BossDefeatCounts)
            {
                BossDefeatCounts[kv.Key] = Math.Max(0, kv.Value);
            }
        }

        StateChanged?.Invoke();
    }

    private static void ReplaceSet(HashSet<string> target, List<string>? source)
    {
        target.Clear();
        if (source == null) return;
        foreach (string s in source)
        {
            if (!string.IsNullOrWhiteSpace(s)) target.Add(s);
        }
    }

    // =========================================================================
    // EXISTING PERSISTENT WORLD METHODS (100% W_T1..W_T7 COMPATIBLE!)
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
