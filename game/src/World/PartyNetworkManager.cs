#nullable enable
using System;
using System.Collections.Generic;
using Fronteris.Lookdev;
using Godot;

namespace Fronteris.World;

/// <summary>
/// Live Godot 4.8 ENetMultiplayerPeer + UDP LanRoomBeacon Cooperative Party Coordinator.
/// Lives at identical NodePath `/root/WorldRoot/PartyNetworkManager` on both Host and Guest so every [Rpc]
/// resolves reliably with zero scene-tree path drift:
///   - Host: ENet CreateServer(port, maxClients: 3) + UDP discovery responder + authoritative Boss/Monster/Waystone state
///   - Guest: UDP 6-char invite-code auto-discovery (1.2s) or direct IP:Port ENet CreateClient + strict local save isolation
///   - 20Hz UnreliableOrdered player transform/facing/anim/class sync -> HD-2D RemotePartyAvatar interpolation
///   - Reliable SkillCastSyncEvent VFX broadcast, Host-authoritative combat & 0G byproduct sharing, Personal/Party Waystone unlock
/// </summary>
public partial class PartyNetworkManager : Node
{
    public const float PlayerSyncIntervalSeconds = 0.05f; // 20Hz
    public const float NpcSyncIntervalSeconds = 0.066f;   // 15Hz

    public event Action? SessionStateChanged;
    public event Action<string>? SessionStatusMessage;
    public event Action<string>? JoinRejected;
    public event Action<WaystoneSyncEvent>? WaystoneSynced;

    public PartySessionRole Role { get; private set; } = PartySessionRole.Offline;
    public int GamePort { get; private set; } = LanRoomBeacon.DefaultGamePort;
    public int DiscoveryPort { get; private set; } = LanRoomBeacon.DefaultDiscoveryPort;
    public string ActiveInviteCode { get; private set; } = "FRN742";
    public string ConnectedHostEndpoint { get; private set; } = string.Empty;
    public string LocalPlayerName { get; set; } = "개척자";
    public string ConnectionStatusText { get; private set; } = "오프라인 싱글플레이";
    public int MaxPartySize => _authority.MaxPartySize;
    public WaystoneUnlockScope ActiveWaystoneScope =>
        Role == PartySessionRole.Host
            ? _authority.WaystoneScope
            : (Role == PartySessionRole.Guest ? _guestSyncedWaystoneScope : (_manager?.Progress.SessionDefaultWaystoneScope ?? WaystoneUnlockScope.Personal));
    public int ActivePlayerCount => Role switch
    {
        PartySessionRole.Host => Math.Max(1, _authority.ActivePlayerCount),
        PartySessionRole.Guest => Math.Max(1, _guestMembers.Count),
        _ => 1,
    };
    public bool IsHandshakeComplete { get; private set; }
    public bool IsNetworkClient => Role == PartySessionRole.Guest;
    public bool IsNetworkHost => Role == PartySessionRole.Host;
    public int LocalPeerId => Role == PartySessionRole.Offline ? PartyRoomAuthority.HostPeerId : Multiplayer.GetUniqueId();
    public int SkillCastEventsReceived { get; private set; }
    public int BossSnapshotsReceived { get; private set; }
    public int WaystoneRejectionsReceived { get; private set; }
    public string LastWaystoneRejectionMessage { get; private set; } = string.Empty;

    private WorldTransitionManager? _manager;
    private readonly PartyRoomAuthority _authority = new();
    private readonly LanRoomBeacon _beacon = new();
    private readonly Dictionary<int, PartyMemberState> _guestMembers = new();
    private readonly Dictionary<int, RemotePartyAvatar> _remoteAvatars = new();
    private readonly Dictionary<int, double> _pendingRejectDisconnectPeerIds = new();

    private Node3D? _avatarContainer;
    private ENetMultiplayerPeer? _enetPeer;
    private bool _signalsHooked;
    private float _playerSyncTimer;
    private float _npcSyncTimer;

    // Guest connection / handshake scratch
    private string _pendingJoinInviteCode = string.Empty;
    private string _pendingJoinPlayerName = "파티 여행자";
    private WaystoneUnlockScope _guestSyncedWaystoneScope = WaystoneUnlockScope.Personal;
    private string _guestSyncedHostWorldName = string.Empty;
    private string _guestSyncedHostPlayerName = string.Empty;
    private HostWorldSaveData? _guestPreJoinLocalBackup;

    public string GuestSyncedHostWorldName => _guestSyncedHostWorldName;
    public string GuestSyncedHostPlayerName => _guestSyncedHostPlayerName;

    public void Initialize(WorldTransitionManager manager)
    {
        _manager = manager;
        LocalPlayerName = manager.Progress.HostPlayerName;
        ActiveInviteCode = manager.Progress.HostInviteCode;

        _avatarContainer = new Node3D { Name = "RemotePartyAvatars" };
        manager.AddChild(_avatarContainer);

        _beacon.RoomDiscovered += OnLanRoomDiscovered;
        _beacon.DiscoveryTimedOut += OnLanDiscoveryTimedOut;
        HookMultiplayerSignals();
    }

    public override void _ExitTree()
    {
        _beacon.RoomDiscovered -= OnLanRoomDiscovered;
        _beacon.DiscoveryTimedOut -= OnLanDiscoveryTimedOut;
        _beacon.StopAll();
        UnhookMultiplayerSignals();
        if (_enetPeer != null)
        {
            _enetPeer.Close();
            _enetPeer = null;
        }
    }

    public void SyncOfflineMetadataFromProgress(WorldProgressState progress)
    {
        if (Role == PartySessionRole.Offline)
        {
            ActiveInviteCode = progress.HostInviteCode;
            LocalPlayerName = progress.HostPlayerName;
            _authority.InitializeHostRoom(
                progress.HostInviteCode,
                progress.MaxPartySize,
                progress.SessionDefaultWaystoneScope,
                progress.HostPlayerName,
                _manager?.GetActiveClassId() ?? "paladin",
                progress.CurrentRegionId,
                progress.CurrentRankCode);
        }
    }

