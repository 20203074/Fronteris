#nullable enable
using System;
using System.Text;
using Godot;

namespace Fronteris.World;

/// <summary>
/// UDP Local/LAN Invite-Code Discovery Beacon (Godot 4.8 PacketPeerUdp):
///   - Host mode: binds discoveryPort (default 24561) and answers matching InviteCode probes with Host GamePort & metadata.
///   - Guest mode: probes 127.0.0.1 and 255.255.255.255 for up to 1.2s to resolve a 6-char invite code -> HostIp:Port.
/// </summary>
public sealed class LanRoomBeacon
{
    public const int DefaultGamePort = 24560;
    public const int DefaultDiscoveryPort = 24561;

    public event Action<LanBeaconPacket>? RoomDiscovered;
    public event Action<string>? DiscoveryTimedOut;

    public bool IsAdvertising { get; private set; }
    public bool IsDiscovering { get; private set; }
    public int DiscoveryPort { get; private set; } = DefaultDiscoveryPort;

    private PacketPeerUdp? _hostUdp;
    private Func<LanBeaconPacket>? _packetBuilder;

    private PacketPeerUdp? _guestUdp;
    private string _targetInviteCode = string.Empty;
    private float _discoveryRemaining;
    private float _probeSendCooldown;

    public bool StartAdvertising(Func<LanBeaconPacket> packetBuilder, int discoveryPort = DefaultDiscoveryPort)
    {
        StopAdvertising();
        DiscoveryPort = discoveryPort > 0 ? discoveryPort : DefaultDiscoveryPort;
        _packetBuilder = packetBuilder;

        var udp = new PacketPeerUdp();
        Error err = udp.Bind(DiscoveryPort, "*");
        if (err != Error.Ok)
        {
            GD.PushWarning($"[LanRoomBeacon] Could not bind UDP discovery port {DiscoveryPort} ({err}); direct IP:Port join still works.");
            udp.Close();
            return false;
        }

        _hostUdp = udp;
        IsAdvertising = true;
        return true;
    }

    public void StopAdvertising()
    {
        if (_hostUdp != null)
        {
            _hostUdp.Close();
            _hostUdp = null;
        }
        _packetBuilder = null;
        IsAdvertising = false;
    }

    public bool StartDiscovery(string inviteCode, int discoveryPort = DefaultDiscoveryPort, float timeoutSec = 1.2f)
    {
        StopDiscovery();
        DiscoveryPort = discoveryPort > 0 ? discoveryPort : DefaultDiscoveryPort;
        _targetInviteCode = (inviteCode ?? string.Empty).Trim().ToUpperInvariant();
        _discoveryRemaining = MathF.Max(0.35f, timeoutSec);
        _probeSendCooldown = 0.0f;

        var udp = new PacketPeerUdp();
        Error err = udp.Bind(0, "*");
        if (err != Error.Ok)
        {
            GD.PushWarning($"[LanRoomBeacon] Failed to bind guest ephemeral UDP socket ({err}).");
            udp.Close();
            return false;
        }
        udp.SetBroadcastEnabled(true);

        _guestUdp = udp;
        IsDiscovering = true;
        SendDiscoveryProbes();
        return true;
    }

    public void StopDiscovery()
    {
        if (_guestUdp != null)
        {
            _guestUdp.Close();
            _guestUdp = null;
        }
        IsDiscovering = false;
        _discoveryRemaining = 0.0f;
    }

    public void StopAll()
    {
        StopAdvertising();
        StopDiscovery();
    }

    public void Poll(float dt)
    {
        if (IsAdvertising) PollHost();
        if (IsDiscovering) PollDiscovery(dt);
    }

