#nullable enable
using System;
using System.Collections.Generic;

namespace Fronteris.World;

[Flags]
public enum RankUnlockFlags
{
    None = 0,
    UnlockBasicForge = 1 << 0,                  // [E]  대장간 기본 장비 단조 해금
    UnlockEastBossBounty = 1 << 1,              // [E+] 동부 월드 보스 공식 토벌 의뢰 해금
    UnlockNorthExpeditionAndBossForge = 1 << 2, // [D-] 북부 미개척 협곡 의뢰 & 보스 희귀 소재 단조 해금
    UnlockDeepFrontierPerks = 1 << 3,           // [C-] 심층 개척지 우대
    UnlockGoldenPioneerPerks = 1 << 4,          // [B-] 상급 개척단 우대
    UnlockMasterVanguardPerks = 1 << 5,         // [A-] 최상급 원정 우대
    UnlockLegendTitle = 1 << 6,                 // [S+] 전설의 개척자 칭호
}

public sealed class AdventurerRankDef
{
    public int RankIndex { get; init; }
    public string Code { get; init; } = "E-";
    public string MajorTier { get; init; } = "E";
    public string SubTier { get; init; } = "-";
    public string Title { get; init; } = "견습 여행자";
    public int RequiredContribution { get; init; }
    public int ShopDiscountPercent { get; init; }
    public int QuestGoldBonusPercent { get; init; }
    public RankUnlockFlags CumulativeUnlocks { get; init; }
    public string PromotionHeadline { get; init; } = string.Empty;
}

public sealed class RankPromotionResult
{
    public bool Promoted { get; init; }
    public int OldRankIndex { get; init; }
    public int NewRankIndex { get; init; }
    public string OldRankCode { get; init; } = "E-";
    public string NewRankCode { get; init; } = "E-";
    public string NewTitle { get; init; } = string.Empty;
    public int NewShopDiscountPercent { get; init; }
    public int NewQuestGoldBonusPercent { get; init; }
    public List<string> NewlyUnlockedSummaries { get; } = new();
}

/// <summary>
/// Pure C# 18-Tier Adventurer Rank Progression System (E- through S+):
///   6 Major Tiers (E, D, C, B, A, S) x 3 Sub-tiers (-, standard, +) = 18 ranks (RankIndex 0..17).
/// Completely replaces traditional player Lv/EXP with Guild Contribution, Rank Discounts,
/// Guild Quest Gold Bonuses, and progressive content unlocks (Forge, Boss Bounties, Boss Gear).
/// </summary>
public static class AdventurerRankCatalog
{
    public const int TotalRankCount = 18;
    public const int RankIndexEMinus = 0; // E-
    public const int RankIndexE = 1;      // E
    public const int RankIndexEPlus = 2;  // E+
    public const int RankIndexDMinus = 3; // D-
    public const int RankIndexSPlus = 17; // S+

    private const RankUnlockFlags FlagsE = RankUnlockFlags.UnlockBasicForge;
    private const RankUnlockFlags FlagsEPlus = FlagsE | RankUnlockFlags.UnlockEastBossBounty;
    private const RankUnlockFlags FlagsDMinus = FlagsEPlus | RankUnlockFlags.UnlockNorthExpeditionAndBossForge;
    private const RankUnlockFlags FlagsCMinus = FlagsDMinus | RankUnlockFlags.UnlockDeepFrontierPerks;
    private const RankUnlockFlags FlagsBMinus = FlagsCMinus | RankUnlockFlags.UnlockGoldenPioneerPerks;
    private const RankUnlockFlags FlagsAMinus = FlagsBMinus | RankUnlockFlags.UnlockMasterVanguardPerks;
    private const RankUnlockFlags FlagsSPlus = FlagsAMinus | RankUnlockFlags.UnlockLegendTitle;

