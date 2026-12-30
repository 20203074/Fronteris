#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fronteris.World;

public enum PartySessionRole
{
    Offline = 0,
    Host = 1,
    Guest = 2,
}

public sealed class Vec3Dto
{
    [JsonPropertyName("x")] public float X { get; set; }
    [JsonPropertyName("y")] public float Y { get; set; }
    [JsonPropertyName("z")] public float Z { get; set; }

    public Vec3Dto() { }
    public Vec3Dto(float x, float y, float z) { X = x; Y = y; Z = z; }

    public float DistanceTo(Vec3Dto other)
    {
        float dx = X - other.X;
        float dy = Y - other.Y;
        float dz = Z - other.Z;
        return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    public float DistanceXZ(Vec3Dto other)
    {
        float dx = X - other.X;
        float dz = Z - other.Z;
        return MathF.Sqrt(dx * dx + dz * dz);
    }
}

public sealed class PartyMemberState
{
    [JsonPropertyName("peerId")] public int PeerId { get; set; }
    [JsonPropertyName("playerName")] public string PlayerName { get; set; } = string.Empty;
    [JsonPropertyName("classId")] public string ClassId { get; set; } = "paladin";
    [JsonPropertyName("regionId")] public string RegionId { get; set; } = WorldGraphData.RegionCapital;
    [JsonPropertyName("isHost")] public bool IsHost { get; set; }
    [JsonPropertyName("adventurerRankCode")] public string AdventurerRankCode { get; set; } = "E-";
    [JsonPropertyName("position")] public Vec3Dto Position { get; set; } = new();
    [JsonPropertyName("facingRight")] public bool FacingRight { get; set; } = true;
    [JsonPropertyName("animName")] public string AnimName { get; set; } = "idle";
    [JsonPropertyName("isReady")] public bool IsReady { get; set; }
}

public sealed class LanDiscoveryProbe
{
    public const string ProtocolTag = "FRONTERIS_PROBE_V1";

    [JsonPropertyName("protocol")] public string Protocol { get; set; } = ProtocolTag;
    [JsonPropertyName("inviteCode")] public string InviteCode { get; set; } = string.Empty;
}

public sealed class LanBeaconPacket
{
    public const string ProtocolTag = "FRONTERIS_LAN_V1";

    [JsonPropertyName("protocol")] public string Protocol { get; set; } = ProtocolTag;
    [JsonPropertyName("inviteCode")] public string InviteCode { get; set; } = string.Empty;
    [JsonPropertyName("worldName")] public string WorldName { get; set; } = string.Empty;
    [JsonPropertyName("hostName")] public string HostName { get; set; } = string.Empty;
    [JsonPropertyName("port")] public int Port { get; set; } = 24560;
    [JsonPropertyName("currentPlayers")] public int CurrentPlayers { get; set; } = 1;
    [JsonPropertyName("maxPlayers")] public int MaxPlayers { get; set; } = 4;
    [JsonPropertyName("waystoneScope")] public WaystoneUnlockScope WaystoneScope { get; set; } = WaystoneUnlockScope.Personal;

    [JsonIgnore] public string ResolvedHostIp { get; set; } = "127.0.0.1";

    public string ToJson() => PartyNetworkJson.Serialize(this);

