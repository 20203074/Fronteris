#nullable enable
using System;
using System.Collections.Generic;
using Fronteris.Classes;

namespace Fronteris.World;

/// <summary>
/// Live ENetMultiplayerPeer + UDP LAN Invite-Code Beacon implementation of IPartySessionTransport.
/// Delegates active room lifecycle, RPC sync, and roster queries to PartyNetworkManager while preserving
/// 100% offline singleplayer compatibility when not hosting or joined.
/// </summary>
public sealed class ENetPartySessionTransport : IPartySessionTransport
{
    private readonly PartyNetworkManager _net;
    private readonly Random _rng = new();

    public ENetPartySessionTransport(PartyNetworkManager net)
    {
        _net = net;
    }

    public string TransportLabel => _net.Role switch
    {
        PartySessionRole.Host => $"ENet 호스트 활성 (UDP :{_net.GamePort} · LAN 비콘 :{_net.DiscoveryPort})",
        PartySessionRole.Guest => $"ENet 파티 게스트 참가 중 ({_net.ConnectedHostEndpoint})",
        _ => $"오프라인 싱글플레이 (ENet UDP :{_net.GamePort} 준비)",
    };

    public PartySessionRole Role => _net.Role;
    public bool IsHosting => _net.Role == PartySessionRole.Host;
    public bool IsGuest => _net.Role == PartySessionRole.Guest;
    public bool IsNetworkActive => _net.Role != PartySessionRole.Offline;
    public string InviteCode => _net.ActiveInviteCode;
    public int MaxPartySize => _net.MaxPartySize;
    public int ActivePlayerCount => _net.ActivePlayerCount;
    public int GamePort => _net.GamePort;
    public string ConnectionStatusText => _net.ConnectionStatusText;
    public WaystoneUnlockScope WaystoneScope => _net.ActiveWaystoneScope;

    public void StartHostSession(WorldProgressState progress)
    {
        if (string.IsNullOrWhiteSpace(progress.HostInviteCode) || progress.HostInviteCode.Length != 6)
        {
            progress.HostInviteCode = OfflineHostSessionTransport.GenerateCodeStatic(_rng);
        }
        _net.SyncOfflineMetadataFromProgress(progress);
    }

    public bool OpenENetHostRoom(WorldProgressState progress, int gamePort = LanRoomBeacon.DefaultGamePort, int discoveryPort = LanRoomBeacon.DefaultDiscoveryPort)
    {
        if (string.IsNullOrWhiteSpace(progress.HostInviteCode) || progress.HostInviteCode.Length != 6)
        {
            progress.HostInviteCode = OfflineHostSessionTransport.GenerateCodeStatic(_rng);
        }
        return _net.StartHostRoom(gamePort, discoveryPort);
    }

    public void JoinENetRoom(string inviteCode, string playerName, string directIpPort = "", int discoveryPort = LanRoomBeacon.DefaultDiscoveryPort)
    {
        _net.JoinRoomByInviteCode(inviteCode, playerName, directIpPort, discoveryPort);
    }

    public void LeaveOrCloseRoom()
    {
        _net.StopSession(showToast: true);
    }

    public string RegenerateInviteCode(WorldProgressState progress)
    {
        string code = OfflineHostSessionTransport.GenerateCodeStatic(_rng);
        progress.SetHostSessionMetadata(progress.WorldName, progress.HostPlayerName, code, progress.SessionDefaultWaystoneScope);
        _net.UpdateHostInviteCode(code);
        return code;
    }

    public void SetWaystoneScope(WorldProgressState progress, WaystoneUnlockScope scope)
    {
        WaystoneUnlockScope normalized = scope == WaystoneUnlockScope.Party
            ? WaystoneUnlockScope.Party
            : WaystoneUnlockScope.Personal;
        progress.SetHostSessionMetadata(progress.WorldName, progress.HostPlayerName, progress.HostInviteCode, normalized);
        _net.SetHostWaystoneScope(normalized);
    }

    public IReadOnlyList<PartyMemberSlot> GetPartySlots(WorldProgressState progress)
    {
        int cap = Math.Clamp(MaxPartySize, 1, 4);
        IReadOnlyList<PartyMemberState> members = GetActiveMembers(progress);
        var slots = new List<PartyMemberSlot>(cap);

        for (int i = 0; i < cap; i++)
        {
            if (i < members.Count)
            {
                PartyMemberState m = members[i];
                string clsName = ResolveClassDisplayName(m.ClassId);
                string regName = ResolveRegionDisplayName(m.RegionId);
                string roleTag = m.IsHost ? "호스트" : "파티원";
                string status = _net.Role == PartySessionRole.Offline
                    ? $"{clsName} · {regName} · 오프라인 대기"
                    : $"[{m.AdventurerRankCode}] {clsName} · {regName} · {roleTag}";

                slots.Add(new PartyMemberSlot
                {
                    SlotIndex = i + 1,
                    IsOccupied = true,
                    IsHost = m.IsHost,
                    PeerId = m.PeerId,
                    PlayerName = m.PlayerName,
                    ClassId = m.ClassId,
                    RegionId = m.RegionId,
                    RankCode = m.AdventurerRankCode,
                    StatusText = status,
                });
            }
            else
            {
                slots.Add(new PartyMemberSlot
                {
                    SlotIndex = i + 1,
                    IsOccupied = false,
                    IsHost = false,
                    PlayerName = $"파티 슬롯 {i + 1}",
                    StatusText = _net.Role == PartySessionRole.Host
                        ? "6자리 초대 코드로 친구 합류 대기"
                        : "빈 파티 슬롯",
                });
            }
        }
        return slots;
    }

    public IReadOnlyList<PartyMemberState> GetActiveMembers(WorldProgressState progress)
    {
        return _net.GetOrderedMembersSnapshot();
    }

    public static string ResolveClassDisplayName(string classId)
    {
        foreach (CharacterClassData c in CharacterClassCatalog.All)
        {
            if (string.Equals(c.Id, classId, StringComparison.OrdinalIgnoreCase))
            {
                return c.DisplayName;
            }
        }
        return "성기사";
    }

    public static string ResolveRegionDisplayName(string regionId) => regionId switch
    {
        WorldGraphData.RegionCapital => "중앙 대도시",
        WorldGraphData.RegionEastFrontier => "동부 개척지",
        WorldGraphData.RegionNorthUncharted => "북부 미개척 협곡",
        _ => regionId,
    };
}