    private void PollHost()
    {
        if (_hostUdp == null || _packetBuilder == null) return;

        int guard = 0;
        while (_hostUdp.GetAvailablePacketCount() > 0 && guard++ < 32)
        {
            byte[] raw = _hostUdp.GetPacket();
            if (raw.Length == 0) continue;

            string senderIp = _hostUdp.GetPacketIP();
            int senderPort = _hostUdp.GetPacketPort();
            string json = Encoding.UTF8.GetString(raw);
            if (!PartyNetworkJson.TryDeserialize(json, out LanDiscoveryProbe? probe) || probe == null) continue;
            if (!string.Equals(probe.Protocol, LanDiscoveryProbe.ProtocolTag, StringComparison.Ordinal)) continue;

            LanBeaconPacket reply = _packetBuilder();
            string wantCode = (probe.InviteCode ?? string.Empty).Trim().ToUpperInvariant();
            if (!string.IsNullOrEmpty(wantCode)
                && !string.Equals(wantCode, reply.InviteCode, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            byte[] replyBytes = Encoding.UTF8.GetBytes(reply.ToJson());
            if (_hostUdp.SetDestAddress(senderIp, senderPort) == Error.Ok)
            {
                _hostUdp.PutPacket(replyBytes);
            }
        }
    }

    private void PollDiscovery(float dt)
    {
        if (_guestUdp == null) return;

        int guard = 0;
        while (_guestUdp.GetAvailablePacketCount() > 0 && guard++ < 32)
        {
            byte[] raw = _guestUdp.GetPacket();
            if (raw.Length == 0) continue;

            string responderIp = _guestUdp.GetPacketIP();
            string json = Encoding.UTF8.GetString(raw);
            if (!LanBeaconPacket.TryFromJson(json, out LanBeaconPacket? pkt) || pkt == null) continue;

            if (!string.IsNullOrEmpty(_targetInviteCode)
                && !string.Equals(pkt.InviteCode, _targetInviteCode, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            pkt.ResolvedHostIp = NormalizeResolvedIp(responderIp);
            StopDiscovery();
            RoomDiscovered?.Invoke(pkt);
            return;
        }

        _probeSendCooldown -= dt;
        if (_probeSendCooldown <= 0.0f)
        {
            SendDiscoveryProbes();
            _probeSendCooldown = 0.22f;
        }

        _discoveryRemaining -= dt;
        if (_discoveryRemaining <= 0.0f)
        {
            string missedCode = _targetInviteCode;
            StopDiscovery();
            DiscoveryTimedOut?.Invoke(missedCode);
        }
    }

    private void SendDiscoveryProbes()
    {
        if (_guestUdp == null) return;
        var probe = new LanDiscoveryProbe { InviteCode = _targetInviteCode };
        byte[] payload = Encoding.UTF8.GetBytes(PartyNetworkJson.Serialize(probe));

        // 1) Localhost loopback probe (guaranteed fast local 2-process discovery on Windows!)
        if (_guestUdp.SetDestAddress("127.0.0.1", DiscoveryPort) == Error.Ok)
        {
            _guestUdp.PutPacket(payload);
        }
        // 2) LAN subnet broadcast probe
        if (_guestUdp.SetDestAddress("255.255.255.255", DiscoveryPort) == Error.Ok)
        {
            _guestUdp.PutPacket(payload);
        }
    }

    private static string NormalizeResolvedIp(string rawIp)
    {
        if (string.IsNullOrWhiteSpace(rawIp) || rawIp == "0.0.0.0" || rawIp == "::1" || rawIp == "::ffff:127.0.0.1")
        {
            return "127.0.0.1";
        }
        if (rawIp.StartsWith("::ffff:", StringComparison.OrdinalIgnoreCase))
        {
            return rawIp.Substring(7);
        }
        return rawIp;
    }

    public static bool TryParseDirectAddress(string? input, int defaultPort, out string host, out int port)
    {
        host = string.Empty;
        port = defaultPort > 0 ? defaultPort : DefaultGamePort;
        if (string.IsNullOrWhiteSpace(input)) return false;

        string trimmed = input.Trim();
        int colon = trimmed.LastIndexOf(':');
        if (colon > 0 && colon < trimmed.Length - 1)
        {
            string maybeHost = trimmed.Substring(0, colon).Trim();
            string maybePort = trimmed.Substring(colon + 1).Trim();
            if (int.TryParse(maybePort, out int parsedPort) && parsedPort > 0 && parsedPort <= 65535 && !string.IsNullOrWhiteSpace(maybeHost))
            {
                host = maybeHost;
                port = parsedPort;
                return true;
            }
        }

        host = trimmed;
        return true;
    }
}