    public static bool TryFromJson(string json, out LanBeaconPacket? packet)
    {
        if (PartyNetworkJson.TryDeserialize(json, out packet)
            && packet != null
            && string.Equals(packet.Protocol, ProtocolTag, StringComparison.Ordinal)
            && !string.IsNullOrWhiteSpace(packet.InviteCode)
            && packet.Port > 0)
        {
            return true;
        }
        packet = null;
        return false;
    }
}

public sealed class HandshakeRequestPacket
{
    [JsonPropertyName("inviteCode")] public string InviteCode { get; set; } = string.Empty;
    [JsonPropertyName("playerName")] public string PlayerName { get; set; } = "파티 여행자";
    [JsonPropertyName("classId")] public string ClassId { get; set; } = "archer";
    [JsonPropertyName("adventurerRankCode")] public string AdventurerRankCode { get; set; } = "E-";
    [JsonPropertyName("regionId")] public string RegionId { get; set; } = WorldGraphData.RegionCapital;
}

public sealed class JoinValidationResult
{
    public bool Accepted { get; init; }
    public string RejectReason { get; init; } = string.Empty;
    public int AssignedSlotIndex { get; init; }
}

public sealed class HostWorldSnapshot
{
    [JsonPropertyName("worldName")] public string WorldName { get; set; } = string.Empty;
    [JsonPropertyName("hostPlayerName")] public string HostPlayerName { get; set; } = string.Empty;
    [JsonPropertyName("inviteCode")] public string InviteCode { get; set; } = string.Empty;
    [JsonPropertyName("waystoneScope")] public WaystoneUnlockScope WaystoneScope { get; set; } = WaystoneUnlockScope.Personal;
    [JsonPropertyName("maxPartySize")] public int MaxPartySize { get; set; } = 4;
    [JsonPropertyName("waystones")] public List<SavedWaystoneDto> Waystones { get; set; } = new();
    [JsonPropertyName("members")] public List<PartyMemberState> Members { get; set; } = new();
    [JsonPropertyName("bossDefeatCounts")] public Dictionary<string, int> BossDefeatCounts { get; set; } = new();
}

public sealed class BossSyncSnapshot
{
    [JsonPropertyName("bossId")] public string BossId { get; set; } = string.Empty;
    [JsonPropertyName("regionId")] public string RegionId { get; set; } = string.Empty;
    [JsonPropertyName("position")] public Vec3Dto Position { get; set; } = new();
    [JsonPropertyName("facingRight")] public bool FacingRight { get; set; }
    [JsonPropertyName("hp")] public int Hp { get; set; }
    [JsonPropertyName("maxHp")] public int MaxHp { get; set; }
    [JsonPropertyName("breakGauge")] public float BreakGauge { get; set; }
    [JsonPropertyName("maxBreakGauge")] public float MaxBreakGauge { get; set; }
    [JsonPropertyName("isBroken")] public bool IsBroken { get; set; }
    [JsonPropertyName("breakRemaining")] public float BreakRemaining { get; set; }
    [JsonPropertyName("isEngaged")] public bool IsEngaged { get; set; }
    [JsonPropertyName("isDefeated")] public bool IsDefeated { get; set; }
    [JsonPropertyName("activeTelegraphType")] public int ActiveTelegraphType { get; set; } = -1;
    [JsonPropertyName("telegraphTargetPos")] public Vec3Dto TelegraphTargetPos { get; set; } = new();
    [JsonPropertyName("hitSeq")] public int HitSeq { get; set; }
    [JsonPropertyName("lastHitDamage")] public int LastHitDamage { get; set; }
    [JsonPropertyName("lastHitAccentHex")] public string LastHitAccentHex { get; set; } = "FFE066";
    [JsonPropertyName("lastHitFromPos")] public Vec3Dto LastHitFromPos { get; set; } = new();
    [JsonPropertyName("defeatSeq")] public int DefeatSeq { get; set; }
}

public sealed class MonsterSyncSnapshot
{
    [JsonPropertyName("monsterKey")] public string MonsterKey { get; set; } = string.Empty;
    [JsonPropertyName("monsterId")] public string MonsterId { get; set; } = string.Empty;
    [JsonPropertyName("regionId")] public string RegionId { get; set; } = string.Empty;
    [JsonPropertyName("position")] public Vec3Dto Position { get; set; } = new();
    [JsonPropertyName("facingRight")] public bool FacingRight { get; set; }
    [JsonPropertyName("hp")] public int Hp { get; set; }
    [JsonPropertyName("maxHp")] public int MaxHp { get; set; }
    [JsonPropertyName("isStaggered")] public bool IsStaggered { get; set; }
    [JsonPropertyName("staggerRemaining")] public float StaggerRemaining { get; set; }
    [JsonPropertyName("isDefeated")] public bool IsDefeated { get; set; }
    [JsonPropertyName("hitSeq")] public int HitSeq { get; set; }
    [JsonPropertyName("lastHitDamage")] public int LastHitDamage { get; set; }
    [JsonPropertyName("lastHitAccentHex")] public string LastHitAccentHex { get; set; } = "FFFFFF";
    [JsonPropertyName("lastHitFromPos")] public Vec3Dto LastHitFromPos { get; set; } = new();
    [JsonPropertyName("lastHitWasStagger")] public bool LastHitWasStagger { get; set; }
}

public sealed class WaystoneSyncEvent
{
    [JsonPropertyName("waystoneId")] public string WaystoneId { get; set; } = string.Empty;
    [JsonPropertyName("regionId")] public string RegionId { get; set; } = string.Empty;
    [JsonPropertyName("displayName")] public string DisplayName { get; set; } = string.Empty;
    [JsonPropertyName("scope")] public WaystoneUnlockScope Scope { get; set; } = WaystoneUnlockScope.Party;
    [JsonPropertyName("pioneerName")] public string PioneerName { get; set; } = string.Empty;
    [JsonPropertyName("requestedByPeerId")] public int RequestedByPeerId { get; set; }
    [JsonPropertyName("approved")] public bool Approved { get; set; }
    [JsonPropertyName("message")] public string Message { get; set; } = string.Empty;
}

public sealed class SkillCastSyncEvent
{
    [JsonPropertyName("casterPeerId")] public int CasterPeerId { get; set; }
    [JsonPropertyName("classId")] public string ClassId { get; set; } = "paladin";
    [JsonPropertyName("regionId")] public string RegionId { get; set; } = WorldGraphData.RegionCapital;
    [JsonPropertyName("castKind")] public string CastKind { get; set; } = "basic";
    [JsonPropertyName("origin")] public Vec3Dto Origin { get; set; } = new();
    [JsonPropertyName("forward")] public Vec3Dto Forward { get; set; } = new(1.0f, 0.0f, 0.0f);
    [JsonPropertyName("facingRight")] public bool FacingRight { get; set; } = true;
    [JsonPropertyName("behaviorFlags")] public int BehaviorFlags { get; set; }
    [JsonPropertyName("radius")] public float Radius { get; set; } = 1.8f;
    [JsonPropertyName("projectileCount")] public int ProjectileCount { get; set; } = 1;
    [JsonPropertyName("moveDistance")] public float MoveDistance { get; set; } = 2.6f;
    [JsonPropertyName("duration")] public float Duration { get; set; } = 0.6f;
}

public sealed class ByproductShareEvent
{
    [JsonPropertyName("regionId")] public string RegionId { get; set; } = string.Empty;
    [JsonPropertyName("enemyDisplayName")] public string EnemyDisplayName { get; set; } = string.Empty;
    [JsonPropertyName("isBoss")] public bool IsBoss { get; set; }
    [JsonPropertyName("bossId")] public string BossId { get; set; } = string.Empty;
    [JsonPropertyName("primaryResourceId")] public string PrimaryResourceId { get; set; } = string.Empty;
    [JsonPropertyName("primaryAmount")] public int PrimaryAmount { get; set; }
    [JsonPropertyName("secondaryResourceId")] public string SecondaryResourceId { get; set; } = string.Empty;
    [JsonPropertyName("secondaryAmount")] public int SecondaryAmount { get; set; }
    [JsonPropertyName("isFirstClear")] public bool IsFirstClear { get; set; }
    [JsonPropertyName("popupPos")] public Vec3Dto PopupPos { get; set; } = new();
}

public static class PartyNetworkJson
{
    private static readonly JsonSerializerOptions Opts = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Opts);