    public bool StartHostRoom(int gamePort = LanRoomBeacon.DefaultGamePort, int discoveryPort = LanRoomBeacon.DefaultDiscoveryPort)
    {
        if (_manager == null) return false;
        StopSession(showToast: false);

        GamePort = gamePort > 0 ? gamePort : LanRoomBeacon.DefaultGamePort;
        DiscoveryPort = discoveryPort > 0 ? discoveryPort : LanRoomBeacon.DefaultDiscoveryPort;

        var peer = new ENetMultiplayerPeer();
        Error err = peer.CreateServer(GamePort, maxClients: 3);
        if (err != Error.Ok)
        {
            ConnectionStatusText = $"ENet 호스트 방 개설 실패 ({err}, 포트 {GamePort})";
            SessionStatusMessage?.Invoke(ConnectionStatusText);
            _manager.ShowToast(ConnectionStatusText, 3.2f);
            peer.Close();
            return false;
        }

        _enetPeer = peer;
        Multiplayer.MultiplayerPeer = peer;
        Role = PartySessionRole.Host;
        IsHandshakeComplete = true;
        ActiveInviteCode = _manager.Progress.HostInviteCode;
        LocalPlayerName = _manager.Progress.HostPlayerName;
        ConnectedHostEndpoint = $"0.0.0.0:{GamePort}";

        _authority.InitializeHostRoom(
            ActiveInviteCode,
            _manager.Progress.MaxPartySize,
            _manager.Progress.SessionDefaultWaystoneScope,
            LocalPlayerName,
            _manager.GetActiveClassId(),
            _manager.GetCurrentRegionId(),
            _manager.GetAdventurerRankCode());

        bool beaconOk = _beacon.StartAdvertising(BuildLanBeaconPacket, DiscoveryPort);
        ConnectionStatusText = beaconOk
            ? $"호스트 방 개설 완료! 코드 [{ActiveInviteCode}] (UDP :{GamePort} · LAN 자동탐색 활성)"
            : $"호스트 방 개설 완료! 코드 [{ActiveInviteCode}] (UDP :{GamePort})";

        GD.Print($"[ENET-HOST] Started server port={GamePort} beacon={DiscoveryPort} code={ActiveInviteCode} scope={_authority.WaystoneScope}");
        _manager.ShowToast($"ENet 호스트 방 개설 완료! 초대 코드: {ActiveInviteCode}", 3.4f);
        SessionStatusMessage?.Invoke(ConnectionStatusText);
        SessionStateChanged?.Invoke();
        return true;
    }

    public void JoinRoomByInviteCode(
        string inviteCode,
        string playerName,
        string directHostIpPort = "",
        int discoveryPort = LanRoomBeacon.DefaultDiscoveryPort)
    {
        if (_manager == null) return;
        string cleanCode = (inviteCode ?? string.Empty).Trim().ToUpperInvariant();
        if (cleanCode.Length != 6)
        {
            ConnectionStatusText = "6자리 초대 코드를 정확히 입력해 주세요.";
            SessionStatusMessage?.Invoke(ConnectionStatusText);
            return;
        }

        StopSession(showToast: false);
        DiscoveryPort = discoveryPort > 0 ? discoveryPort : LanRoomBeacon.DefaultDiscoveryPort;
        _pendingJoinInviteCode = cleanCode;
        _pendingJoinPlayerName = string.IsNullOrWhiteSpace(playerName) ? "파티 여행자" : playerName.Trim();
        LocalPlayerName = _pendingJoinPlayerName;

        if (LanRoomBeacon.TryParseDirectAddress(directHostIpPort, LanRoomBeacon.DefaultGamePort, out string hostIp, out int port))
        {
            ConnectENetClient(hostIp, port, cleanCode);
            return;
        }

        ConnectionStatusText = $"초대 코드 [{cleanCode}]로 LAN/로컬 호스트 탐색 중 (최대 1.2초)...";
        SessionStatusMessage?.Invoke(ConnectionStatusText);
        SessionStateChanged?.Invoke();
        GD.Print($"[ENET-GUEST] Probing LAN beacon port={DiscoveryPort} for code={cleanCode}");
        if (!_beacon.StartDiscovery(cleanCode, DiscoveryPort, timeoutSec: 1.2f))
        {
            ConnectionStatusText = "UDP 탐색 소켓 생성 실패 — 호스트 IP:포트를 직접 입력해 주세요.";
            SessionStatusMessage?.Invoke(ConnectionStatusText);
            JoinRejected?.Invoke(ConnectionStatusText);
        }
    }

    public void StopSession(bool showToast = true)
    {
        PartySessionRole prevRole = Role;
        _beacon.StopAll();
        _pendingRejectDisconnectPeerIds.Clear();

        if (_enetPeer != null)
        {
            _enetPeer.Close();
            _enetPeer = null;
        }
        if (IsInsideTree() && Multiplayer != null)
        {
            Multiplayer.MultiplayerPeer = new OfflineMultiplayerPeer();
        }

        Role = PartySessionRole.Offline;
        IsHandshakeComplete = false;
        ConnectedHostEndpoint = string.Empty;
        _guestMembers.Clear();
        ClearAllRemoteAvatars();

        // Guest save isolation: restore guest's own pre-join local world state cleanly (ZERO overwrite of host_world_slot1.json!)
        if (prevRole == PartySessionRole.Guest && _guestPreJoinLocalBackup != null && _manager != null)
        {
            HostWorldSaveData backup = _guestPreJoinLocalBackup;
            _guestPreJoinLocalBackup = null;
            _manager.Progress.RestoreFromSnapshot(backup);
            _manager.RefreshSceneNetworkMode();
        }
        else if (_manager != null)
        {
            _manager.RefreshSceneNetworkMode();
        }

        if (_manager != null)
        {
            ActiveInviteCode = _manager.Progress.HostInviteCode;
            LocalPlayerName = _manager.Progress.HostPlayerName;
        }

        ConnectionStatusText = prevRole switch
        {
            PartySessionRole.Host => "호스트 방이 종료되어 오프라인 싱글플레이로 전환되었습니다.",
            PartySessionRole.Guest => "파티에서 퇴장하여 오프라인 싱글플레이로 안전 복귀했습니다.",
            _ => "오프라인 싱글플레이",
        };

        if (showToast && prevRole != PartySessionRole.Offline)
        {
            _manager?.ShowToast(ConnectionStatusText, 3.0f);
        }

        SessionStatusMessage?.Invoke(ConnectionStatusText);
        SessionStateChanged?.Invoke();
    }

    public void UpdateHostInviteCode(string code)
    {
        ActiveInviteCode = code.Trim().ToUpperInvariant();
        if (Role == PartySessionRole.Host)
        {
            _authority.UpdateInviteCode(ActiveInviteCode);
            SessionStateChanged?.Invoke();
        }
    }

    public void SetHostWaystoneScope(WaystoneUnlockScope scope)
    {
        _authority.WaystoneScope = scope;
        if (Role == PartySessionRole.Host && IsInsideTree())
        {
            GD.Print($"[ENET-HOST] WaystoneUnlockScope switched -> {scope}");
            Rpc(MethodName.RpcS2C_WaystoneScopeChanged, (int)scope);
        }
        SessionStateChanged?.Invoke();
    }

    public IReadOnlyList<PartyMemberState> GetOrderedMembersSnapshot()
    {
        if (Role == PartySessionRole.Host)
        {
            UpdateLocalHostMemberInAuthority();
            return _authority.GetOrderedMembers();
        }
        if (Role == PartySessionRole.Guest)
        {
            var list = new List<PartyMemberState>(_guestMembers.Values);
            list.Sort((a, b) => a.IsHost != b.IsHost ? (a.IsHost ? -1 : 1) : a.PeerId.CompareTo(b.PeerId));
            return list;
        }
        return new[]
        {
            new PartyMemberState
            {
                PeerId = PartyRoomAuthority.HostPeerId,
                PlayerName = _manager?.Progress.HostPlayerName ?? LocalPlayerName,
                ClassId = _manager?.GetActiveClassId() ?? "paladin",
                RegionId = _manager?.GetCurrentRegionId() ?? WorldGraphData.RegionCapital,
                IsHost = true,
                AdventurerRankCode = _manager?.GetAdventurerRankCode() ?? "E-",
                IsReady = true,
            }
        };
    }

