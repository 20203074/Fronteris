#nullable enable
using System;
using System.Collections.Generic;
using Godot;

namespace Fronteris.World;

/// <summary>
/// [P] Personal Host World & Party Invite Session Panel:
///   - Displays Host World Name, 6-char Party Invite Code (Copy / Regenerate),
///     Waystone Unlock Scope Toggle (Personal / Party), 4-slot Party Roster,
///     World Progression Summary (Waystones / Quests / Boss Defeats / Boss Gear),
///     and Manual Save [F5] / Reload [F9] with UTC/Local timestamp.
///   - Backed by IPartySessionTransport so ENet or Steam Relay can plug in later without UI changes.
/// </summary>
public partial class HostSessionOverlay : Control
{
    public event Action<bool>? OverlayVisibilityChanged;
    public event Action? ManualSaveRequested;
    public event Action? ManualLoadRequested;

    public bool IsOpen => Visible;

    private WorldProgressState? _progress;
    private IPartySessionTransport? _transport;
    private Font? _font;

    private Label? _worldHeaderLabel;
    private Label? _transportLabel;
    private Label? _inviteCodeLabel;
    private Label? _saveStatusLabel;
    private Label? _worldSummaryLabel;
    private Label? _feedbackLabel;
    private Button? _scopePersonalBtn;
    private Button? _scopePartyBtn;
    private VBoxContainer? _partySlotsBox;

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

    public void Initialize(WorldProgressState progress, IPartySessionTransport transport)
    {
        _progress = progress;
        _transport = transport;
        _progress.StateChanged += RefreshView;
        RefreshView();
    }

    public override void _ExitTree()
    {
        if (_progress != null) _progress.StateChanged -= RefreshView;
    }