    public static bool TryDeserialize<T>(string? json, out T? value)
    {
        value = default;
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            value = JsonSerializer.Deserialize<T>(json, Opts);
            return value != null;
        }
        catch
        {
            value = default;
            return false;
        }
    }
}

/// <summary>
/// Pure C# Host-Authoritative Party Room Coordinator:
///   - Invite code validation (case-insensitive 6-char)
///   - Strict max-4 player slot capacity enforcement (refuses 5th player!)
///   - Personal vs Party Waystone installation permission gating
///   - Shared by live ENet PartyNetworkManager & dotnet fsi W_T12 unit tests.
/// </summary>
public sealed class PartyRoomAuthority
{
    public const int HostPeerId = 1;
    public const string PersonalScopeRejectMessage =
        "호스트가 개인 개척 모드로 설정했습니다. 호스트만 전이석을 설치할 수 있습니다.";

    public string InviteCode { get; private set; } = "FRN742";
    public int MaxPartySize { get; private set; } = 4;
    public WaystoneUnlockScope WaystoneScope { get; set; } = WaystoneUnlockScope.Personal;
    public Dictionary<int, PartyMemberState> Members { get; } = new();

    public int ActivePlayerCount => Members.Count;

    public void InitializeHostRoom(
        string inviteCode,
        int maxPartySize,
        WaystoneUnlockScope waystoneScope,
        string hostPlayerName,
        string hostClassId,
        string hostRegionId,
        string hostRankCode)
    {
        InviteCode = string.IsNullOrWhiteSpace(inviteCode) ? "FRN742" : inviteCode.Trim().ToUpperInvariant();
        MaxPartySize = Math.Clamp(maxPartySize <= 0 ? 4 : maxPartySize, 1, 4);
        WaystoneScope = waystoneScope;
        Members.Clear();
        Members[HostPeerId] = new PartyMemberState
        {
            PeerId = HostPeerId,
            PlayerName = string.IsNullOrWhiteSpace(hostPlayerName) ? "호스트 개척자" : hostPlayerName.Trim(),
            ClassId = string.IsNullOrWhiteSpace(hostClassId) ? "paladin" : hostClassId,
            RegionId = string.IsNullOrWhiteSpace(hostRegionId) ? WorldGraphData.RegionCapital : hostRegionId,
            IsHost = true,
            AdventurerRankCode = string.IsNullOrWhiteSpace(hostRankCode) ? "E-" : hostRankCode,
            FacingRight = true,
            AnimName = "idle",
            IsReady = true,
        };
    }

