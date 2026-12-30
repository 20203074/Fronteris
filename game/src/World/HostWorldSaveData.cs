#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Fronteris.World;

public sealed class SavedWaystoneDto
{
    [JsonPropertyName("waystoneId")] public string WaystoneId { get; set; } = string.Empty;
    [JsonPropertyName("regionId")] public string RegionId { get; set; } = string.Empty;
    [JsonPropertyName("displayName")] public string DisplayName { get; set; } = string.Empty;
    [JsonPropertyName("scope")] public WaystoneUnlockScope Scope { get; set; } = WaystoneUnlockScope.Personal;
    [JsonPropertyName("pioneerName")] public string PioneerName { get; set; } = string.Empty;
    [JsonPropertyName("isUnlocked")] public bool IsUnlocked { get; set; }
    [JsonPropertyName("unlockedAtUtc")] public DateTimeOffset? UnlockedAtUtc { get; set; }
}

public sealed class SavedQuestDto
{
    [JsonPropertyName("questId")] public string QuestId { get; set; } = string.Empty;
    [JsonPropertyName("status")] public QuestStatus Status { get; set; }
    [JsonPropertyName("acceptedAtUtc")] public DateTimeOffset? AcceptedAtUtc { get; set; }
    [JsonPropertyName("completedAtUtc")] public DateTimeOffset? CompletedAtUtc { get; set; }
}

/// <summary>
/// Full serializable snapshot of a Personal/Party Host World save slot (SchemaVersion = 2: 18-Tier Adventurer Rank).
/// Gracefully migrates legacy SchemaVersion 1 saves (playerLevel/playerExp) to AdventurerRankIndex/Contribution.
/// Stored atomically (.tmp -> validate -> replace) at user://saves/host_world_&lt;slot&gt;.json.
/// </summary>
public sealed class HostWorldSaveData
{
    public const int CurrentSchemaVersion = 2;

    [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    // Host & Party Session Metadata (ready for ENet / Steam Relay transport hookup)
    [JsonPropertyName("worldName")] public string WorldName { get; set; } = "프론테리스 자유 개척 월드";
    [JsonPropertyName("hostPlayerName")] public string HostPlayerName { get; set; } = "호스트 개척자";
    [JsonPropertyName("inviteCode")] public string InviteCode { get; set; } = "FRN742";
    [JsonPropertyName("defaultWaystoneScope")] public WaystoneUnlockScope DefaultWaystoneScope { get; set; } = WaystoneUnlockScope.Personal;
    [JsonPropertyName("maxPartySize")] public int MaxPartySize { get; set; } = 4;
    [JsonPropertyName("savedAtUtc")] public DateTimeOffset SavedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    // Adventurer Rank & Guild Economy (Schema v2)
    [JsonPropertyName("currentRegionId")] public string CurrentRegionId { get; set; } = WorldGraphData.RegionCapital;
    [JsonPropertyName("gold")] public int Gold { get; set; }
    [JsonPropertyName("potions")] public int Potions { get; set; }
    [JsonPropertyName("adventurerRankIndex")] public int AdventurerRankIndex { get; set; }
    [JsonPropertyName("contribution")] public int Contribution { get; set; }
    [JsonPropertyName("bonusSkillPoints")] public int BonusSkillPoints { get; set; }
    [JsonPropertyName("equippedAttackBonus")] public int EquippedAttackBonus { get; set; }
    [JsonPropertyName("equippedDefenseBonus")] public int EquippedDefenseBonus { get; set; }
    [JsonPropertyName("equippedWeaponName")] public string EquippedWeaponName { get; set; } = "기본 무장";
    [JsonPropertyName("equippedArmorName")] public string EquippedArmorName { get; set; } = "여행자 복장";
    [JsonPropertyName("bookmarkedRegionId")] public string? BookmarkedRegionId { get; set; }

    // Legacy v1 read-only migration fields (ignored when writing v2 if null)
    [JsonPropertyName("playerLevel")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? LegacyPlayerLevel { get; set; }

    [JsonPropertyName("playerExp")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? LegacyPlayerExp { get; set; }

    [JsonPropertyName("resources")] public Dictionary<string, int> Resources { get; set; } = new();
    [JsonPropertyName("ownedEquipmentIds")] public List<string> OwnedEquipmentIds { get; set; } = new();
    [JsonPropertyName("visitedRegions")] public List<string> VisitedRegions { get; set; } = new();
    [JsonPropertyName("discoveredLandmarks")] public List<string> DiscoveredLandmarks { get; set; } = new();
    [JsonPropertyName("obtainedRelics")] public List<string> ObtainedRelics { get; set; } = new();
    [JsonPropertyName("harvestedNodeIds")] public List<string> HarvestedNodeIds { get; set; } = new();
    [JsonPropertyName("litCampfires")] public List<string> LitCampfires { get; set; } = new();
    [JsonPropertyName("builtStructures")] public List<string> BuiltStructures { get; set; } = new();
    [JsonPropertyName("unlockedRoutes")] public List<string> UnlockedRoutes { get; set; } = new();

    [JsonPropertyName("waystones")] public List<SavedWaystoneDto> Waystones { get; set; } = new();
    [JsonPropertyName("quests")] public List<SavedQuestDto> Quests { get; set; } = new();
    [JsonPropertyName("repeatableDeliveryCounts")] public Dictionary<string, int> RepeatableDeliveryCounts { get; set; } = new();
    [JsonPropertyName("bossDefeatCounts")] public Dictionary<string, int> BossDefeatCounts { get; set; } = new();
}
