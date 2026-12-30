#nullable enable
using System;
using System.Collections.Generic;
using Godot;

namespace Fronteris.World;

/// <summary>
/// [P] Live ENet Personal Host World & Party Invite Session Panel:
///   - Offline mode: [호스트 방 열기 (ENet)] (port 24560, Personal/Party scope, 6-char invite code)
///     + [초대 코드로 파티 합류] (Nickname, 6-char code, optional IP:Port or auto LAN/local beacon discovery)
///   - Host mode: 6-char code + Copy/Regen, live 1/4~4/4 member roster (rank/class/region/role),
///     live Personal/Party Waystone scope toggle synced via RPC, [F5] Save / [F9] Reload, [호스트 방 닫기]
///   - Guest mode: Host World name/code/scope, live member roster, clear guest save-isolation notice, [파티 나가기]
/// </summary>
public partial class HostSessionOverlay : Control
{
    public event Action<bool>? OverlayVisibilityChanged;
    public event Action? ManualSaveRequested;
    public event Action? ManualLoadRequested;

    public bool IsOpen => Visible;
    public bool IsTextInputFocused =>
        (_nicknameInput?.HasFocus() == true)
        || (_joinCodeInput?.HasFocus() == true)
        || (_directAddrInput?.HasFocus() == true);

    private WorldProgressState? _progress;
    private IPartySessionTransport? _transport;
    private ENetPartySessionTransport? _enetTransport;
    private PartyNetworkManager? _net;
    private Font? _font;

    private Label? _worldHeaderLabel;
    private Label? _transportLabel;
    private Label? _inviteCodeLabel;
    private Button? _copyCodeBtn;
    private Button? _regenCodeBtn;
    private Button? _openHostRoomBtn;
    private Button? _closeHostRoomBtn;
    private Button? _leavePartyBtn;
    private HBoxContainer? _scopeRow;
    private Button? _scopePersonalBtn;
    private Button? _scopePartyBtn;

    private PanelContainer? _joinCard;
    private LineEdit? _nicknameInput;
    private LineEdit? _joinCodeInput;
    private LineEdit? _directAddrInput;
    private Button? _joinPartyBtn;

    private PanelContainer? _guestNoticeCard;
    private Label? _guestNoticeLabel;

    private VBoxContainer? _partySlotsBox;
    private Label? _worldSummaryLabel;
    private Label? _saveStatusLabel;
    private Button? _saveBtn;
    private Button? _loadBtn;
    private Label? _feedbackLabel;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;