    public void SetOpen(bool open)
    {
        if (Visible == open) return;
        Visible = open;
        if (open)
        {
            if (_feedbackLabel != null) _feedbackLabel.Text = "";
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

    private void BuildLayout()
    {
        var dim = new ColorRect { Color = new Color(0.02f, 0.04f, 0.06f, 0.72f) };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        var panel = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorTop = 0.5f, AnchorRight = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -395.0f, OffsetTop = -265.0f, OffsetRight = 395.0f, OffsetBottom = 265.0f,
        };
        panel.AddThemeStyleboxOverride("panel", MakeStyle(new Color(0.06f, 0.09f, 0.12f, 0.97f), new Color(0.46f, 0.86f, 0.96f, 0.80f)));
        AddChild(panel);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 10);
        panel.AddChild(root);

        // Header
        var header = new HBoxContainer();
        root.AddChild(header);

        var title = new Label
        {
            Text = "◈ 개인 호스트 월드 · 파티 세션  [P]",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        title.AddThemeFontOverride("font", _font);
        title.AddThemeFontSizeOverride("font_size", 20);
        title.AddThemeColorOverride("font_color", new Color(0.68f, 0.96f, 1.0f));
        header.AddChild(title);

        var closeBtn = new Button { Text = " 닫기 [Esc] ", FocusMode = FocusModeEnum.None };
        closeBtn.AddThemeFontOverride("font", _font);
        closeBtn.AddThemeFontSizeOverride("font_size", 13);
        closeBtn.Pressed += () => SetOpen(false);
        header.AddChild(closeBtn);

        _worldHeaderLabel = new Label();
        _worldHeaderLabel.AddThemeFontOverride("font", _font);
        _worldHeaderLabel.AddThemeFontSizeOverride("font_size", 14);
        _worldHeaderLabel.AddThemeColorOverride("font_color", new Color(0.98f, 0.90f, 0.66f));
        root.AddChild(_worldHeaderLabel);

        _transportLabel = new Label();
        _transportLabel.AddThemeFontOverride("font", _font);
        _transportLabel.AddThemeFontSizeOverride("font_size", 11);
        _transportLabel.AddThemeColorOverride("font_color", new Color(0.70f, 0.82f, 0.88f));
        root.AddChild(_transportLabel);

        // Invite Code & Waystone Scope Row
        var codeCard = new PanelContainer();
        codeCard.AddThemeStyleboxOverride("panel", MakeStyle(new Color(0.09f, 0.13f, 0.17f, 0.96f), new Color(0.45f, 0.82f, 0.92f, 0.52f)));
        root.AddChild(codeCard);

        var codeRow = new HBoxContainer();
        codeRow.AddThemeConstantOverride("separation", 10);
        codeCard.AddChild(codeRow);

        _inviteCodeLabel = new Label
        {
            Text = "파티 초대 코드: FRN742",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _inviteCodeLabel.AddThemeFontOverride("font", _font);
        _inviteCodeLabel.AddThemeFontSizeOverride("font_size", 17);
        _inviteCodeLabel.AddThemeColorOverride("font_color", new Color(0.99f, 0.92f, 0.56f));
        codeRow.AddChild(_inviteCodeLabel);

        var copyBtn = new Button { Text = " 코드 복사 ", FocusMode = FocusModeEnum.None };
        copyBtn.AddThemeFontOverride("font", _font);
        copyBtn.AddThemeFontSizeOverride("font_size", 12);
        copyBtn.Pressed += () =>
        {
            if (_progress == null) return;
            DisplayServer.ClipboardSet(_progress.HostInviteCode);
            SetFeedback($"초대 코드 '{_progress.HostInviteCode}' 클립보드에 복사됨!");
        };
        codeRow.AddChild(copyBtn);

        var regenBtn = new Button { Text = " 새 코드 발급 ", FocusMode = FocusModeEnum.None };
        regenBtn.AddThemeFontOverride("font", _font);
        regenBtn.AddThemeFontSizeOverride("font_size", 12);
        regenBtn.Pressed += () =>
        {
            if (_progress == null || _transport == null) return;
            string code = _transport.RegenerateInviteCode(_progress);
            SetFeedback($"새 파티 초대 코드 '{code}' 발급 완료!");
        };
        codeRow.AddChild(regenBtn);

        // Waystone Unlock Scope Toggle Row (Personal / Party)
        var scopeRow = new HBoxContainer();
        scopeRow.AddThemeConstantOverride("separation", 8);
        root.AddChild(scopeRow);

        var scopeLbl = new Label { Text = "신규 전이석 개방 방식:", VerticalAlignment = VerticalAlignment.Center };
        scopeLbl.AddThemeFontOverride("font", _font);
        scopeLbl.AddThemeFontSizeOverride("font_size", 13);
        scopeLbl.AddThemeColorOverride("font_color", new Color(0.88f, 0.92f, 0.96f));
        scopeRow.AddChild(scopeLbl);

        _scopePersonalBtn = new Button { Text = " 개인 개척 (호스트) ", FocusMode = FocusModeEnum.None };
        _scopePersonalBtn.AddThemeFontOverride("font", _font);
        _scopePersonalBtn.AddThemeFontSizeOverride("font_size", 12);
        _scopePersonalBtn.Pressed += () =>
        {
            if (_progress != null && _transport != null)
            {
                _transport.SetWaystoneScope(_progress, WaystoneUnlockScope.Personal);
                SetFeedback("개방 방식 변경: 개인 개척");
            }
        };
        scopeRow.AddChild(_scopePersonalBtn);

        _scopePartyBtn = new Button { Text = " 파티 개척 (파티원 공유) ", FocusMode = FocusModeEnum.None };
        _scopePartyBtn.AddThemeFontOverride("font", _font);
        _scopePartyBtn.AddThemeFontSizeOverride("font_size", 12);
        _scopePartyBtn.Pressed += () =>
        {
            if (_progress != null && _transport != null)
            {
                _transport.SetWaystoneScope(_progress, WaystoneUnlockScope.Party);
                SetFeedback("개방 방식 변경: 파티 개척 (초대 파티원 공유)");
            }
        };
        scopeRow.AddChild(_scopePartyBtn);

        // Party Slots (1/4) + Persistent World Summary side-by-side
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

        var saveBtn = new Button { Text = " 지금 저장 [F5] ", CustomMinimumSize = new Vector2(126.0f, 36.0f), FocusMode = FocusModeEnum.None };
        saveBtn.AddThemeFontOverride("font", _font);
        saveBtn.AddThemeFontSizeOverride("font_size", 13);
        saveBtn.AddThemeStyleboxOverride("normal", MakeStyle(new Color(0.11f, 0.28f, 0.34f, 0.98f), new Color(0.46f, 0.94f, 1.0f, 0.95f)));
        saveBtn.Pressed += () => ManualSaveRequested?.Invoke();
        footer.AddChild(saveBtn);

        var loadBtn = new Button { Text = " 저장 불러오기 [F9] ", CustomMinimumSize = new Vector2(142.0f, 36.0f), FocusMode = FocusModeEnum.None };
        loadBtn.AddThemeFontOverride("font", _font);
        loadBtn.AddThemeFontSizeOverride("font_size", 13);
        loadBtn.Pressed += () => ManualLoadRequested?.Invoke();
        footer.AddChild(loadBtn);

        _feedbackLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _feedbackLabel.AddThemeFontOverride("font", _font);
        _feedbackLabel.AddThemeFontSizeOverride("font_size", 12);
        _feedbackLabel.AddThemeColorOverride("font_color", new Color(0.58f, 0.98f, 0.84f));
        root.AddChild(_feedbackLabel);
    }

    public void RefreshView()
    {
        if (_progress == null || _transport == null) return;

        if (_worldHeaderLabel != null)
        {
            _worldHeaderLabel.Text = $"호스트 월드: {_progress.WorldName}   |   호스트: {_progress.HostPlayerName}   |   인원 1/{_progress.MaxPartySize}";
        }
        if (_transportLabel != null)
        {
            _transportLabel.Text = $"세션 백엔드: {_transport.TransportLabel}   ·   저장 경로: user://saves/host_world_slot1.json (원자적 JSON)";
        }
        if (_inviteCodeLabel != null)
        {
            _inviteCodeLabel.Text = $"파티 초대 코드:  {_progress.HostInviteCode}";
        }

        bool isParty = _progress.SessionDefaultWaystoneScope == WaystoneUnlockScope.Party;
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
            var hdr = new Label { Text = $"파티 슬롯 (1/{_progress.MaxPartySize})" };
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
                        ? $"● [{slot.SlotIndex}] {slot.PlayerName} — {slot.StatusText}"
                        : $"○ [{slot.SlotIndex}] {slot.PlayerName} — {slot.StatusText}",
                };
                lbl.AddThemeFontOverride("font", _font);
                lbl.AddThemeFontSizeOverride("font_size", 12);
                lbl.AddThemeColorOverride("font_color", slot.IsOccupied
                    ? new Color(0.62f, 0.98f, 0.80f)
                    : new Color(0.64f, 0.68f, 0.76f));
                _partySlotsBox.AddChild(lbl);
            }
        }

