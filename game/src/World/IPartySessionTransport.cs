#nullable enable
using System;
using System.Collections.Generic;

namespace Fronteris.World;

public sealed class PartyMemberSlot
{
    public int SlotIndex { get; init; }
    public bool IsOccupied { get; init; }
    public bool IsHost { get; init; }
    public int PeerId { get; init; }
    public string PlayerName { get; init; } = string.Empty;
    public string ClassId { get; init; } = string.Empty;
    public string RegionId { get; init; } = string.Empty;
    public string RankCode { get; init; } = "E-";
    public string StatusText { get; init; } = "친구 초대 대기";
}

/// <summary>
/// Pluggable Host-World / Party Invite networking contract.
/// Supports both OfflineHostSessionTransport (unit tests / local offline) and live ENetPartySessionTransport
/// (Godot 4.8 ENetMultiplayerPeer + UDP LAN Invite-Code Beacon), ready for Steam Networking Sockets Relay.
/// </summary>
public interface IPartySessionTransport
{
    string TransportLabel { get; }
    PartySessionRole Role { get; }
    bool IsHosting { get; }
    bool IsGuest { get; }
    bool IsNetworkActive { get; }
    string InviteCode { get; }
    int MaxPartySize { get; }
    int ActivePlayerCount { get; }
    int GamePort { get; }
    string ConnectionStatusText { get; }
    WaystoneUnlockScope WaystoneScope { get; }

    void StartHostSession(WorldProgressState progress);
    string RegenerateInviteCode(WorldProgressState progress);
    void SetWaystoneScope(WorldProgressState progress, WaystoneUnlockScope scope);
    IReadOnlyList<PartyMemberSlot> GetPartySlots(WorldProgressState progress);
    IReadOnlyList<PartyMemberState> GetActiveMembers(WorldProgressState progress);
}

public sealed class OfflineHostSessionTransport : IPartySessionTransport
{
    private static readonly char[] CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789".ToCharArray();
    private readonly Random _rng = new();

    public string TransportLabel => "오프라인 로컬 호스트 (ENet 대기)";
    public PartySessionRole Role => PartySessionRole.Offline;
    public bool IsHosting { get; private set; }
    public bool IsGuest => false;
    public bool IsNetworkActive => false;
    public string InviteCode { get; private set; } = "FRN742";
    public int MaxPartySize { get; private set; } = 4;
    public int ActivePlayerCount => 1;
    public int GamePort => LanRoomBeacon.DefaultGamePort;
    public string ConnectionStatusText => "오프라인 싱글플레이";
    public WaystoneUnlockScope WaystoneScope { get; private set; } = WaystoneUnlockScope.Personal;

    public void StartHostSession(WorldProgressState progress)
    {
        IsHosting = true;
        if (string.IsNullOrWhiteSpace(progress.HostInviteCode) || progress.HostInviteCode.Length != 6)
        {
            progress.HostInviteCode = GenerateSixCharCode();
        }
        InviteCode = progress.HostInviteCode;
        MaxPartySize = Math.Clamp(progress.MaxPartySize, 1, 4);
        WaystoneScope = progress.SessionDefaultWaystoneScope;
    }

    public string RegenerateInviteCode(WorldProgressState progress)
    {
        string code = GenerateSixCharCode();
        InviteCode = code;
        progress.SetHostSessionMetadata(progress.WorldName, progress.HostPlayerName, code, progress.SessionDefaultWaystoneScope);
        return code;
    }

    public void SetWaystoneScope(WorldProgressState progress, WaystoneUnlockScope scope)
    {
        WaystoneUnlockScope normalized = scope == WaystoneUnlockScope.Party
            ? WaystoneUnlockScope.Party
            : WaystoneUnlockScope.Personal;
        WaystoneScope = normalized;
        progress.SetHostSessionMetadata(progress.WorldName, progress.HostPlayerName, progress.HostInviteCode, normalized);
    }

    public IReadOnlyList<PartyMemberSlot> GetPartySlots(WorldProgressState progress)
    {
        int cap = Math.Clamp(progress.MaxPartySize, 1, 4);
        var slots = new List<PartyMemberSlot>(cap)
        {
            new()
            {
                SlotIndex = 1,
                IsOccupied = true,
                IsHost = true,
                PeerId = PartyRoomAuthority.HostPeerId,
                PlayerName = progress.HostPlayerName,
                RankCode = progress.CurrentRankCode,
                RegionId = progress.CurrentRegionId,
                StatusText = "로컬 호스트 대기 · ENet 방 개설 가능",
            }
        };
        for (int i = 2; i <= cap; i++)
        {
            slots.Add(new PartyMemberSlot
            {
                SlotIndex = i,
                IsOccupied = false,
                IsHost = false,
                PlayerName = $"파티 슬롯 {i}",
                StatusText = "ENet 호스트 방 개설 후 친구 합류 가능",
            });
        }
        return slots;
    }

    public IReadOnlyList<PartyMemberState> GetActiveMembers(WorldProgressState progress)
    {
        return new[]
        {
            new PartyMemberState
            {
                PeerId = PartyRoomAuthority.HostPeerId,
                PlayerName = progress.HostPlayerName,
                RegionId = progress.CurrentRegionId,
                IsHost = true,
                AdventurerRankCode = progress.CurrentRankCode,
                IsReady = true,
            }
        };
    }

    public static string GenerateCodeStatic(Random rng)
    {
        char[] buf = new char[6];
        for (int i = 0; i < buf.Length; i++)
        {
            buf[i] = CodeAlphabet[rng.Next(CodeAlphabet.Length)];
        }
        return new string(buf);
    }

    private string GenerateSixCharCode() => GenerateCodeStatic(_rng);
}