    public RemotePartyAvatar? GetRemoteAvatar(int peerId)
    {
        return _remoteAvatars.TryGetValue(peerId, out RemotePartyAvatar? av) && IsInstanceValid(av) ? av : null;
    }

    public RemotePartyAvatar? GetFirstVisibleRemoteAvatar()
    {
        foreach (RemotePartyAvatar av in _remoteAvatars.Values)
        {
            if (IsInstanceValid(av) && av.Visible) return av;
        }
        return null;
    }

    public int GetVisibleRemoteAvatarCount()
    {
        int count = 0;
        foreach (RemotePartyAvatar av in _remoteAvatars.Values)
        {
            if (IsInstanceValid(av) && av.Visible) count++;
        }
        return count;
    }

    public void NotifyLocalRegionChanged(string newRegionId)
    {
        foreach (RemotePartyAvatar av in _remoteAvatars.Values)
        {
            if (IsInstanceValid(av)) av.SetLocalRegion(newRegionId);
        }

        if (Role == PartySessionRole.Host)
        {
            UpdateLocalHostMemberInAuthority();
            BroadcastMemberListToGuests();
            BroadcastRegionNpcsImmediate();
        }
        else if (Role == PartySessionRole.Guest && IsHandshakeComplete)
        {
            SendLocalStateNow(reliable: true);
        }
        SessionStateChanged?.Invoke();
    }

    public void NotifyLocalClassChanged(string newClassId)
    {
        if (Role == PartySessionRole.Host)
        {
            UpdateLocalHostMemberInAuthority();
            BroadcastMemberListToGuests();
        }
        else if (Role == PartySessionRole.Guest && IsHandshakeComplete)
        {
            SendLocalStateNow(reliable: true);
        }
        SessionStateChanged?.Invoke();
    }

    public void SetHudVisible(bool visible)
    {
        foreach (RemotePartyAvatar av in _remoteAvatars.Values)
        {
            if (IsInstanceValid(av)) av.SetHudVisible(visible);
        }
    }

    public void BroadcastLocalSkillCast(SkillCastSyncEvent evt)
    {
        if (Role == PartySessionRole.Offline || !IsHandshakeComplete || _manager == null) return;
        evt.CasterPeerId = LocalPeerId;
        evt.RegionId = _manager.GetCurrentRegionId();
        string json = PartyNetworkJson.Serialize(evt);

        if (Role == PartySessionRole.Host)
        {
            Rpc(MethodName.RpcS2C_SkillCast, json);
        }
        else if (Role == PartySessionRole.Guest)
        {
            RpcId(PartyRoomAuthority.HostPeerId, MethodName.RpcC2S_SkillCast, json);
        }
    }

    public void SendGuestDamageRequest(
        bool isBoss,
        string targetKey,
        int damage,
        Vector3 hitFromWorldPos,
        Color accentColor,
        bool isStagger)
    {
        if (Role != PartySessionRole.Guest || !IsHandshakeComplete || _manager == null) return;
        RpcId(
            PartyRoomAuthority.HostPeerId,
            MethodName.RpcC2S_RequestDamageNpc,
            _manager.GetCurrentRegionId(),
            isBoss,
            targetKey,
            damage,
            hitFromWorldPos.X,
            hitFromWorldPos.Y,
            hitFromWorldPos.Z,
            accentColor.ToHtml(false),
            isStagger);
    }

    public void RequestInstallWaystoneFromGuest(string waystoneId, string regionId, string displayName)
    {
        if (Role != PartySessionRole.Guest || !IsHandshakeComplete) return;
        RpcId(PartyRoomAuthority.HostPeerId, MethodName.RpcC2S_RequestInstallWaystone, waystoneId, regionId, displayName);
    }

    public void BroadcastHostWaystoneUnlocked(WaystoneRecord record, int requestedByPeerId)
    {
        if (Role != PartySessionRole.Host) return;
        var evt = new WaystoneSyncEvent
        {
            WaystoneId = record.WaystoneId,
            RegionId = record.RegionId,
            DisplayName = record.DisplayName,
            Scope = record.Scope,
            PioneerName = record.PioneerName,
            RequestedByPeerId = requestedByPeerId,
            Approved = true,
            Message = $"최초의 전이석 설치 완료 ({WorldProgressState.GetWaystoneScopeLabel(record.Scope)}) — {record.PioneerName} 개척!",
        };
        Rpc(MethodName.RpcS2C_WaystoneUnlocked, PartyNetworkJson.Serialize(evt));
        WaystoneSynced?.Invoke(evt);
    }

    public void BroadcastHostBossSnapshot(BossSyncSnapshot snap, bool reliable)
    {
        if (Role != PartySessionRole.Host || _authority.ActivePlayerCount < 2) return;
        string json = PartyNetworkJson.Serialize(snap);
        if (reliable) Rpc(MethodName.RpcS2C_BossStateReliable, json);
        else Rpc(MethodName.RpcS2C_BossState, json);
    }

    public void BroadcastHostMonsterSnapshot(MonsterSyncSnapshot snap, bool reliable)
    {
        if (Role != PartySessionRole.Host || _authority.ActivePlayerCount < 2) return;
        string json = PartyNetworkJson.Serialize(snap);
        if (reliable) Rpc(MethodName.RpcS2C_MonsterStateReliable, json);
        else Rpc(MethodName.RpcS2C_MonsterState, json);
    }

    public void BroadcastHostByproductShare(ByproductShareEvent evt)
    {
        if (Role != PartySessionRole.Host || _authority.ActivePlayerCount < 2) return;
        Rpc(MethodName.RpcS2C_ByproductReward, PartyNetworkJson.Serialize(evt));
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _beacon.Poll(dt);

        if (Role == PartySessionRole.Host && _pendingRejectDisconnectPeerIds.Count > 0)
        {
            double now = Time.GetTicksMsec() / 1000.0;
            var toDrop = new List<int>();
            foreach (KeyValuePair<int, double> kv in _pendingRejectDisconnectPeerIds)
            {
                if (now >= kv.Value) toDrop.Add(kv.Key);
            }
            foreach (int pid in toDrop)
            {
                _pendingRejectDisconnectPeerIds.Remove(pid);
                _enetPeer?.DisconnectPeer(pid, force: false);
            }
        }

        if (Role == PartySessionRole.Offline || !IsHandshakeComplete || _manager?.Player == null) return;

        // 20Hz local player transform/facing/anim sync
        _playerSyncTimer += dt;
        if (_playerSyncTimer >= PlayerSyncIntervalSeconds)
        {
            _playerSyncTimer = 0.0f;
            SendLocalStateNow(reliable: false);
        }

        // 15Hz Host -> Guest authoritative boss & monster sync
        if (Role == PartySessionRole.Host && _authority.ActivePlayerCount >= 2)
        {
            _npcSyncTimer += dt;
            if (_npcSyncTimer >= NpcSyncIntervalSeconds)
            {
                _npcSyncTimer = 0.0f;
                BroadcastRegionNpcsPeriodic();
            }
        }
    }