        if (_worldSummaryLabel != null)
        {
            int unlockedWs = 0;
            foreach (WaystoneRecord w in _progress.Waystones.Values) if (w.IsUnlocked) unlockedWs++;
            int completedQuests = 0;
            int activeQuests = 0;
            int totalDeliveries = 0;
            foreach (QuestDef q in QuestCatalog.All)
            {
                if (q.IsRepeatable)
                {
                    totalDeliveries += _progress.GetRepeatableDeliveryCount(q.Id);
                    continue;
                }
                QuestStatus st = _progress.GetQuestStatus(q.Id);
                if (st == QuestStatus.Completed) completedQuests++;
                else if (st == QuestStatus.Active || st == QuestStatus.ReadyToTurnIn) activeQuests++;
            }
            int eastBoss = _progress.GetBossDefeatCount(QuestCatalog.BossEastTuskSovereignId);
            int northBoss = _progress.GetBossDefeatCount(QuestCatalog.BossNorthMossWardenId);

            _worldSummaryLabel.Text =
                $"[영구 월드 개척 기록]\n" +
                $"• {_progress.FormatRankProgressShort()} · {_progress.CurrentRankTitle}\n" +
                $"• 길드 혜택: 상점 -{_progress.ShopDiscountPercent}% 할인 · 의뢰 골드 +{_progress.QuestGoldBonusPercent}%\n" +
                $"• 개방된 전이석: {unlockedWs} / {_progress.Waystones.Count}개\n" +
                $"• 길드·NPC 의뢰: 완료 {completedQuests}건 · 부산물 납품 {totalDeliveries}회\n" +
                $"• 월드 보스 토벌: 뿔멧돼지 군주 {eastBoss}회 · 이끼 룬 수호자 {northBoss}회\n" +
                $"• 장착: {_progress.EquippedWeaponName} (+{_progress.EquippedAttackBonus} ATK) / {_progress.EquippedArmorName} (+{_progress.EquippedDefenseBonus} DEF)\n" +
                $"• 보유: {_progress.Gold}G · 젤 {_progress.SlimeGel} · 가죽 {_progress.Hide} · 뿔 {_progress.HornShard} · 엄니 {_progress.BossGoldenTusk} · 룬핵 {_progress.BossRuneCore}";
        }

        if (_saveStatusLabel != null)
        {
            string ts = _progress.LastSavedAtUtc.HasValue
                ? _progress.LastSavedAtUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")
                : "아직 저장되지 않음";
            _saveStatusLabel.Text = $"마지막 저장: {ts}";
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
            ContentMarginLeft = 10, ContentMarginTop = 8, ContentMarginRight = 10, ContentMarginBottom = 8,
        };
    }
}