    public static readonly IReadOnlyList<AdventurerRankDef> All = new[]
    {
        new AdventurerRankDef { RankIndex =  0, Code = "E-", MajorTier = "E", SubTier = "-",  Title = "견습 여행자",   RequiredContribution =     0, ShopDiscountPercent =  0, QuestGoldBonusPercent =  0, CumulativeUnlocks = RankUnlockFlags.None, PromotionHeadline = "길드 부산물 납품 · 채집 의뢰 시작" },
        new AdventurerRankDef { RankIndex =  1, Code = "E",  MajorTier = "E", SubTier = "",   Title = "길드 정식 모험가", RequiredContribution =   100, ShopDiscountPercent =  5, QuestGoldBonusPercent =  5, CumulativeUnlocks = FlagsE,      PromotionHeadline = "대장간 기본 단조 & NPC 의뢰 · 상점 5% 할인 해금" },
        new AdventurerRankDef { RankIndex =  2, Code = "E+", MajorTier = "E", SubTier = "+",  Title = "개척 선봉대",   RequiredContribution =   240, ShopDiscountPercent =  8, QuestGoldBonusPercent = 10, CumulativeUnlocks = FlagsEPlus,  PromotionHeadline = "동부 월드 보스 토벌 의뢰 · 의뢰 골드 +10% 해금" },
        new AdventurerRankDef { RankIndex =  3, Code = "D-", MajorTier = "D", SubTier = "-",  Title = "협곡 탐사가",   RequiredContribution =   420, ShopDiscountPercent = 12, QuestGoldBonusPercent = 15, CumulativeUnlocks = FlagsDMinus, PromotionHeadline = "북부 협곡 의뢰 · 보스 소재 단조 · 상점 12% 할인 해금" },
        new AdventurerRankDef { RankIndex =  4, Code = "D",  MajorTier = "D", SubTier = "",   Title = "청동 개척자",   RequiredContribution =   650, ShopDiscountPercent = 14, QuestGoldBonusPercent = 18, CumulativeUnlocks = FlagsDMinus, PromotionHeadline = "상점 14% 할인 · 의뢰 골드 +18%" },
        new AdventurerRankDef { RankIndex =  5, Code = "D+", MajorTier = "D", SubTier = "+",  Title = "숙련 개척자",   RequiredContribution =   920, ShopDiscountPercent = 16, QuestGoldBonusPercent = 20, CumulativeUnlocks = FlagsDMinus, PromotionHeadline = "상점 16% 할인 · 의뢰 골드 +20%" },
        new AdventurerRankDef { RankIndex =  6, Code = "C-", MajorTier = "C", SubTier = "-",  Title = "백은 탐험가",   RequiredContribution =  1250, ShopDiscountPercent = 18, QuestGoldBonusPercent = 22, CumulativeUnlocks = FlagsCMinus, PromotionHeadline = "심층 개척지 우대 · 상점 18% 할인" },
        new AdventurerRankDef { RankIndex =  7, Code = "C",  MajorTier = "C", SubTier = "",   Title = "백은 선봉장",   RequiredContribution =  1650, ShopDiscountPercent = 20, QuestGoldBonusPercent = 25, CumulativeUnlocks = FlagsCMinus, PromotionHeadline = "상점 20% 할인 · 의뢰 골드 +25%" },
        new AdventurerRankDef { RankIndex =  8, Code = "C+", MajorTier = "C", SubTier = "+",  Title = "변경의 수호자", RequiredContribution =  2100, ShopDiscountPercent = 21, QuestGoldBonusPercent = 28, CumulativeUnlocks = FlagsCMinus, PromotionHeadline = "상점 21% 할인 · 의뢰 골드 +28%" },
        new AdventurerRankDef { RankIndex =  9, Code = "B-", MajorTier = "B", SubTier = "-",  Title = "황금 개척가",   RequiredContribution =  2650, ShopDiscountPercent = 22, QuestGoldBonusPercent = 30, CumulativeUnlocks = FlagsBMinus, PromotionHeadline = "상급 개척단 우대 · 의뢰 골드 +30%" },
        new AdventurerRankDef { RankIndex = 10, Code = "B",  MajorTier = "B", SubTier = "",   Title = "황금 선봉장",   RequiredContribution =  3300, ShopDiscountPercent = 24, QuestGoldBonusPercent = 33, CumulativeUnlocks = FlagsBMinus, PromotionHeadline = "상점 24% 할인 · 의뢰 골드 +33%" },
        new AdventurerRankDef { RankIndex = 11, Code = "B+", MajorTier = "B", SubTier = "+",  Title = "심연의 개척자", RequiredContribution =  4050, ShopDiscountPercent = 25, QuestGoldBonusPercent = 36, CumulativeUnlocks = FlagsBMinus, PromotionHeadline = "상점 25% 할인 · 의뢰 골드 +36%" },
        new AdventurerRankDef { RankIndex = 12, Code = "A-", MajorTier = "A", SubTier = "-",  Title = "백금 탐사가",   RequiredContribution =  4900, ShopDiscountPercent = 26, QuestGoldBonusPercent = 39, CumulativeUnlocks = FlagsAMinus, PromotionHeadline = "최상급 원정 우대 · 의뢰 골드 +39%" },
        new AdventurerRankDef { RankIndex = 13, Code = "A",  MajorTier = "A", SubTier = "",   Title = "백금 지휘관",   RequiredContribution =  5900, ShopDiscountPercent = 27, QuestGoldBonusPercent = 42, CumulativeUnlocks = FlagsAMinus, PromotionHeadline = "상점 27% 할인 · 의뢰 골드 +42%" },
        new AdventurerRankDef { RankIndex = 14, Code = "A+", MajorTier = "A", SubTier = "+",  Title = "세계수의 검",   RequiredContribution =  7000, ShopDiscountPercent = 28, QuestGoldBonusPercent = 45, CumulativeUnlocks = FlagsAMinus, PromotionHeadline = "상점 28% 할인 · 의뢰 골드 +45%" },
        new AdventurerRankDef { RankIndex = 15, Code = "S-", MajorTier = "S", SubTier = "-",  Title = "신화의 여행자", RequiredContribution =  8300, ShopDiscountPercent = 29, QuestGoldBonusPercent = 47, CumulativeUnlocks = FlagsAMinus, PromotionHeadline = "상점 29% 할인 · 의뢰 골드 +47%" },
        new AdventurerRankDef { RankIndex = 16, Code = "S",  MajorTier = "S", SubTier = "",   Title = "신화의 개척자", RequiredContribution =  9800, ShopDiscountPercent = 30, QuestGoldBonusPercent = 49, CumulativeUnlocks = FlagsAMinus, PromotionHeadline = "상점 30% 최대 할인 · 의뢰 골드 +49%" },
        new AdventurerRankDef { RankIndex = 17, Code = "S+", MajorTier = "S", SubTier = "+",  Title = "전설의 개척자", RequiredContribution = 11500, ShopDiscountPercent = 30, QuestGoldBonusPercent = 50, CumulativeUnlocks = FlagsSPlus,  PromotionHeadline = "최고 등급 [S+] 전설의 개척자 · 의뢰 골드 +50%" },
    };