    // =========================================================================
    // LAN BEACON & ENET CLIENT CONNECTION
    // =========================================================================
    private LanBeaconPacket BuildLanBeaconPacket()
    {
        return new LanBeaconPacket
        {
            InviteCode = _authority.InviteCode,
            WorldName = _manager?.Progress.WorldName ?? "프론테리스 자유 개척 월드",
            HostName = _manager?.Progress.HostPlayerName ?? LocalPlayerName,
            Port = GamePort,
            CurrentPlayers = _authority.ActivePlayerCount,
            MaxPlayers = _authority.MaxPartySize,
            WaystoneScope = _authority.WaystoneScope,
        };
    }

    private void OnLanRoomDiscovered(LanBeaconPacket pkt)
    {
        GD.Print($"[ENET-GUEST] Discovered LAN room code={pkt.InviteCode} host={pkt.ResolvedHostIp}:{pkt.Port} players={pkt.CurrentPlayers}/{pkt.MaxPlayers}");
        ConnectENetClient(pkt.ResolvedHostIp, pkt.Port, _pendingJoinInviteCode);
    }

    private void OnLanDiscoveryTimedOut(string code)
    {
        ConnectionStatusText = $"초대 코드 [{code}]의 호스트를 찾지 못했습니다 (LAN 탐색 시간 초과).";
        SessionStatusMessage?.Invoke(ConnectionStatusText);
        JoinRejected?.Invoke(ConnectionStatusText);
        SessionStateChanged?.Invoke();
    }

    private void ConnectENetClient(string hostIp, int port, string inviteCode)
    {
        var peer = new ENetMultiplayerPeer();
        Error err = peer.CreateClient(hostIp, port);
        if (err != Error.Ok)
        {
            ConnectionStatusText = $"ENet 접속 실패 ({err} — {hostIp}:{port})";
            SessionStatusMessage?.Invoke(ConnectionStatusText);
            JoinRejected?.Invoke(ConnectionStatusText);
            peer.Close();
            return;
        }

        _enetPeer = peer;
        Multiplayer.MultiplayerPeer = peer;
        Role = PartySessionRole.Guest;
        IsHandshakeComplete = false;
        ActiveInviteCode = inviteCode;
        GamePort = port;
        ConnectedHostEndpoint = $"{hostIp}:{port}";
        ConnectionStatusText = $"호스트({ConnectedHostEndpoint})에 연결 및 초대 코드 검증 중...";
        SessionStatusMessage?.Invoke(ConnectionStatusText);
        SessionStateChanged?.Invoke();
    }

    // =========================================================================
    // MULTIPLAYER API SIGNALS
    // =========================================================================
    private void HookMultiplayerSignals()
    {
        if (_signalsHooked || Multiplayer == null) return;
        Multiplayer.PeerConnected += OnPeerConnected;
        Multiplayer.PeerDisconnected += OnPeerDisconnected;
        Multiplayer.ConnectedToServer += OnConnectedToServer;
        Multiplayer.ConnectionFailed += OnConnectionFailed;
        Multiplayer.ServerDisconnected += OnServerDisconnected;
        _signalsHooked = true;
    }

    private void UnhookMultiplayerSignals()
    {
        if (!_signalsHooked || Multiplayer == null) return;
        Multiplayer.PeerConnected -= OnPeerConnected;
        Multiplayer.PeerDisconnected -= OnPeerDisconnected;
        Multiplayer.ConnectedToServer -= OnConnectedToServer;
        Multiplayer.ConnectionFailed -= OnConnectionFailed;
        Multiplayer.ServerDisconnected -= OnServerDisconnected;
        _signalsHooked = false;
    }

    private void OnPeerConnected(long peerId)
    {
        if (Role == PartySessionRole.Host)
        {
            GD.Print($"[ENET-HOST] Peer connected id={peerId}, awaiting invite-code handshake...");
        }
    }

    private void OnPeerDisconnected(long peerId)
    {
        if (Role != PartySessionRole.Host) return;
        int pid = (int)peerId;
        PartyMemberState? removed = _authority.RemoveMember(pid);
        RemoveRemoteAvatar(pid);
        if (removed != null)
        {
            GD.Print($"[ENET-HOST] Guest disconnected id={pid} name={removed.PlayerName} remaining={_authority.ActivePlayerCount}/{_authority.MaxPartySize}");
            _manager?.ShowToast($"파티원 '{removed.PlayerName}'님이 파티에서 퇴장했습니다 ({_authority.ActivePlayerCount}/{_authority.MaxPartySize}).", 3.0f);
            BroadcastMemberListToGuests();
            SessionStateChanged?.Invoke();
        }
    }

    private void OnConnectedToServer()
    {
        if (Role != PartySessionRole.Guest || _manager == null) return;
        var req = new HandshakeRequestPacket
        {
            InviteCode = _pendingJoinInviteCode,
            PlayerName = _pendingJoinPlayerName,
            ClassId = _manager.GetActiveClassId(),
            AdventurerRankCode = _manager.GetAdventurerRankCode(),
            RegionId = _manager.GetCurrentRegionId(),
        };
        GD.Print($"[ENET-GUEST] Connected to ENet server! Sending handshake code={req.InviteCode} name={req.PlayerName} class={req.ClassId}");
        RpcId(PartyRoomAuthority.HostPeerId, MethodName.RpcC2S_Handshake, PartyNetworkJson.Serialize(req));
    }

    private void OnConnectionFailed()
    {
        ConnectionStatusText = $"호스트({ConnectedHostEndpoint}) 연결에 실패했습니다.";
        StopSession(showToast: false);
        ConnectionStatusText = "호스트 연결 실패 — IP/포트 또는 방화벽을 확인해 주세요.";
        SessionStatusMessage?.Invoke(ConnectionStatusText);
        JoinRejected?.Invoke(ConnectionStatusText);
    }

    private void OnServerDisconnected()
    {
        if (Role != PartySessionRole.Guest) return;
        GD.Print("[ENET-GUEST] Host disconnected; safely returning to offline singleplayer.");
        StopSession(showToast: false);
        ConnectionStatusText = "호스트 방이 닫혀 오프라인 싱글플레이로 안전 복귀했습니다.";
        _manager?.ShowToast(ConnectionStatusText, 3.4f);
        SessionStatusMessage?.Invoke(ConnectionStatusText);
        SessionStateChanged?.Invoke();
    }

