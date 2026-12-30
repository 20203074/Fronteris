#nullable enable
using System;
using System.Collections.Generic;

namespace Fronteris.World;

public enum QuestSourceKind
{
    GuildBoard = 0,
    NpcDirect = 1,
}

public enum QuestStatus
{
    Available = 0,
    Active = 1,
    ReadyToTurnIn = 2,
    Completed = 3,
}

public enum QuestObjectiveKind
{
    CollectResources = 0,
    DefeatBoss = 1,
    InstallWaystoneOrDefeatBoss = 2,
    DiscoverLandmarkOrRegion = 3,
}

public sealed class QuestDef
{
    public string Id { get; init; } = string.Empty;
    public string TagLabel { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public QuestSourceKind SourceKind { get; init; }
    public int RequiredRankIndex { get; init; }
    public bool IsRepeatable { get; init; }
    public string GiverNpcId { get; init; } = string.Empty;
    public string GiverDisplayName { get; init; } = "모험가 길드 게시판";
    public string RegionId { get; init; } = WorldGraphData.RegionCapital;
    public string StoryPitch { get; init; } = string.Empty;
    public string CompletionDialogue { get; init; } = string.Empty;
    public string ObjectiveSummary { get; init; } = string.Empty;
    public QuestObjectiveKind ObjectiveKind { get; init; }

    public string RequiredResourceA { get; init; } = string.Empty;
    public int RequiredAmountA { get; init; }
    public string RequiredResourceB { get; init; } = string.Empty;
    public int RequiredAmountB { get; init; }
    public bool ConsumeResourcesOnTurnIn { get; init; }

    public string TargetBossId { get; init; } = string.Empty;
    public string TargetWaystoneId { get; init; } = string.Empty;
    public string TargetLandmarkId { get; init; } = string.Empty;
    public string TargetRegionVisitId { get; init; } = string.Empty;

    public int RewardGold { get; init; }
    public int RewardContribution { get; init; }
    public int RewardPotions { get; init; }
    public string RewardResourceId { get; init; } = string.Empty;
    public int RewardResourceAmount { get; init; }
}

public sealed class QuestProgressEntry
{
    public string QuestId { get; init; } = string.Empty;
    public QuestStatus Status { get; set; } = QuestStatus.Available;
    public DateTimeOffset? AcceptedAtUtc { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
}

/// <summary>
/// Free-choice Guild Byproduct Deliveries, Guild Board Contracts & Direct NPC Short Story Quests (8 entries).
/// Monsters drop ZERO gold directly; players convert hunted byproducts at the Adventurer's Guild
/// for Gold (boosted by Adventurer Rank) + Guild Contribution to climb the 18-tier rank ladder (E- ~ S+).
/// </summary>
public static class QuestCatalog
{
    public const string DeliverSlimeGelId = "q_deliver_slime_gel";
    public const string DeliverBeastPartsId = "q_deliver_beast_parts";
    public const string BoardEastRoadId = "q_board_east_road";
    public const string BoardEastBossId = "q_board_east_boss";
    public const string BoardNorthCanyonId = "q_board_north_canyon";
    public const string NpcRinaFirstStepId = "q_npc_rina_first_step";
    public const string NpcBramGelBladeId = "q_npc_bram_gel_blade";
    public const string NpcKaelCompassId = "q_npc_kael_compass";

    public const string BossEastTuskSovereignId = "east_tusk_sovereign";
    public const string BossNorthMossWardenId = "north_moss_warden";

    public const string NpcGuildRinaId = "guild_rina";
    public const string NpcBlacksmithBramId = "blacksmith_bram";
    public const string NpcScoutKaelId = "scout_kael";