    public void UpdateInviteCode(string newCode)
    {
        if (!string.IsNullOrWhiteSpace(newCode))
        {
            InviteCode = newCode.Trim().ToUpperInvariant();
        }
    }

    public JoinValidationResult ValidateAndAdmitJoin(int peerId, HandshakeRequestPacket req)
    {
        if (peerId <= 0 || peerId == HostPeerId)
        {
            return new JoinValidationResult { Accepted = false, RejectReason = "유효하지 않은 피어 ID입니다." };
        }

        string supplied = (req.InviteCode ?? string.Empty).Trim().ToUpperInvariant();
        if (!string.Equals(supplied, InviteCode, StringComparison.OrdinalIgnoreCase))
        {
            return new JoinValidationResult
            {
                Accepted = false,
                RejectReason = $"초대 코드가 일치하지 않습니다. (입력: '{supplied}')",
            };
        }

        if (!Members.ContainsKey(peerId) && Members.Count >= MaxPartySize)
        {
            return new JoinValidationResult
            {
                Accepted = false,
                RejectReason = $"파티 정원이 가득 찼습니다 ({Members.Count}/{MaxPartySize}).",
            };
        }

        string cleanName = string.IsNullOrWhiteSpace(req.PlayerName) ? $"파티원 {Members.Count + 1}" : req.PlayerName.Trim();
        Members[peerId] = new PartyMemberState
        {
            PeerId = peerId,
            PlayerName = cleanName,
            ClassId = string.IsNullOrWhiteSpace(req.ClassId) ? "archer" : req.ClassId,
            RegionId = string.IsNullOrWhiteSpace(req.RegionId) ? WorldGraphData.RegionCapital : req.RegionId,
            IsHost = false,
            AdventurerRankCode = string.IsNullOrWhiteSpace(req.AdventurerRankCode) ? "E-" : req.AdventurerRankCode,
            FacingRight = true,
            AnimName = "idle",
            IsReady = true,
        };

        return new JoinValidationResult
        {
            Accepted = true,
            RejectReason = string.Empty,
            AssignedSlotIndex = Members.Count,
        };
    }

    public PartyMemberState? RemoveMember(int peerId)
    {
        if (peerId == HostPeerId) return null;
        if (Members.Remove(peerId, out PartyMemberState? removed))
        {
            return removed;
        }
        return null;
    }

    public bool CanPeerInstallWaystone(int peerId, out string rejectReason)
    {
        if (peerId == HostPeerId)
        {
            rejectReason = string.Empty;
            return true;
        }

        if (WaystoneScope == WaystoneUnlockScope.Party)
        {
            rejectReason = string.Empty;
            return true;
        }

        rejectReason = PersonalScopeRejectMessage;
        return false;
    }

    public List<PartyMemberState> GetOrderedMembers()
    {
        var list = new List<PartyMemberState>(Members.Values);
        list.Sort((a, b) =>
        {
            if (a.IsHost != b.IsHost) return a.IsHost ? -1 : 1;
            return a.PeerId.CompareTo(b.PeerId);
        });
        return list;
    }
}