    // =========================================================================
    // [RPC] HANDSHAKE & MEMBER ROSTER SYNC
    // =========================================================================
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcC2S_Handshake(string requestJson)
    {
        if (Role != PartySessionRole.Host || _manager == null) return;
        int senderId = Multiplayer.GetRemoteSenderId();
        if (!PartyNetworkJson.TryDeserialize(requestJson, out HandshakeRequestPacket? req) || req == null)
        {
            RpcId(senderId, MethodName.RpcS2C_HandshakeRejected, "잘못된 핸드셰이크 요청입니다.");
            _pendingRejectDisconnectPeerIds[senderId] = Time.GetTicksMsec() / 1000.0 + 0.15;
            return;
        }

        UpdateLocalHostMemberInAuthority();
        JoinValidationResult res = _authority.ValidateAndAdmitJoin(senderId, req);
        if (!res.Accepted)
        {
            GD.Print($"[ENET-HOST] Rejected peer={senderId}: {res.RejectReason}");
            RpcId(senderId, MethodName.RpcS2C_HandshakeRejected, res.RejectReason);
            _pendingRejectDisconnectPeerIds[senderId] = Time.GetTicksMsec() / 1000.0 + 0.15;
            return;
        }

        // Spawn remote avatar for newly admitted guest on Host!
        PartyMemberState guestState = _authority.Members[senderId];
        UpsertRemoteAvatar(guestState);

        // Build authoritative HostWorldSnapshot (waystones + scope + party roster + boss kill counts)
        HostWorldSaveData saveSnap = _manager.Progress.CreateSnapshot();
        var worldSnap = new HostWorldSnapshot
        {
            WorldName = _manager.Progress.WorldName,
            HostPlayerName = _manager.Progress.HostPlayerName,
            InviteCode = _authority.InviteCode,
            WaystoneScope = _authority.WaystoneScope,
            MaxPartySize = _authority.MaxPartySize,
            Waystones = saveSnap.Waystones,
            Members = _authority.GetOrderedMembers(),
            BossDefeatCounts = saveSnap.BossDefeatCounts,
        };

        GD.Print($"[ENET-HOST] Accepted guest peer={senderId} name={guestState.PlayerName} class={guestState.ClassId} ({_authority.ActivePlayerCount}/{_authority.MaxPartySize})");
        RpcId(senderId, MethodName.RpcS2C_HandshakeAccepted, PartyNetworkJson.Serialize(worldSnap));
        BroadcastMemberListToGuests();
        BroadcastRegionNpcsImmediate();

        _manager.ShowToast($"'{guestState.PlayerName}' ({ENetPartySessionTransport.ResolveClassDisplayName(guestState.ClassId)})님이 파티에 합류했습니다 ({_authority.ActivePlayerCount}/{_authority.MaxPartySize})!", 3.2f);
        SessionStateChanged?.Invoke();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcS2C_HandshakeRejected(string reason)
    {
        if (Role != PartySessionRole.Guest) return;
        GD.Print($"[ENET-GUEST] Join rejected: {reason}");
        StopSession(showToast: false);
        ConnectionStatusText = $"접속 거부: {reason}";
        _manager?.ShowToast(ConnectionStatusText, 3.4f);
        SessionStatusMessage?.Invoke(ConnectionStatusText);
        JoinRejected?.Invoke(reason);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcS2C_HandshakeAccepted(string snapshotJson)
    {
        if (Role != PartySessionRole.Guest || _manager == null) return;
        if (!PartyNetworkJson.TryDeserialize(snapshotJson, out HostWorldSnapshot? snap) || snap == null) return;

        // Save Guest's own pre-join local world state in memory BEFORE overlaying Host's waystones (disk save untouched!)
        _guestPreJoinLocalBackup ??= _manager.Progress.CreateSnapshot();

        IsHandshakeComplete = true;
        ActiveInviteCode = snap.InviteCode;
        _guestSyncedWaystoneScope = snap.WaystoneScope;
        _guestSyncedHostWorldName = snap.WorldName;
        _guestSyncedHostPlayerName = snap.HostPlayerName;

        // Overlay Host's authoritative Waystones onto Guest runtime Progress (in-memory only!)
        _manager.Progress.SessionDefaultWaystoneScope = snap.WaystoneScope;
        foreach (SavedWaystoneDto w in snap.Waystones)
        {
            if (string.IsNullOrWhiteSpace(w.WaystoneId)) continue;
            _manager.Progress.Waystones[w.WaystoneId] = new WaystoneRecord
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

        ApplyGuestMemberList(snap.Members);
        _manager.RefreshSceneNetworkMode();

        ConnectionStatusText = $"'{snap.WorldName}' 파티 합류 완료! ({_guestMembers.Count}/{snap.MaxPartySize} · {WorldProgressState.GetWaystoneScopeLabel(snap.WaystoneScope)})";
        GD.Print($"[ENET-GUEST] Handshake accepted! world='{snap.WorldName}' members={_guestMembers.Count}/{snap.MaxPartySize} scope={snap.WaystoneScope}");
        _manager.ShowToast(ConnectionStatusText, 3.4f);
        SendLocalStateNow(reliable: true);
        SessionStatusMessage?.Invoke(ConnectionStatusText);
        SessionStateChanged?.Invoke();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcS2C_MemberListUpdated(string membersJson)
    {
        if (Role != PartySessionRole.Guest) return;
        if (!PartyNetworkJson.TryDeserialize(membersJson, out List<PartyMemberState>? list) || list == null) return;
        ApplyGuestMemberList(list);
        SessionStateChanged?.Invoke();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcS2C_WaystoneScopeChanged(int scopeInt)
    {
        if (Role != PartySessionRole.Guest || _manager == null) return;
        _guestSyncedWaystoneScope = (WaystoneUnlockScope)scopeInt;
        _manager.Progress.SessionDefaultWaystoneScope = _guestSyncedWaystoneScope;
        string lbl = WorldProgressState.GetWaystoneScopeLabel(_guestSyncedWaystoneScope);
        GD.Print($"[ENET-GUEST] Host switched WaystoneUnlockScope -> {_guestSyncedWaystoneScope}");
        _manager.ShowToast($"호스트가 전이석 개방 방식을 '{lbl}'(으)로 변경했습니다.", 2.6f);
        SessionStateChanged?.Invoke();
    }

    // =========================================================================
    // [RPC] 20HZ PLAYER POSITION / FACING / ANIM / CLASS / REGION SYNC
    // =========================================================================
    private void SendLocalStateNow(bool reliable)
    {
        if (_manager?.Player == null) return;
        string regId = _manager.GetCurrentRegionId();
        string clsId = _manager.GetActiveClassId();
        Vector3 pos = _manager.Player.GlobalPosition;
        bool facing = _manager.Player.IsFacingRight;
        string anim = _manager.Player.CurrentAnimName;
        string rank = _manager.GetAdventurerRankCode();

        if (Role == PartySessionRole.Host)
        {
            UpdateLocalHostMemberInAuthority();
            if (_authority.ActivePlayerCount >= 2)
            {
                if (reliable)
                {
                    Rpc(MethodName.RpcS2C_PlayerStateReliable, PartyRoomAuthority.HostPeerId, regId, clsId, pos.X, pos.Y, pos.Z, facing, anim, rank);
                }
                else
                {
                    Rpc(MethodName.RpcS2C_PlayerState, PartyRoomAuthority.HostPeerId, regId, clsId, pos.X, pos.Y, pos.Z, facing, anim, rank);
                }
            }
        }
        else if (Role == PartySessionRole.Guest)
        {
            if (reliable)
            {
                RpcId(PartyRoomAuthority.HostPeerId, MethodName.RpcC2S_PlayerStateReliable, regId, clsId, pos.X, pos.Y, pos.Z, facing, anim, rank);
            }
            else
            {
                RpcId(PartyRoomAuthority.HostPeerId, MethodName.RpcC2S_PlayerState, regId, clsId, pos.X, pos.Y, pos.Z, facing, anim, rank);
            }
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    private void RpcC2S_PlayerState(string regionId, string classId, float x, float y, float z, bool facingRight, string animName, string rankCode)
    {
        HandleGuestPlayerStateOnHost(Multiplayer.GetRemoteSenderId(), regionId, classId, x, y, z, facingRight, animName, rankCode, reliableRelay: false);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcC2S_PlayerStateReliable(string regionId, string classId, float x, float y, float z, bool facingRight, string animName, string rankCode)
    {
        HandleGuestPlayerStateOnHost(Multiplayer.GetRemoteSenderId(), regionId, classId, x, y, z, facingRight, animName, rankCode, reliableRelay: true);
    }

    private void HandleGuestPlayerStateOnHost(
        int senderId,
        string regionId,
        string classId,
        float x, float y, float z,
        bool facingRight,
        string animName,
        string rankCode,
        bool reliableRelay)
    {
        if (Role != PartySessionRole.Host || _manager == null) return;
        if (!_authority.Members.TryGetValue(senderId, out PartyMemberState? member)) return;

        bool metaChanged = !string.Equals(member.RegionId, regionId, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(member.ClassId, classId, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(member.AdventurerRankCode, rankCode, StringComparison.OrdinalIgnoreCase);

        member.RegionId = regionId;
        member.ClassId = classId;
        member.Position = new Vec3Dto(x, y, z);
        member.FacingRight = facingRight;
        member.AnimName = animName;
        member.AdventurerRankCode = rankCode;

        RemotePartyAvatar av = UpsertRemoteAvatar(member);
        av.ApplyNetworkTick(new Vector3(x, y, z), facingRight, animName, classId, regionId, rankCode, _manager.GetCurrentRegionId());

        // Relay to all other guests (excluding sender)
        foreach (int otherPeerId in _authority.Members.Keys)
        {
            if (otherPeerId == PartyRoomAuthority.HostPeerId || otherPeerId == senderId) continue;
            if (reliableRelay)
            {
                RpcId(otherPeerId, MethodName.RpcS2C_PlayerStateReliable, senderId, regionId, classId, x, y, z, facingRight, animName, rankCode);
            }
            else
            {
                RpcId(otherPeerId, MethodName.RpcS2C_PlayerState, senderId, regionId, classId, x, y, z, facingRight, animName, rankCode);
            }
        }

        if (metaChanged)
        {
            BroadcastMemberListToGuests();
            if (string.Equals(regionId, _manager.GetCurrentRegionId(), StringComparison.OrdinalIgnoreCase))
            {
                BroadcastRegionNpcsImmediate();
            }
            SessionStateChanged?.Invoke();
        }
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    private void RpcS2C_PlayerState(int peerId, string regionId, string classId, float x, float y, float z, bool facingRight, string animName, string rankCode)
    {
        HandleRemotePlayerStateOnGuest(peerId, regionId, classId, x, y, z, facingRight, animName, rankCode);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcS2C_PlayerStateReliable(int peerId, string regionId, string classId, float x, float y, float z, bool facingRight, string animName, string rankCode)
    {
        HandleRemotePlayerStateOnGuest(peerId, regionId, classId, x, y, z, facingRight, animName, rankCode);
    }

    private void HandleRemotePlayerStateOnGuest(int peerId, string regionId, string classId, float x, float y, float z, bool facingRight, string animName, string rankCode)
    {
        if (Role != PartySessionRole.Guest || _manager == null) return;
        if (peerId == LocalPeerId) return;

        if (!_guestMembers.TryGetValue(peerId, out PartyMemberState? member))
        {
            member = new PartyMemberState { PeerId = peerId, PlayerName = peerId == 1 ? _guestSyncedHostPlayerName : $"파티원 {peerId}", IsHost = peerId == 1 };
            _guestMembers[peerId] = member;
        }
        bool regChanged = !string.Equals(member.RegionId, regionId, StringComparison.OrdinalIgnoreCase);
        member.RegionId = regionId;
        member.ClassId = classId;
        member.Position = new Vec3Dto(x, y, z);
        member.FacingRight = facingRight;
        member.AnimName = animName;
        member.AdventurerRankCode = rankCode;

        RemotePartyAvatar av = UpsertRemoteAvatar(member);
        av.ApplyNetworkTick(new Vector3(x, y, z), facingRight, animName, classId, regionId, rankCode, _manager.GetCurrentRegionId());
        if (regChanged) SessionStateChanged?.Invoke();
    }

    // =========================================================================
    // [RPC] SKILL CAST VFX BROADCAST (VISUAL ONLY — NO DUPLICATE DAMAGE!)
    // =========================================================================
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcC2S_SkillCast(string eventJson)
    {
        if (Role != PartySessionRole.Host || _manager == null) return;
        int senderId = Multiplayer.GetRemoteSenderId();
        if (!PartyNetworkJson.TryDeserialize(eventJson, out SkillCastSyncEvent? evt) || evt == null) return;
        evt.CasterPeerId = senderId;

        PlayRemoteSkillCastLocally(evt);

        string relayJson = PartyNetworkJson.Serialize(evt);
        foreach (int peerId in _authority.Members.Keys)
        {
            if (peerId == PartyRoomAuthority.HostPeerId || peerId == senderId) continue;
            RpcId(peerId, MethodName.RpcS2C_SkillCast, relayJson);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcS2C_SkillCast(string eventJson)
    {
        if (Role != PartySessionRole.Guest || _manager == null) return;
        if (!PartyNetworkJson.TryDeserialize(eventJson, out SkillCastSyncEvent? evt) || evt == null) return;
        if (evt.CasterPeerId == LocalPeerId) return;
        PlayRemoteSkillCastLocally(evt);
    }

    private void PlayRemoteSkillCastLocally(SkillCastSyncEvent evt)
    {
        if (_manager == null) return;
        if (!string.Equals(evt.RegionId, _manager.GetCurrentRegionId(), StringComparison.OrdinalIgnoreCase)) return;
        SkillCastEventsReceived++;
        if (_remoteAvatars.TryGetValue(evt.CasterPeerId, out RemotePartyAvatar? av) && IsInstanceValid(av))
        {
            av.TriggerRemoteCastAnim(evt.CastKind, evt.FacingRight);
        }
        _manager.SkillCaster?.PlayRemoteSkillVfx(evt);
    }

    // =========================================================================
    // [RPC] HOST-AUTHORITATIVE BOSS / MONSTER DAMAGE, SYNC & 0G BYPRODUCT SHARING
    // =========================================================================
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcC2S_RequestDamageNpc(
        string regionId,
        bool isBoss,
        string targetKey,
        int damage,
        float fromX, float fromY, float fromZ,
        string accentHex,
        bool isStagger)
    {
        if (Role != PartySessionRole.Host || _manager == null) return;
        if (!string.Equals(regionId, _manager.GetCurrentRegionId(), StringComparison.OrdinalIgnoreCase)) return;

        Color accent = Color.FromHtml(string.IsNullOrWhiteSpace(accentHex) ? "FFE066" : accentHex);
        Vector3 hitFrom = new(fromX, fromY, fromZ);
        int clampedDmg = Math.Clamp(damage, 1, 9999);

        if (isBoss)
        {
            WorldBossUnit? boss = FindBossById(targetKey);
            if (boss != null && !boss.IsDefeated)
            {
                boss.TakeHit(clampedDmg, hitFrom, accent, isStagger);
            }
        }
        else
        {
            FieldMonsterUnit? mob = FindMonsterByKey(targetKey);
            if (mob != null && !mob.IsDefeated)
            {
                mob.TakeHit(clampedDmg, hitFrom, accent, isStagger);
            }
        }
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    private void RpcS2C_BossState(string snapJson) => ApplyBossSnapshotOnGuest(snapJson);

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcS2C_BossStateReliable(string snapJson) => ApplyBossSnapshotOnGuest(snapJson);

    private void ApplyBossSnapshotOnGuest(string snapJson)
    {
        if (Role != PartySessionRole.Guest || _manager == null) return;
        if (!PartyNetworkJson.TryDeserialize(snapJson, out BossSyncSnapshot? snap) || snap == null) return;
        if (!string.Equals(snap.RegionId, _manager.GetCurrentRegionId(), StringComparison.OrdinalIgnoreCase)) return;
        BossSnapshotsReceived++;
        WorldBossUnit? boss = FindBossById(snap.BossId);
        boss?.ApplyNetworkSnapshot(snap);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    private void RpcS2C_MonsterState(string snapJson) => ApplyMonsterSnapshotOnGuest(snapJson);

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcS2C_MonsterStateReliable(string snapJson) => ApplyMonsterSnapshotOnGuest(snapJson);

    private void ApplyMonsterSnapshotOnGuest(string snapJson)
    {
        if (Role != PartySessionRole.Guest || _manager == null) return;
        if (!PartyNetworkJson.TryDeserialize(snapJson, out MonsterSyncSnapshot? snap) || snap == null) return;
        if (!string.Equals(snap.RegionId, _manager.GetCurrentRegionId(), StringComparison.OrdinalIgnoreCase)) return;
        FieldMonsterUnit? mob = FindMonsterByKey(snap.MonsterKey);
        mob?.ApplyNetworkSnapshot(snap);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcS2C_ByproductReward(string rewardJson)
    {
        if (Role != PartySessionRole.Guest || _manager == null) return;
        if (!PartyNetworkJson.TryDeserialize(rewardJson, out ByproductShareEvent? evt) || evt == null) return;
        if (!string.Equals(evt.RegionId, _manager.GetCurrentRegionId(), StringComparison.OrdinalIgnoreCase)) return;

        // Strict 0G Co-op Byproduct Share: Guest receives byproducts & boss kill count with ZERO gold!
        string primaryName = WorldProgressState.GetResourceDisplayName(evt.PrimaryResourceId);
        string bonusTxt = !string.IsNullOrWhiteSpace(evt.SecondaryResourceId) && evt.SecondaryAmount > 0
            ? $"  ·  +{evt.SecondaryAmount} {WorldProgressState.GetResourceDisplayName(evt.SecondaryResourceId)}"
            : "";

        if (evt.IsBoss)
        {
            _manager.Progress.RecordBossDefeat(evt.BossId, evt.PrimaryResourceId, evt.SecondaryResourceId, evt.SecondaryAmount, out _);
            WorldBossUnit? boss = FindBossById(evt.BossId);
            boss?.SpawnSyncedByproductPopup($"+{evt.PrimaryAmount} {primaryName}{bonusTxt}");
            string firstTag = evt.IsFirstClear ? "파티 최초 토벌! " : "파티 토벌 완료! ";
            _manager.ShowToast($"{firstTag}{evt.EnemyDisplayName} — 부산물 획득: {primaryName} +{evt.PrimaryAmount}{bonusTxt}", 4.2f);
        }
        else
        {
            _manager.Progress.RecordMonsterByproductDrop(evt.PrimaryResourceId, evt.PrimaryAmount, evt.SecondaryResourceId, evt.SecondaryAmount);
            _manager.ShowToast($"파티 처치 {evt.EnemyDisplayName} — 부산물 획득: +{evt.PrimaryAmount} {primaryName}{bonusTxt}", 2.6f);
        }
        GD.Print($"[ENET-GUEST] Cooperative 0G byproduct received: enemy='{evt.EnemyDisplayName}' gold={_manager.Progress.Gold} primary={evt.PrimaryResourceId}x{evt.PrimaryAmount}");
    }

    // =========================================================================
    // [RPC] COOPERATIVE WAYSTONE UNLOCK (Personal vs Party AUTHORITY)
    // =========================================================================
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcC2S_RequestInstallWaystone(string waystoneId, string regionId, string displayName)
    {
        if (Role != PartySessionRole.Host || _manager == null) return;
        int senderId = Multiplayer.GetRemoteSenderId();

        if (!_authority.CanPeerInstallWaystone(senderId, out string rejectReason))
        {
            GD.Print($"[ENET-HOST] Denied Guest({senderId}) Waystone install ({waystoneId}): Personal scope active.");
            RpcId(senderId, MethodName.RpcS2C_WaystoneRejected, rejectReason);
            return;
        }

        string pioneerName = _authority.Members.TryGetValue(senderId, out PartyMemberState? m)
            ? m.PlayerName
            : $"파티원 {senderId}";
        WaystoneUnlockScope scope = _authority.WaystoneScope;

        if (!_manager.Progress.TryInstallWaystone(waystoneId, regionId, displayName, scope, pioneerName))
        {
            return;
        }

        // Apply full visual activation + 1.2s Uncharted Fog clearing on Host!
        WaystoneNode? wsNode = FindWaystoneById(waystoneId);
        wsNode?.ApplyVisualState(true, animateInstall: true);
        if (string.Equals(_manager.GetCurrentRegionId(), regionId, StringComparison.OrdinalIgnoreCase))
        {
            _manager.ClearUnchartedFogSmooth(1.2f);
        }
        _manager.MapOverlay?.RefreshView();
        _manager.AutoSaveHostWorld("party_waystone_install");
        _manager.ShowToast($"파티원 '{pioneerName}'님이 최초의 전이석을 개방했습니다 ({WorldProgressState.GetWaystoneScopeLabel(scope)})!", 3.8f);

        WaystoneRecord? rec = _manager.Progress.GetRegionWaystone(regionId);
        if (rec != null)
        {
            BroadcastHostWaystoneUnlocked(rec, senderId);
        }
        GD.Print($"[ENET-HOST] Approved Guest({senderId}) Party Waystone install: {waystoneId} pioneer='{pioneerName}'");
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcS2C_WaystoneRejected(string reason)
    {
        if (Role != PartySessionRole.Guest || _manager == null) return;
        WaystoneRejectionsReceived++;
        LastWaystoneRejectionMessage = reason;
        GD.Print($"[ENET-GUEST] Waystone install rejected: {reason}");
        _manager.ShowToast(reason, 3.6f);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcS2C_WaystoneUnlocked(string eventJson)
    {
        if (Role != PartySessionRole.Guest || _manager == null) return;
        if (!PartyNetworkJson.TryDeserialize(eventJson, out WaystoneSyncEvent? evt) || evt == null) return;

        _manager.Progress.TryInstallWaystone(evt.WaystoneId, evt.RegionId, evt.DisplayName, evt.Scope, evt.PioneerName);
        WaystoneNode? wsNode = FindWaystoneById(evt.WaystoneId);
        wsNode?.ApplyVisualState(true, animateInstall: true);
        if (string.Equals(_manager.GetCurrentRegionId(), evt.RegionId, StringComparison.OrdinalIgnoreCase))
        {
            _manager.ClearUnchartedFogSmooth(1.2f);
        }
        _manager.MapOverlay?.RefreshView();
        _manager.ShowToast(evt.Message, 3.8f);
        GD.Print($"[ENET-GUEST] Synced Waystone unlock! id={evt.WaystoneId} scope={evt.Scope} pioneer='{evt.PioneerName}' fog={_manager.IsRegionInUnchartedFog(evt.RegionId)}");
        WaystoneSynced?.Invoke(evt);
        SessionStateChanged?.Invoke();
    }

    // =========================================================================
    // INTERNAL HELPERS (AVATARS, ROSTER, NPC LOOKUP)
    // =========================================================================
    private void UpdateLocalHostMemberInAuthority()
    {
        if (_manager == null) return;
        if (!_authority.Members.TryGetValue(PartyRoomAuthority.HostPeerId, out PartyMemberState? host))
        {
            _authority.InitializeHostRoom(
                ActiveInviteCode,
                _manager.Progress.MaxPartySize,
                _manager.Progress.SessionDefaultWaystoneScope,
                _manager.Progress.HostPlayerName,
                _manager.GetActiveClassId(),
                _manager.GetCurrentRegionId(),
                _manager.GetAdventurerRankCode());
            host = _authority.Members[PartyRoomAuthority.HostPeerId];
        }

        host.PlayerName = _manager.Progress.HostPlayerName;
        host.ClassId = _manager.GetActiveClassId();
        host.RegionId = _manager.GetCurrentRegionId();
        host.AdventurerRankCode = _manager.GetAdventurerRankCode();
        if (_manager.Player != null)
        {
            Vector3 p = _manager.Player.GlobalPosition;
            host.Position = new Vec3Dto(p.X, p.Y, p.Z);
            host.FacingRight = _manager.Player.IsFacingRight;
            host.AnimName = _manager.Player.CurrentAnimName;
        }
    }

    private void BroadcastMemberListToGuests()
    {
        if (Role != PartySessionRole.Host || _authority.ActivePlayerCount < 2) return;
        string json = PartyNetworkJson.Serialize(_authority.GetOrderedMembers());
        Rpc(MethodName.RpcS2C_MemberListUpdated, json);
    }

    private void ApplyGuestMemberList(List<PartyMemberState> list)
    {
        if (_manager == null) return;
        string localRegion = _manager.GetCurrentRegionId();
        int myId = LocalPeerId;
        var liveRemoteIds = new HashSet<int>();
        _guestMembers.Clear();

        foreach (PartyMemberState m in list)
        {
            _guestMembers[m.PeerId] = m;
            if (m.PeerId != myId)
            {
                liveRemoteIds.Add(m.PeerId);
                RemotePartyAvatar av = UpsertRemoteAvatar(m);
                av.ApplyMemberMetadata(m, localRegion, snapPosition: false);
            }
        }

        var staleIds = new List<int>();
        foreach (int existingId in _remoteAvatars.Keys)
        {
            if (!liveRemoteIds.Contains(existingId)) staleIds.Add(existingId);
        }
        foreach (int sid in staleIds) RemoveRemoteAvatar(sid);
    }

    private RemotePartyAvatar UpsertRemoteAvatar(PartyMemberState member)
    {
        if (_remoteAvatars.TryGetValue(member.PeerId, out RemotePartyAvatar? existing) && IsInstanceValid(existing))
        {
            return existing;
        }

        var av = new RemotePartyAvatar { Name = $"RemoteAvatar_{member.PeerId}" };
        _avatarContainer?.AddChild(av);
        av.SetupMember(member, _manager?.GetCurrentRegionId() ?? WorldGraphData.RegionCapital, _manager?.HudVisible ?? true);
        _remoteAvatars[member.PeerId] = av;
        return av;
    }

    private void RemoveRemoteAvatar(int peerId)
    {
        if (_remoteAvatars.TryGetValue(peerId, out RemotePartyAvatar? av))
        {
            if (IsInstanceValid(av)) av.QueueFree();
            _remoteAvatars.Remove(peerId);
        }
    }

    private void ClearAllRemoteAvatars()
    {
        foreach (RemotePartyAvatar av in _remoteAvatars.Values)
        {
            if (IsInstanceValid(av)) av.QueueFree();
        }
        _remoteAvatars.Clear();
    }

    private void BroadcastRegionNpcsPeriodic()
    {
        if (_manager == null) return;
        string regId = _manager.GetCurrentRegionId();
        foreach (Node n in GetTree().GetNodesInGroup(WorldBossUnit.BossGroup))
        {
            if (n is WorldBossUnit boss && IsInstanceValid(boss))
            {
                BroadcastHostBossSnapshot(boss.BuildNetworkSnapshot(regId), reliable: false);
            }
        }
        foreach (Node n in GetTree().GetNodesInGroup(SkillTargetDummy.TargetGroup))
        {
            if (n is FieldMonsterUnit mob && IsInstanceValid(mob))
            {
                BroadcastHostMonsterSnapshot(mob.BuildNetworkSnapshot(regId), reliable: false);
            }
        }
    }

    private void BroadcastRegionNpcsImmediate()
    {
        if (_manager == null || _authority.ActivePlayerCount < 2) return;
        string regId = _manager.GetCurrentRegionId();
        foreach (Node n in GetTree().GetNodesInGroup(WorldBossUnit.BossGroup))
        {
            if (n is WorldBossUnit boss && IsInstanceValid(boss))
            {
                BroadcastHostBossSnapshot(boss.BuildNetworkSnapshot(regId), reliable: true);
            }
        }
        foreach (Node n in GetTree().GetNodesInGroup(SkillTargetDummy.TargetGroup))
        {
            if (n is FieldMonsterUnit mob && IsInstanceValid(mob))
            {
                BroadcastHostMonsterSnapshot(mob.BuildNetworkSnapshot(regId), reliable: true);
            }
        }
    }

    private WorldBossUnit? FindBossById(string bossId)
    {
        foreach (Node n in GetTree().GetNodesInGroup(WorldBossUnit.BossGroup))
        {
            if (n is WorldBossUnit b && IsInstanceValid(b) && string.Equals(b.BossId, bossId, StringComparison.OrdinalIgnoreCase))
            {
                return b;
            }
        }
        return null;
    }

    private FieldMonsterUnit? FindMonsterByKey(string key)
    {
        if (_manager?.ActiveMapRoot == null) return null;
        return FindMonsterRecursive(_manager.ActiveMapRoot, key);
    }

    private static FieldMonsterUnit? FindMonsterRecursive(Node root, string key)
    {
        if (root is FieldMonsterUnit m && (string.Equals(m.Name, key, StringComparison.OrdinalIgnoreCase) || string.Equals(m.MonsterId, key, StringComparison.OrdinalIgnoreCase)))
        {
            return m;
        }
        foreach (Node ch in root.GetChildren())
        {
            FieldMonsterUnit? found = FindMonsterRecursive(ch, key);
            if (found != null) return found;
        }
        return null;
    }

    private WaystoneNode? FindWaystoneById(string waystoneId)
    {
        foreach (Node n in GetTree().GetNodesInGroup("world_interactables"))
        {
            if (n is WaystoneNode ws && IsInstanceValid(ws) && string.Equals(ws.WaystoneId, waystoneId, StringComparison.OrdinalIgnoreCase))
            {
                return ws;
            }
        }
        return null;
    }
}