        _font = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 600,
        };

        BuildLayout();
        Visible = false;
    }

    public void Initialize(
        WorldProgressState progress,
        IPartySessionTransport transport,
        ENetPartySessionTransport? enetTransport = null,
        PartyNetworkManager? net = null)
    {
        _progress = progress;
        _transport = transport;
        _enetTransport = enetTransport;
        _net = net;
        _progress.StateChanged += RefreshView;
        if (_net != null)
        {
            _net.SessionStateChanged += RefreshView;
            _net.SessionStatusMessage += HandleStatusMessage;
        }
        RefreshView();
    }

    public override void _ExitTree()
    {
        if (_progress != null) _progress.StateChanged -= RefreshView;
        if (_net != null)
        {
            _net.SessionStateChanged -= RefreshView;
            _net.SessionStatusMessage -= HandleStatusMessage;
        }
    }

    private void HandleStatusMessage(string msg)
    {
        if (_feedbackLabel != null) _feedbackLabel.Text = msg;
        RefreshView();
    }

    public void SetOpen(bool open)
    {
        if (Visible == open) return;
        Visible = open;
        if (open)
        {
            if (_feedbackLabel != null && _transport != null) _feedbackLabel.Text = _transport.ConnectionStatusText;
            RefreshView();
        }
        OverlayVisibilityChanged?.Invoke(open);
    }

    public void ToggleOpen() => SetOpen(!Visible);

    public void SetFeedback(string message)
    {
        if (_feedbackLabel != null) _feedbackLabel.Text = message;
        RefreshView();
    }

    public void SetJoinInputsForDemo(string nickname, string inviteCode, string directAddr = "")
    {
        if (_nicknameInput != null) _nicknameInput.Text = nickname;
        if (_joinCodeInput != null) _joinCodeInput.Text = inviteCode;
        if (_directAddrInput != null) _directAddrInput.Text = directAddr;
        RefreshView();
    }

    private void BuildLayout()
    {
        var dim = new ColorRect { Color = new Color(0.02f, 0.04f, 0.06f, 0.72f) };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        var panel = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorTop = 0.5f, AnchorRight = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -445.0f, OffsetTop = -318.0f, OffsetRight = 445.0f, OffsetBottom = 318.0f,
        };
        panel.AddThemeStyleboxOverride("panel", MakeStyle(new Color(0.06f, 0.09f, 0.12f, 0.97f), new Color(0.46f, 0.86f, 0.96f, 0.84f)));
        AddChild(panel);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 8);
        panel.AddChild(root);

        // Header
        var header = new HBoxContainer();
        root.AddChild(header);

        var title = new Label
        {
            Text = "◈ 개인 호스트 월드 · ENet 파티 멀티플레이  [P]",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        title.AddThemeFontOverride("font", _font);
        title.AddThemeFontSizeOverride("font_size", 19);
        title.AddThemeColorOverride("font_color", new Color(0.68f, 0.96f, 1.0f));
        header.AddChild(title);

        var closeBtn = new Button { Text = " 닫기 [Esc] ", FocusMode = FocusModeEnum.None };
        closeBtn.AddThemeFontOverride("font", _font);
        closeBtn.AddThemeFontSizeOverride("font_size", 12);
        closeBtn.Pressed += () => SetOpen(false);
        header.AddChild(closeBtn);

        _worldHeaderLabel = new Label();
        _worldHeaderLabel.AddThemeFontOverride("font", _font);
        _worldHeaderLabel.AddThemeFontSizeOverride("font_size", 13);
        _worldHeaderLabel.AddThemeColorOverride("font_color", new Color(0.98f, 0.90f, 0.66f));
        root.AddChild(_worldHeaderLabel);

        _transportLabel = new Label();
        _transportLabel.AddThemeFontOverride("font", _font);
        _transportLabel.AddThemeFontSizeOverride("font_size", 11);
        _transportLabel.AddThemeColorOverride("font_color", new Color(0.70f, 0.84f, 0.90f));
        root.AddChild(_transportLabel);

        // Host Room Card (Invite Code + Open/Close ENet Host Room + Leave Party)
        var codeCard = new PanelContainer();
        codeCard.AddThemeStyleboxOverride("panel", MakeStyle(new Color(0.09f, 0.13f, 0.17f, 0.96f), new Color(0.45f, 0.82f, 0.92f, 0.56f)));
        root.AddChild(codeCard);

        var codeRow = new HBoxContainer();
        codeRow.AddThemeConstantOverride("separation", 8);
        codeCard.AddChild(codeRow);

        _inviteCodeLabel = new Label
        {
            Text = "파티 초대 코드: FRN742",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _inviteCodeLabel.AddThemeFontOverride("font", _font);
        _inviteCodeLabel.AddThemeFontSizeOverride("font_size", 16);
        _inviteCodeLabel.AddThemeColorOverride("font_color", new Color(0.99f, 0.92f, 0.56f));
        codeRow.AddChild(_inviteCodeLabel);

        _copyCodeBtn = new Button { Text = " 코드 복사 ", FocusMode = FocusModeEnum.None };
        _copyCodeBtn.AddThemeFontOverride("font", _font);
        _copyCodeBtn.AddThemeFontSizeOverride("font_size", 12);
        _copyCodeBtn.Pressed += () =>
        {
            if (_transport == null) return;
            DisplayServer.ClipboardSet(_transport.InviteCode);
            SetFeedback($"초대 코드 '{_transport.InviteCode}' 클립보드에 복사됨!");
        };
        codeRow.AddChild(_copyCodeBtn);

        _regenCodeBtn = new Button { Text = " 새 코드 ", FocusMode = FocusModeEnum.None };
        _regenCodeBtn.AddThemeFontOverride("font", _font);
        _regenCodeBtn.AddThemeFontSizeOverride("font_size", 12);
        _regenCodeBtn.Pressed += () =>
        {
            if (_progress == null || _transport == null) return;
            string code = _transport.RegenerateInviteCode(_progress);
            SetFeedback($"새 파티 초대 코드 '{code}' 발급 완료!");
        };
        codeRow.AddChild(_regenCodeBtn);

        _openHostRoomBtn = new Button { Text = " ▶ 호스트 방 열기 (ENet :24560) ", FocusMode = FocusModeEnum.None };
        _openHostRoomBtn.AddThemeFontOverride("font", _font);
        _openHostRoomBtn.AddThemeFontSizeOverride("font_size", 12);
        _openHostRoomBtn.AddThemeStyleboxOverride("normal", MakeStyle(new Color(0.10f, 0.34f, 0.24f, 0.98f), new Color(0.46f, 0.98f, 0.72f, 0.96f)));
        _openHostRoomBtn.Pressed += () =>
        {
            if (_progress != null && _enetTransport != null)
            {
                _enetTransport.OpenENetHostRoom(_progress);
                RefreshView();
            }
        };
        codeRow.AddChild(_openHostRoomBtn);

        _closeHostRoomBtn = new Button { Text = " ■ 호스트 방 닫기 ", FocusMode = FocusModeEnum.None, Visible = false };
        _closeHostRoomBtn.AddThemeFontOverride("font", _font);
        _closeHostRoomBtn.AddThemeFontSizeOverride("font_size", 12);
        _closeHostRoomBtn.AddThemeStyleboxOverride("normal", MakeStyle(new Color(0.36f, 0.14f, 0.14f, 0.98f), new Color(0.98f, 0.48f, 0.44f, 0.95f)));
        _closeHostRoomBtn.Pressed += () => _enetTransport?.LeaveOrCloseRoom();
        codeRow.AddChild(_closeHostRoomBtn);

        _leavePartyBtn = new Button { Text = " ← 파티 나가기 ", FocusMode = FocusModeEnum.None, Visible = false };
        _leavePartyBtn.AddThemeFontOverride("font", _font);
        _leavePartyBtn.AddThemeFontSizeOverride("font_size", 12);
        _leavePartyBtn.AddThemeStyleboxOverride("normal", MakeStyle(new Color(0.34f, 0.16f, 0.14f, 0.98f), new Color(0.98f, 0.56f, 0.46f, 0.95f)));
        _leavePartyBtn.Pressed += () => _enetTransport?.LeaveOrCloseRoom();
        codeRow.AddChild(_leavePartyBtn);

        // Waystone Unlock Scope Toggle Row (Host / Offline only)
        _scopeRow = new HBoxContainer();
        _scopeRow.AddThemeConstantOverride("separation", 8);
        root.AddChild(_scopeRow);

        var scopeLbl = new Label { Text = "신규 전이석 개방 방식:", VerticalAlignment = VerticalAlignment.Center };
        scopeLbl.AddThemeFontOverride("font", _font);
        scopeLbl.AddThemeFontSizeOverride("font_size", 12);
        scopeLbl.AddThemeColorOverride("font_color", new Color(0.88f, 0.92f, 0.96f));
        _scopeRow.AddChild(scopeLbl);

        _scopePersonalBtn = new Button { Text = " 개인 개척 (호스트 전용) ", FocusMode = FocusModeEnum.None };
        _scopePersonalBtn.AddThemeFontOverride("font", _font);
        _scopePersonalBtn.AddThemeFontSizeOverride("font_size", 12);
        _scopePersonalBtn.Pressed += () =>
        {
            if (_progress != null && _transport != null)
            {
                _transport.SetWaystoneScope(_progress, WaystoneUnlockScope.Personal);
                SetFeedback("개방 방식 변경: 개인 개척 (호스트만 전이석 설치 가능)");
            }
        };
        _scopeRow.AddChild(_scopePersonalBtn);

        _scopePartyBtn = new Button { Text = " 파티 개척 (파티원 동시 개방) ", FocusMode = FocusModeEnum.None };
        _scopePartyBtn.AddThemeFontOverride("font", _font);
        _scopePartyBtn.AddThemeFontSizeOverride("font_size", 12);
        _scopePartyBtn.Pressed += () =>
        {
            if (_progress != null && _transport != null)
            {
                _transport.SetWaystoneScope(_progress, WaystoneUnlockScope.Party);
                SetFeedback("개방 방식 변경: 파티 개척 (파티원도 전이석 동시 개방 가능!)");
            }
        };
        _scopeRow.AddChild(_scopePartyBtn);

        // Guest Join Card (Visible in Offline mode!)
        _joinCard = new PanelContainer();
        _joinCard.AddThemeStyleboxOverride("panel", MakeStyle(new Color(0.08f, 0.11f, 0.16f, 0.96f), new Color(0.42f, 0.78f, 0.92f, 0.62f)));
        root.AddChild(_joinCard);

        var joinVbox = new VBoxContainer();
        joinVbox.AddThemeConstantOverride("separation", 6);
        _joinCard.AddChild(joinVbox);

        var joinTitle = new Label { Text = "✦ 초대 코드로 파티 합류 (LAN/로컬 자동 탐색 또는 직접 IP:포트)" };
        joinTitle.AddThemeFontOverride("font", _font);
        joinTitle.AddThemeFontSizeOverride("font_size", 13);
        joinTitle.AddThemeColorOverride("font_color", new Color(0.62f, 0.94f, 1.0f));
        joinVbox.AddChild(joinTitle);

        var joinRow = new HBoxContainer();
        joinRow.AddThemeConstantOverride("separation", 8);
        joinVbox.AddChild(joinRow);

        _nicknameInput = new LineEdit
        {
            Text = "아처 여행자",
            PlaceholderText = "닉네임",
            CustomMinimumSize = new Vector2(140.0f, 32.0f),
        };
        _nicknameInput.AddThemeFontOverride("font", _font);
        _nicknameInput.AddThemeFontSizeOverride("font_size", 12);
        joinRow.AddChild(_nicknameInput);

        _joinCodeInput = new LineEdit
        {
            PlaceholderText = "6자리 초대 코드 (예: FRN742)",
            MaxLength = 6,
            CustomMinimumSize = new Vector2(185.0f, 32.0f),
        };
        _joinCodeInput.AddThemeFontOverride("font", _font);
        _joinCodeInput.AddThemeFontSizeOverride("font_size", 12);
        joinRow.AddChild(_joinCodeInput);

        _directAddrInput = new LineEdit
        {
            PlaceholderText = "IP:포트 (비우면 자동 LAN 탐색)",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(210.0f, 32.0f),
        };
        _directAddrInput.AddThemeFontOverride("font", _font);
        _directAddrInput.AddThemeFontSizeOverride("font_size", 12);
        joinRow.AddChild(_directAddrInput);

        _joinPartyBtn = new Button
        {
            Text = " 파티 합류 ",
            CustomMinimumSize = new Vector2(104.0f, 32.0f),
            FocusMode = FocusModeEnum.None,
        };
        _joinPartyBtn.AddThemeFontOverride("font", _font);
        _joinPartyBtn.AddThemeFontSizeOverride("font_size", 12);
        _joinPartyBtn.AddThemeStyleboxOverride("normal", MakeStyle(new Color(0.11f, 0.28f, 0.40f, 0.98f), new Color(0.46f, 0.92f, 1.0f, 0.96f)));
        _joinPartyBtn.Pressed += () =>
        {
            if (_enetTransport == null) return;
            _enetTransport.JoinENetRoom(
                _joinCodeInput?.Text ?? string.Empty,
                _nicknameInput?.Text ?? "파티 여행자",
                _directAddrInput?.Text ?? string.Empty);
        };
        joinRow.AddChild(_joinPartyBtn);

        // Guest Isolation Notice Card (Visible ONLY in Guest mode!)
        _guestNoticeCard = new PanelContainer { Visible = false };
        _guestNoticeCard.AddThemeStyleboxOverride("panel", MakeStyle(new Color(0.10f, 0.14f, 0.18f, 0.96f), new Color(0.48f, 0.92f, 0.98f, 0.72f)));
        root.AddChild(_guestNoticeCard);

        _guestNoticeLabel = new Label
        {
            Text = "게스트 참가 중 — 호스트 월드에 개척 기록이 저장됩니다 (본인 로컬 세이브 보호됨)",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        _guestNoticeLabel.AddThemeFontOverride("font", _font);
        _guestNoticeLabel.AddThemeFontSizeOverride("font_size", 12);
        _guestNoticeLabel.AddThemeColorOverride("font_color", new Color(0.76f, 0.96f, 1.0f));
        _guestNoticeCard.AddChild(_guestNoticeLabel);

        // Party Slots (1/4 ~ 4/4) + Persistent World Summary side-by-side
        var bodyRow = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        bodyRow.AddThemeConstantOverride("separation", 10);
        root.AddChild(bodyRow);

        var partyPanel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        partyPanel.AddThemeStyleboxOverride("panel", MakeStyle(new Color(0.08f, 0.10f, 0.15f, 0.95f), new Color(0.42f, 0.50f, 0.62f, 0.55f)));
        bodyRow.AddChild(partyPanel);

        _partySlotsBox = new VBoxContainer();
        _partySlotsBox.AddThemeConstantOverride("separation", 6);
        partyPanel.AddChild(_partySlotsBox);

        var summaryPanel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        summaryPanel.AddThemeStyleboxOverride("panel", MakeStyle(new Color(0.08f, 0.11f, 0.12f, 0.95f), new Color(0.84f, 0.72f, 0.42f, 0.55f)));
        bodyRow.AddChild(summaryPanel);

        _worldSummaryLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _worldSummaryLabel.AddThemeFontOverride("font", _font);
        _worldSummaryLabel.AddThemeFontSizeOverride("font_size", 12);
        _worldSummaryLabel.AddThemeColorOverride("font_color", new Color(0.88f, 0.92f, 0.90f));
        summaryPanel.AddChild(_worldSummaryLabel);

        // Footer: Save Status + Manual Save [F5] / Reload [F9]
        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", 8);
        root.AddChild(footer);

        _saveStatusLabel = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center };
        _saveStatusLabel.AddThemeFontOverride("font", _font);
        _saveStatusLabel.AddThemeFontSizeOverride("font_size", 12);
        _saveStatusLabel.AddThemeColorOverride("font_color", new Color(0.76f, 0.88f, 0.80f));
        footer.AddChild(_saveStatusLabel);

        _saveBtn = new Button { Text = " 지금 저장 [F5] ", CustomMinimumSize = new Vector2(126.0f, 34.0f), FocusMode = FocusModeEnum.None };
        _saveBtn.AddThemeFontOverride("font", _font);
        _saveBtn.AddThemeFontSizeOverride("font_size", 12);
        _saveBtn.AddThemeStyleboxOverride("normal", MakeStyle(new Color(0.11f, 0.28f, 0.34f, 0.98f), new Color(0.46f, 0.94f, 1.0f, 0.95f)));
        _saveBtn.Pressed += () => ManualSaveRequested?.Invoke();
        footer.AddChild(_saveBtn);

        _loadBtn = new Button { Text = " 저장 불러오기 [F9] ", CustomMinimumSize = new Vector2(142.0f, 34.0f), FocusMode = FocusModeEnum.None };
        _loadBtn.AddThemeFontOverride("font", _font);
        _loadBtn.AddThemeFontSizeOverride("font_size", 12);
        _loadBtn.Pressed += () => ManualLoadRequested?.Invoke();
        footer.AddChild(_loadBtn);

        _feedbackLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _feedbackLabel.AddThemeFontOverride("font", _font);
        _feedbackLabel.AddThemeFontSizeOverride("font_size", 12);
        _feedbackLabel.AddThemeColorOverride("font_color", new Color(0.58f, 0.98f, 0.84f));
        root.AddChild(_feedbackLabel);
    }

    public void RefreshView()
    {
        if (_progress == null || _transport == null) return;

        PartySessionRole role = _transport.Role;
        bool isOffline = role == PartySessionRole.Offline;
        bool isHost = role == PartySessionRole.Host;
        bool isGuest = role == PartySessionRole.Guest;

        string worldName = isGuest && !string.IsNullOrWhiteSpace(_net?.GuestSyncedHostWorldName)
            ? _net!.GuestSyncedHostWorldName
            : _progress.WorldName;
        string hostName = isGuest && !string.IsNullOrWhiteSpace(_net?.GuestSyncedHostPlayerName)
            ? _net!.GuestSyncedHostPlayerName
            : _progress.HostPlayerName;

        if (_worldHeaderLabel != null)
        {
            string modeTag = isHost ? "[ENet 호스트]" : (isGuest ? "[ENet 게스트]" : "[오프라인 싱글]");
            _worldHeaderLabel.Text = $"{modeTag}  월드: {worldName}   |   호스트: {hostName}   |   인원 {_transport.ActivePlayerCount}/{_transport.MaxPartySize}";
        }
        if (_transportLabel != null)
        {
            _transportLabel.Text = isGuest
                ? $"연결 상태: {_transport.TransportLabel}   ·   개방 방식: {WorldProgressState.GetWaystoneScopeLabel(_transport.WaystoneScope)}"
                : $"연결 상태: {_transport.TransportLabel}   ·   저장 경로: user://saves/host_world_slot1.json";
        }
        if (_inviteCodeLabel != null)
        {
            _inviteCodeLabel.Text = $"파티 초대 코드:  {_transport.InviteCode}";
        }

        if (_openHostRoomBtn != null) _openHostRoomBtn.Visible = isOffline;
        if (_closeHostRoomBtn != null) _closeHostRoomBtn.Visible = isHost;
        if (_leavePartyBtn != null) _leavePartyBtn.Visible = isGuest;
        if (_regenCodeBtn != null) _regenCodeBtn.Visible = !isGuest;
        if (_scopeRow != null) _scopeRow.Visible = !isGuest;
        if (_joinCard != null) _joinCard.Visible = isOffline;
        if (_guestNoticeCard != null) _guestNoticeCard.Visible = isGuest;
        if (_saveBtn != null) _saveBtn.Visible = !isGuest;
        if (_loadBtn != null) _loadBtn.Visible = !isGuest;

        if (isGuest && _guestNoticeLabel != null)
        {
            _guestNoticeLabel.Text =
                $"✦ 게스트 참가 중 — 호스트 '{hostName}'의 월드({worldName})에 개척 기록이 저장됩니다. (본인 로컬 host_world_slot1.json 무오염 보호 중)";
        }

        bool isParty = _transport.WaystoneScope == WaystoneUnlockScope.Party;
        if (_scopePersonalBtn != null)
        {
            _scopePersonalBtn.AddThemeStyleboxOverride("normal", MakeStyle(
                !isParty ? new Color(0.14f, 0.30f, 0.22f, 0.98f) : new Color(0.10f, 0.12f, 0.16f, 0.92f),
                !isParty ? new Color(0.60f, 0.96f, 0.72f, 1.0f) : new Color(0.40f, 0.45f, 0.52f, 0.50f)));
        }
        if (_scopePartyBtn != null)
        {
            _scopePartyBtn.AddThemeStyleboxOverride("normal", MakeStyle(
                isParty ? new Color(0.11f, 0.28f, 0.38f, 0.98f) : new Color(0.10f, 0.12f, 0.16f, 0.92f),
                isParty ? new Color(0.48f, 0.94f, 1.0f, 1.0f) : new Color(0.40f, 0.45f, 0.52f, 0.50f)));
        }

        if (_partySlotsBox != null)
        {
            foreach (Node ch in _partySlotsBox.GetChildren()) ch.QueueFree();
            var hdr = new Label { Text = $"실시간 파티원 현황 ({_transport.ActivePlayerCount}/{_transport.MaxPartySize})" };
            hdr.AddThemeFontOverride("font", _font);
            hdr.AddThemeFontSizeOverride("font_size", 13);
            hdr.AddThemeColorOverride("font_color", new Color(0.96f, 0.88f, 0.62f));
            _partySlotsBox.AddChild(hdr);

            IReadOnlyList<PartyMemberSlot> slots = _transport.GetPartySlots(_progress);
            foreach (PartyMemberSlot slot in slots)
            {
                var lbl = new Label
                {
                    Text = slot.IsOccupied
                        ? $"● [{slot.SlotIndex}] {slot.PlayerName}\n    └ {slot.StatusText}"
                        : $"○ [{slot.SlotIndex}] {slot.PlayerName} — {slot.StatusText}",
                    AutowrapMode = TextServer.AutowrapMode.WordSmart,
                };
                lbl.AddThemeFontOverride("font", _font);
                lbl.AddThemeFontSizeOverride("font_size", 11);
                lbl.AddThemeColorOverride("font_color", slot.IsOccupied
                    ? (slot.IsHost ? new Color(1.0f, 0.92f, 0.62f) : new Color(0.62f, 0.98f, 0.84f))
                    : new Color(0.62f, 0.66f, 0.74f));
                _partySlotsBox.AddChild(lbl);
            }
        }

        if (_worldSummaryLabel != null)
        {
            int unlockedWs = 0;
            foreach (WaystoneRecord w in _progress.Waystones.Values) if (w.IsUnlocked) unlockedWs++;
            int completedQuests = 0;
            int totalDeliveries = 0;
            foreach (QuestDef q in QuestCatalog.All)
            {
                if (q.IsRepeatable) { totalDeliveries += _progress.GetRepeatableDeliveryCount(q.Id); continue; }
                if (_progress.GetQuestStatus(q.Id) == QuestStatus.Completed) completedQuests++;
            }
            int eastBoss = _progress.GetBossDefeatCount(QuestCatalog.BossEastTuskSovereignId);
            int northBoss = _progress.GetBossDefeatCount(QuestCatalog.BossNorthMossWardenId);

            _worldSummaryLabel.Text =
                $"[{(isGuest ? "동기화된 호스트 개척 현황" : "영구 월드 개척 기록")}]\n" +
                $"• {_progress.FormatRankProgressShort()} · {_progress.CurrentRankTitle}\n" +
                $"• 길드 혜택: 상점 -{_progress.ShopDiscountPercent}% 할인 · 의뢰 골드 +{_progress.QuestGoldBonusPercent}%\n" +
                $"• 개방된 전이석: {unlockedWs} / {_progress.Waystones.Count}개 ({WorldProgressState.GetWaystoneScopeLabel(_transport.WaystoneScope)})\n" +
                $"• 길드·NPC 의뢰: 완료 {completedQuests}건 · 부산물 납품 {totalDeliveries}회\n" +
                $"• 월드 보스 토벌: 뿔멧돼지 군주 {eastBoss}회 · 이끼 룬 수호자 {northBoss}회\n" +
                $"• 장착: {_progress.EquippedWeaponName} (+{_progress.EquippedAttackBonus} ATK) / {_progress.EquippedArmorName} (+{_progress.EquippedDefenseBonus} DEF)\n" +
                $"• 보유: {_progress.Gold}G · 젤 {_progress.SlimeGel} · 가죽 {_progress.Hide} · 뿔 {_progress.HornShard} · 엄니 {_progress.BossGoldenTusk} · 룬핵 {_progress.BossRuneCore}";
        }

        if (_saveStatusLabel != null)
        {
            if (isGuest)
            {
                _saveStatusLabel.Text = "로컬 세이브 격리 상태: 보호됨 (호스트 월드만 자동 저장)";
            }
            else
            {
                string ts = _progress.LastSavedAtUtc.HasValue
                    ? _progress.LastSavedAtUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")
                    : "아직 저장되지 않음";
                _saveStatusLabel.Text = $"마지막 호스트 저장: {ts}";
            }
        }
    }

    private static StyleBoxFlat MakeStyle(Color bg, Color border)
    {
        return new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomRight = 6, CornerRadiusBottomLeft = 6,
            ContentMarginLeft = 10, ContentMarginTop = 7, ContentMarginRight = 10, ContentMarginBottom = 7,
        };
    }
}