    public static AdventurerRankDef GetByIndex(int rankIndex)
    {
        int clamped = Math.Clamp(rankIndex, 0, All.Count - 1);
        return All[clamped];
    }

    public static AdventurerRankDef? GetNextRank(int rankIndex)
    {
        int next = rankIndex + 1;
        return next >= 0 && next < All.Count ? All[next] : null;
    }

    public static int ResolveRankIndexForContribution(int contribution)
    {
        int c = Math.Max(0, contribution);
        int resolved = 0;
        for (int i = 0; i < All.Count; i++)
        {
            if (c >= All[i].RequiredContribution)
            {
                resolved = i;
            }
            else
            {
                break;
            }
        }
        return resolved;
    }

    public static bool HasUnlock(int rankIndex, RankUnlockFlags flag)
    {
        if (flag == RankUnlockFlags.None) return true;
        return (GetByIndex(rankIndex).CumulativeUnlocks & flag) == flag;
    }

    public static int GetRequiredRankIndexForUnlock(RankUnlockFlags flag)
    {
        if (flag == RankUnlockFlags.None) return 0;
        for (int i = 0; i < All.Count; i++)
        {
            if ((All[i].CumulativeUnlocks & flag) == flag) return i;
        }
        return All.Count - 1;
    }

    public static int ApplyShopDiscount(int baseGold, int rankIndex)
    {
        if (baseGold <= 0) return 0;
        int pct = GetByIndex(rankIndex).ShopDiscountPercent;
        int discounted = (int)Math.Round(baseGold * (100 - pct) / 100.0, MidpointRounding.AwayFromZero);
        return Math.Max(1, discounted);
    }

    public static int ApplyQuestGoldBonus(int baseGold, int rankIndex)
    {
        if (baseGold <= 0) return 0;
        int pct = GetByIndex(rankIndex).QuestGoldBonusPercent;
        return (int)Math.Round(baseGold * (100 + pct) / 100.0, MidpointRounding.AwayFromZero);
    }

    public static bool ValidateCatalogIntegrity(out string error)
    {
        if (All.Count != TotalRankCount)
        {
            error = $"Expected {TotalRankCount} ranks, found {All.Count}";
            return false;
        }

        string[] majors = { "E", "D", "C", "B", "A", "S" };
        string[] subs = { "-", "", "+" };
        for (int i = 0; i < TotalRankCount; i++)
        {
            AdventurerRankDef r = All[i];
            string expectedCode = majors[i / 3] + subs[i % 3];
            if (r.RankIndex != i || !string.Equals(r.Code, expectedCode, StringComparison.Ordinal))
            {
                error = $"Index {i} mismatch: expected {expectedCode}, got idx={r.RankIndex} code={r.Code}";
                return false;
            }
            if (i > 0)
            {
                AdventurerRankDef prev = All[i - 1];
                if (r.RequiredContribution <= prev.RequiredContribution)
                {
                    error = $"Contribution must strictly increase at {r.Code} ({r.RequiredContribution} <= {prev.RequiredContribution})";
                    return false;
                }
                if (r.ShopDiscountPercent < prev.ShopDiscountPercent || r.QuestGoldBonusPercent < prev.QuestGoldBonusPercent)
                {
                    error = $"Rank benefits regressed at {r.Code}";
                    return false;
                }
            }
        }

        error = string.Empty;
        return true;
    }
}
