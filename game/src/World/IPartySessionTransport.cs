#nullable enable
using System;
using System.Collections.Generic;

namespace Fronteris.World;

public sealed class PartyMemberSlot
{
    public int SlotIndex { get; init; }
    public bool IsOccupied { get; init; }
    public bool IsHost { get; init; }
    public string PlayerName { get; init; } = string.Empty;
    public string StatusText { get; init; } = "친구 초대 대기";
}

/// <summary>
/// Pluggable Host-World / Party Invite networking contract.
/// Currently backed by OfflineHostSessionTransport (local personal/party host state & invite code);
/// designed so ENet or Steam Networking Sockets Relay can drop straight in later without UI changes.
/// </summary>
public interface IPartySessionTransport
{
    string TransportLabel { get; }
    bool IsHosting { get; }
    string InviteCode { get; }
    int MaxPartySize { get; }
    WaystoneUnlockScope WaystoneScope { get; }

    void StartHostSession(WorldProgressState progress);
    string RegenerateInviteCode(WorldProgressState progress);
    void SetWaystoneScope(WorldProgressState progress, WaystoneUnlockScope scope);
    IReadOnlyList<PartyMemberSlot> GetPartySlots(WorldProgressState progress);
}

public sealed class OfflineHostSessionTransport : IPartySessionTransport
{
    private static readonly char[] CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789".ToCharArray();
    private readonly Random _rng = new();

    public string TransportLabel => "로컬 호스트 서버 (ENet · Steam Relay 확장 준비)";
    public bool IsHosting { get; private set; }
    public string InviteCode { get; private set; } = "FRN742";
    public int MaxPartySize { get; private set; } = 4;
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
                PlayerName = progress.HostPlayerName,
                StatusText = "호스트 접속 중 · 월드 동기화 활성",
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
                StatusText = "초대 코드로 친구 합류 대기",
            });
        }
        return slots;
    }

    private string GenerateSixCharCode()
    {
        char[] buf = new char[6];
        for (int i = 0; i < buf.Length; i++)
        {
            buf[i] = CodeAlphabet[_rng.Next(CodeAlphabet.Length)];
        }
        return new string(buf);
    }
}