/// <summary>
/// Pure C# Host-Authoritative World Boss Cooperative Combat Evaluator (mirrors WorldBossUnit math):
///   - Accumulates damage & break gauge from both Host and Guests
///   - Triggers 2.5s Visual Break Stagger (1.5x broken damage multiplier)
///   - On defeat, produces a fair 0G ByproductShareEvent distributed equally to all participants in the region.
/// </summary>
public sealed class AuthoritativeBossCombatState
{
    public const float BreakDurationSeconds = 2.5f;

    public string BossId { get; }
    public string RegionId { get; }
    public string DisplayName { get; }
    public int MaxHp { get; }
    public int CurrentHp { get; private set; }
    public float MaxBreakGauge { get; }
    public float CurrentBreakGauge { get; private set; }
    public bool IsBroken { get; private set; }
    public float BreakRemaining { get; private set; }
    public bool IsDefeated { get; private set; }
    public string RareMaterialId { get; }
    public string BonusMaterialId { get; }
    public int BonusMaterialAmount { get; }

    public AuthoritativeBossCombatState(
        string bossId,
        string regionId,
        string displayName,
        int maxHp,
        float maxBreakGauge,
        string rareMaterialId,
        string bonusMaterialId,
        int bonusMaterialAmount)
    {
        BossId = bossId;
        RegionId = regionId;
        DisplayName = displayName;
        MaxHp = maxHp;
        CurrentHp = maxHp;
        MaxBreakGauge = maxBreakGauge;
        RareMaterialId = rareMaterialId;
        BonusMaterialId = bonusMaterialId;
        BonusMaterialAmount = bonusMaterialAmount;
    }

    public int ApplyAuthoritativeHit(
        int attackerPeerId,
        int baseDamage,
        bool isStaggerHit,
        out bool triggeredBreakNow,
        out ByproductShareEvent? defeatReward)
    {
        triggeredBreakNow = false;
        defeatReward = null;
        if (IsDefeated || baseDamage <= 0) return 0;

        int finalDamage = IsBroken ? (int)MathF.Round(baseDamage * 1.5f) : baseDamage;
        CurrentHp = Math.Max(0, CurrentHp - finalDamage);

        if (!IsBroken)
        {
            float breakGain = (isStaggerHit || baseDamage >= 85) ? 38.0f : 18.0f;
            CurrentBreakGauge = MathF.Min(MaxBreakGauge, CurrentBreakGauge + breakGain);
            if (CurrentBreakGauge >= MaxBreakGauge)
            {
                IsBroken = true;
                BreakRemaining = BreakDurationSeconds;
                triggeredBreakNow = true;
            }
        }

        if (CurrentHp <= 0)
        {
            IsDefeated = true;
            IsBroken = false;
            BreakRemaining = 0.0f;
            defeatReward = new ByproductShareEvent
            {
                RegionId = RegionId,
                EnemyDisplayName = DisplayName,
                IsBoss = true,
                BossId = BossId,
                PrimaryResourceId = RareMaterialId,
                PrimaryAmount = 1,
                SecondaryResourceId = BonusMaterialId,
                SecondaryAmount = BonusMaterialAmount,
                IsFirstClear = true,
            };
        }

        return finalDamage;
    }

    public void AdvanceTime(float dt)
    {
        if (!IsBroken || dt <= 0.0f) return;
        BreakRemaining = MathF.Max(0.0f, BreakRemaining - dt);
        if (BreakRemaining <= 0.0f)
        {
            IsBroken = false;
            CurrentBreakGauge = 0.0f;
        }
    }

    public static void DistributeByproductReward(ByproductShareEvent evt, IEnumerable<WorldProgressState> participants)
    {
        foreach (WorldProgressState state in participants)
        {
            if (evt.IsBoss)
            {
                state.RecordBossDefeat(evt.BossId, evt.PrimaryResourceId, evt.SecondaryResourceId, evt.SecondaryAmount, out _);
            }
            else
            {
                state.RecordMonsterByproductDrop(evt.PrimaryResourceId, evt.PrimaryAmount, evt.SecondaryResourceId, evt.SecondaryAmount);
            }
        }
    }
}