    public static readonly IReadOnlyList<QuestDef> All = new[]
    {
        // --- 2 Repeatable Guild Byproduct Deliveries ([E-] open from the very start!) ---
        new QuestDef
        {
            Id = DeliverSlimeGelId,
            TagLabel = "[반복 납품]",
            Title = "슬라임 젤 길드 납품",
            SourceKind = QuestSourceKind.GuildBoard,
            RequiredRankIndex = AdventurerRankCatalog.RankIndexEMinus,
            IsRepeatable = true,
            GiverDisplayName = "모험가 길드 의뢰 게시판",
            RegionId = WorldGraphData.RegionEastFrontier,
            StoryPitch = "동부 개척지 들판 슬라임의 정제 젤은 연금·방수 도료로 언제나 수요가 높다. 모아 온 만큼 매입하지.",
            CompletionDialogue = "깔끔한 슬라임 젤이군! 길드 보수금과 기여도를 지급했네.",
            ObjectiveSummary = "슬라임 젤 2개 납품",
            ObjectiveKind = QuestObjectiveKind.CollectResources,
            RequiredResourceA = WorldProgressState.ResourceSlimeGel,
            RequiredAmountA = 2,
            ConsumeResourcesOnTurnIn = true,
            RewardGold = 90,
            RewardContribution = 60,
        },
        new QuestDef
        {
            Id = DeliverBeastPartsId,
            TagLabel = "[반복 납품]",
            Title = "야수 부산물 길드 납품",
            SourceKind = QuestSourceKind.GuildBoard,
            RequiredRankIndex = AdventurerRankCatalog.RankIndexEMinus,
            IsRepeatable = true,
            GiverDisplayName = "모험가 길드 의뢰 게시판",
            RegionId = WorldGraphData.RegionEastFrontier,
            StoryPitch = "숲 멧돼지에게서 얻은 야수 가죽과 거친 뿔 조각은 마차 수리와 장구 제작에 꼭 필요하네.",
            CompletionDialogue = "질 좋은 야수 부산물이야! 개척단 보급에 큰 보탬이 되었네.",
            ObjectiveSummary = "야수 가죽 1 · 거친 뿔 조각 1 납품",
            ObjectiveKind = QuestObjectiveKind.CollectResources,
            RequiredResourceA = WorldProgressState.ResourceHide,
            RequiredAmountA = 1,
            RequiredResourceB = WorldProgressState.ResourceHornShard,
            RequiredAmountB = 1,
            ConsumeResourcesOnTurnIn = true,
            RewardGold = 130,
            RewardContribution = 80,
        },

        // --- 3 Guild Board Frontier / Boss Bounties (Rank-Gated E- / E+ / D-) ---
        new QuestDef
        {
            Id = BoardEastRoadId,
            TagLabel = "[채집/개척]",
            Title = "동부 가도 보수 자재",
            SourceKind = QuestSourceKind.GuildBoard,
            RequiredRankIndex = AdventurerRankCatalog.RankIndexEMinus,
            GiverDisplayName = "모험가 길드 의뢰 게시판",
            RegionId = WorldGraphData.RegionCapital,
            StoryPitch = "역마차 바퀴가 부서질 지경이네. 동부 가도 보수를 도와줄 여행자를 찾는다.",
            CompletionDialogue = "훌륭한 자재군! 덕분에 동문 밖 가로등 가도가 한결 탄탄해지겠어.",
            ObjectiveSummary = "목재 2 · 석재 2 조달",
            ObjectiveKind = QuestObjectiveKind.CollectResources,
            RequiredResourceA = WorldProgressState.ResourceWood,
            RequiredAmountA = 2,
            RequiredResourceB = WorldProgressState.ResourceStone,
            RequiredAmountB = 2,
            ConsumeResourcesOnTurnIn = true,
            RewardGold = 110,
            RewardContribution = 70,
            RewardPotions = 1,
        },
        new QuestDef
        {
            Id = BoardEastBossId,
            TagLabel = "[토벌]",
            Title = "동부 개척지의 지배자",
            SourceKind = QuestSourceKind.GuildBoard,
            RequiredRankIndex = AdventurerRankCatalog.RankIndexEPlus,
            GiverDisplayName = "모험가 길드 의뢰 게시판",
            RegionId = WorldGraphData.RegionEastFrontier,
            StoryPitch = "최근 동부 풍차 너머 구릉을 뒤흔드는 거대한 뿔멧돼지가 나타났다. 파티와 함께라도 좋으니 처치해 주게.",
            CompletionDialogue = "대지 뿔멧돼지 군주를 쓰러뜨리다니! 동부 개척단 모두가 크게 안도할 걸세.",
            ObjectiveSummary = "동부 월드 보스 '대지 뿔멧돼지 군주' 토벌",
            ObjectiveKind = QuestObjectiveKind.DefeatBoss,
            TargetBossId = BossEastTuskSovereignId,
            RewardGold = 320,
            RewardContribution = 180,
            RewardPotions = 2,
        },
        new QuestDef
        {
            Id = BoardNorthCanyonId,
            TagLabel = "[개척/토벌]",
            Title = "북부 안개 협곡의 침묵",
            SourceKind = QuestSourceKind.GuildBoard,
            RequiredRankIndex = AdventurerRankCatalog.RankIndexDMinus,
            GiverDisplayName = "모험가 길드 의뢰 게시판",
            RegionId = WorldGraphData.RegionNorthUncharted,
            StoryPitch = "협곡 깊은 곳의 안개가 걷히지 않는 이유를 밝혀 달라.",
            CompletionDialogue = "북부 협곡의 침묵이 깨졌군. 이제 더 많은 모험가들이 그 너머로 발을 디딜 수 있겠어.",
            ObjectiveSummary = "북부 협곡 전이석 설치 또는 '고대 이끼 룬 수호자' 토벌",
            ObjectiveKind = QuestObjectiveKind.InstallWaystoneOrDefeatBoss,
            TargetWaystoneId = WorldGraphData.WaystoneNorthUncharted,
            TargetBossId = BossNorthMossWardenId,
            RewardGold = 450,
            RewardContribution = 250,
            RewardPotions = 2,
        },

        // --- 3 Direct NPC Short Story Quests (E- / E) ---
        new QuestDef
        {
            Id = NpcRinaFirstStepId,
            TagLabel = "[단편]",
            Title = "세계수 아래 첫 발걸음",
            SourceKind = QuestSourceKind.NpcDirect,
            RequiredRankIndex = AdventurerRankCatalog.RankIndexEMinus,
            GiverNpcId = NpcGuildRinaId,
            GiverDisplayName = "길드 접수원 리나",
            RegionId = WorldGraphData.RegionCapital,
            StoryPitch = "선대 개척단이 처음 동부 개척지에 세운 파란 전이석이 아직도 빛나고 있대요. 직접 보고 와 주실래요?",
            CompletionDialogue = "그 푸른 빛은 중앙 대도시 세계수의 뿌리와 이어져 있어요. 부산물을 납품해 모험가 등급을 올려 보세요!",
            ObjectiveSummary = "동부 개척지 기존 파란 전이석 확인",
            ObjectiveKind = QuestObjectiveKind.DiscoverLandmarkOrRegion,
            TargetLandmarkId = "east_frontier_waystone",
            TargetRegionVisitId = WorldGraphData.RegionEastFrontier,
            RewardGold = 95,
            RewardContribution = 65,
            RewardPotions = 1,
        },
        new QuestDef
        {
            Id = NpcBramGelBladeId,
            TagLabel = "[단편]",
            Title = "젤로 담금질한 칼날",
            SourceKind = QuestSourceKind.NpcDirect,
            RequiredRankIndex = AdventurerRankCatalog.RankIndexE,
            GiverNpcId = NpcBlacksmithBramId,
            GiverDisplayName = "대장장이 브람",
            RegionId = WorldGraphData.RegionCapital,
            StoryPitch = "정식 [E] 등급 모험가가 되었군! 들판 슬라임 젤 2개만 가져오면 옛 담금질 솜씨를 보여 주마.",
            CompletionDialogue = "크하하, 바로 이 광택이야! [D-] 등급에 오르면 월드 보스 소재로 최고급 무기도 벼려 주마.",
            ObjectiveSummary = "슬라임 젤 2개 전달",
            ObjectiveKind = QuestObjectiveKind.CollectResources,
            RequiredResourceA = WorldProgressState.ResourceSlimeGel,
            RequiredAmountA = 2,
            ConsumeResourcesOnTurnIn = true,
            RewardGold = 140,
            RewardContribution = 90,
            RewardResourceId = WorldProgressState.ResourceStone,
            RewardResourceAmount = 2,
        },
        new QuestDef
        {
            Id = NpcKaelCompassId,
            TagLabel = "[단편]",
            Title = "경계 너머의 잃어버린 나침반",
            SourceKind = QuestSourceKind.NpcDirect,
            RequiredRankIndex = AdventurerRankCatalog.RankIndexE,
            GiverNpcId = NpcScoutKaelId,
            GiverDisplayName = "노련한 척후병 카엘",
            RegionId = WorldGraphData.RegionEastFrontier,
            StoryPitch = "몇 해 전 동쪽 '세계의 경계' 석비 너머로 떠났던 선배가 있었네. 석비의 흔적을 살펴봐 줄 수 있나?",
            CompletionDialogue = "'전이석이 있어야 돌아올 수 있다'라… 북부 절벽 케이블카로 미개척 협곡에 간다면 꼭 전이석을 챙기게.",
            ObjectiveSummary = "동부 '세계의 경계' 석비 조사",
            ObjectiveKind = QuestObjectiveKind.DiscoverLandmarkOrRegion,
            TargetLandmarkId = "east_world_boundary_stele",
            RewardGold = 150,
            RewardContribution = 95,
            RewardPotions = 1,
        },
    };

    private static readonly Dictionary<string, QuestDef> ById = BuildIndex();

    private static Dictionary<string, QuestDef> BuildIndex()
    {
        var map = new Dictionary<string, QuestDef>(StringComparer.OrdinalIgnoreCase);
        foreach (QuestDef q in All) map[q.Id] = q;
        return map;
    }

    public static bool TryGet(string questId, out QuestDef? def) => ById.TryGetValue(questId, out def);

    public static List<QuestDef> GetBoardQuests()
    {
        var list = new List<QuestDef>();
        foreach (QuestDef q in All) if (q.SourceKind == QuestSourceKind.GuildBoard) list.Add(q);
        return list;
    }

    public static List<QuestDef> GetNpcQuests(string giverNpcId)
    {
        var list = new List<QuestDef>();
        foreach (QuestDef q in All)
        {
            if (q.SourceKind == QuestSourceKind.NpcDirect
                && string.Equals(q.GiverNpcId, giverNpcId, StringComparison.OrdinalIgnoreCase))
            {
                list.Add(q);
            }
        }
        return list;
    }
}
