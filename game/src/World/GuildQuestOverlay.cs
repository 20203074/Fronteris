#nullable enable
using System;
using System.Collections.Generic;
using Godot;

namespace Fronteris.World;

/// <summary>
/// Clean 2.5D dark-fantasy overlay for Adventurer's Guild Request Board & Direct NPC Short Story Quests:
///   - Top Adventurer Rank Banner ([E- ~ S+]) + Guild Contribution Progress Bar + Active Perks (Shop Discount & Gold Bonus)
///   - Repeatable Guild Byproduct Deliveries (instant turn-in -> Gold + Contribution)
///   - Rank-Gated Guild Bounties & NPC Short Quests (locked higher-rank contracts clearly display required rank!)
/// </summary>
public partial class GuildQuestOverlay : Control
{
    public event Action<bool>? OverlayVisibilityChanged;
    public event Action<string>? QuestCompleted;
    public event Action? OpenHostSessionRequested;
    public event Action? OpenBlacksmithRequested;

    public bool IsOpen => Visible;
    public bool IsBoardMode { get; private set; } = true;
    public string ActiveNpcId { get; private set; } = string.Empty;

    private WorldProgressState? _progress;
    private Font? _font;
    private Label? _titleLabel;
    private Label? _rankHeaderLabel;
    private Label? _perksLabel;
    private ColorRect? _contribBarFill;
    private Label? _subtitleLabel;
    private Label? _feedbackLabel;
    private VBoxContainer? _rowsBox;
    private HBoxContainer? _footerBox;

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

    public void Initialize(WorldProgressState progress)
    {
        _progress = progress;
        _progress.StateChanged += RefreshRows;
    }

    public override void _ExitTree()
    {
        if (_progress != null) _progress.StateChanged -= RefreshRows;
    }

    public void OpenGuildBoard()
    {
        IsBoardMode = true;
        ActiveNpcId = string.Empty;
        Visible = true;
        if (_feedbackLabel != null) _feedbackLabel.Text = "";
        RefreshRows();
        OverlayVisibilityChanged?.Invoke(true);
    }

    public void OpenNpcQuest(string npcId)
    {
        IsBoardMode = false;
        ActiveNpcId = npcId;
        Visible = true;
        if (_feedbackLabel != null) _feedbackLabel.Text = "";
        RefreshRows();
        OverlayVisibilityChanged?.Invoke(true);
    }

    public void SetOpen(bool open)
    {
        if (Visible == open) return;
        Visible = open;
        if (open) RefreshRows();
        OverlayVisibilityChanged?.Invoke(open);
    }

    private void BuildLayout()
    {
        var dim = new ColorRect { Color = new Color(0.03f, 0.04f, 0.07f, 0.68f) };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        var panel = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorTop = 0.5f, AnchorRight = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -495.0f, OffsetTop = -322.0f, OffsetRight = 285.0f, OffsetBottom = 322.0f,
        };
        panel.AddThemeStyleboxOverride("panel", MakeStyle(new Color(0.07f, 0.08f, 0.12f, 0.97f), new Color(0.90f, 0.74f, 0.40f, 0.84f)));
        AddChild(panel);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 6);
        panel.AddChild(root);

        var header = new HBoxContainer();
        root.AddChild(header);

        _titleLabel = new Label { Text = "모험가 길드 의뢰 게시판", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _titleLabel.AddThemeFontOverride("font", _font);
        _titleLabel.AddThemeFontSizeOverride("font_size", 19);
        _titleLabel.AddThemeColorOverride("font_color", new Color(0.99f, 0.89f, 0.62f));
        header.AddChild(_titleLabel);

        var closeBtn = new Button { Text = " 닫기 [Esc] ", FocusMode = FocusModeEnum.None };
        closeBtn.AddThemeFontOverride("font", _font);
        closeBtn.AddThemeFontSizeOverride("font_size", 13);
        closeBtn.Pressed += () => SetOpen(false);
        header.AddChild(closeBtn);

        // Adventurer Rank & Guild Contribution Progress Card (E- ~ S+)
        var rankCard = new PanelContainer();
        rankCard.AddThemeStyleboxOverride("panel", MakeStyle(new Color(0.09f, 0.12f, 0.17f, 0.96f), new Color(0.94f, 0.78f, 0.42f, 0.70f)));
        root.AddChild(rankCard);

        var rankVbox = new VBoxContainer();
        rankVbox.AddThemeConstantOverride("separation", 5);
        rankCard.AddChild(rankVbox);

        var rankTop = new HBoxContainer();
        rankVbox.AddChild(rankTop);

        _rankHeaderLabel = new Label { Text = "모험가 등급 [E-] · 견습 여행자", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rankHeaderLabel.AddThemeFontOverride("font", _font);
        _rankHeaderLabel.AddThemeFontSizeOverride("font_size", 14);
        _rankHeaderLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.90f, 0.56f));
        rankTop.AddChild(_rankHeaderLabel);

        _perksLabel = new Label { HorizontalAlignment = HorizontalAlignment.Right };
        _perksLabel.AddThemeFontOverride("font", _font);
        _perksLabel.AddThemeFontSizeOverride("font_size", 12);
        _perksLabel.AddThemeColorOverride("font_color", new Color(0.56f, 0.94f, 0.98f));
        rankTop.AddChild(_perksLabel);

        var barBg = new ColorRect
        {
            CustomMinimumSize = new Vector2(720.0f, 9.0f),
            Color = new Color(0.14f, 0.15f, 0.22f, 0.95f),
        };
        rankVbox.AddChild(barBg);

        _contribBarFill = new ColorRect
        {
            Color = new Color(0.94f, 0.76f, 0.30f, 1.0f),
            Size = new Vector2(0.0f, 9.0f),
        };
        barBg.AddChild(_contribBarFill);

        _subtitleLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _subtitleLabel.AddThemeFontOverride("font", _font);
        _subtitleLabel.AddThemeFontSizeOverride("font_size", 12);
        _subtitleLabel.AddThemeColorOverride("font_color", new Color(0.78f, 0.86f, 0.92f));
        root.AddChild(_subtitleLabel);

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        root.AddChild(scroll);

        _rowsBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rowsBox.AddThemeConstantOverride("separation", 7);
        scroll.AddChild(_rowsBox);

        _feedbackLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _feedbackLabel.AddThemeFontOverride("font", _font);
        _feedbackLabel.AddThemeFontSizeOverride("font_size", 13);
        _feedbackLabel.AddThemeColorOverride("font_color", new Color(0.64f, 0.96f, 0.82f));
        root.AddChild(_feedbackLabel);

        _footerBox = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        _footerBox.AddThemeConstantOverride("separation", 8);
        root.AddChild(_footerBox);
    }

    public void RefreshRows()
    {
        if (_progress == null || _rowsBox == null || _titleLabel == null || _subtitleLabel == null || _footerBox == null) return;

        UpdateRankBanner();

        foreach (Node ch in _rowsBox.GetChildren()) ch.QueueFree();
        foreach (Node ch in _footerBox.GetChildren()) ch.QueueFree();

        List<QuestDef> quests;
        if (IsBoardMode)
        {
            _titleLabel.Text = "⚔ 중앙 대도시 모험가 길드 — 의뢰 · 부산물 납품 게시판";
            _subtitleLabel.Text =
                $"보유 골드 {_progress.Gold}G  |  부산물: 슬라임 젤 {_progress.SlimeGel} · 야수 가죽 {_progress.Hide} · 뿔 조각 {_progress.HornShard} · 목재 {_progress.Wood} · 석재 {_progress.Stone}";
            quests = QuestCatalog.GetBoardQuests();
        }
        else
        {
            quests = QuestCatalog.GetNpcQuests(ActiveNpcId);
            string npcTitle = quests.Count > 0 ? quests[0].GiverDisplayName : "모험가 동료";
            _titleLabel.Text = $"✦ {npcTitle}";
            _subtitleLabel.Text = ActiveNpcId == QuestCatalog.NpcGuildRinaId
                ? "“몬스터에게서 얻은 부산물을 게시판에 납품해 모험가 등급을 올려 보세요! 파티 호스트 설정도 바로 열 수 있어요.”"
                : (ActiveNpcId == QuestCatalog.NpcBlacksmithBramId
                    ? "“[E] 등급부터 기본 장비 단조가 열리고, [D-] 등급부터 월드 보스 희귀 소재 장비도 벼릴 수 있네!”"
                    : "“동부 개척지 너머엔 아직 지도에 없는 땅이 널려 있네. 몸 조심하게.”");

            if (ActiveNpcId == QuestCatalog.NpcGuildRinaId)
            {
                var sessionBtn = new Button { Text = " ◈ 호스트 월드 · 파티 세션 열기 [P] ", FocusMode = FocusModeEnum.None };
                sessionBtn.AddThemeFontOverride("font", _font);
                sessionBtn.AddThemeFontSizeOverride("font_size", 12);
                sessionBtn.Pressed += () =>
                {
                    SetOpen(false);
                    OpenHostSessionRequested?.Invoke();
                };
                _footerBox.AddChild(sessionBtn);
            }
            else if (ActiveNpcId == QuestCatalog.NpcBlacksmithBramId)
            {
                var forgeBtn = new Button { Text = " ⚒ 대장간 장비 단조 열기 ", FocusMode = FocusModeEnum.None };
                forgeBtn.AddThemeFontOverride("font", _font);
                forgeBtn.AddThemeFontSizeOverride("font_size", 12);
                forgeBtn.Pressed += () =>
                {
                    SetOpen(false);
                    OpenBlacksmithRequested?.Invoke();
                };
                _footerBox.AddChild(forgeBtn);
            }
        }

        foreach (QuestDef q in quests)
        {
            AddQuestCard(q);
        }
        // Extra bottom breathing room inside scroll container so 2-line wrapped bottom cards never clip!
        _rowsBox.AddChild(new Control { CustomMinimumSize = new Vector2(0.0f, 16.0f) });
    }

    private void UpdateRankBanner()
    {
        if (_progress == null || _rankHeaderLabel == null || _perksLabel == null || _contribBarFill == null) return;

        AdventurerRankDef cur = _progress.CurrentRank;
        AdventurerRankDef? next = AdventurerRankCatalog.GetNextRank(_progress.CurrentRankIndex);
        string progTxt = next != null
            ? $"기여도 {_progress.Contribution} / {next.RequiredContribution} (다음: [{next.Code}])"
            : $"기여도 {_progress.Contribution} (최고 등급 달성)";

        _rankHeaderLabel.Text = $"모험가 등급 [{cur.Code}] · {cur.Title}   |   {progTxt}";
        _perksLabel.Text = $"혜택: 상점 -{cur.ShopDiscountPercent}% 할인 · 의뢰 골드 +{cur.QuestGoldBonusPercent}%";

        float ratio = 1.0f;
        if (next != null)
        {
            int span = Math.Max(1, next.RequiredContribution - cur.RequiredContribution);
            ratio = Mathf.Clamp((_progress.Contribution - cur.RequiredContribution) / (float)span, 0.0f, 1.0f);
        }
        float bw = _contribBarFill.GetParent<Control>()?.Size.X ?? 720.0f;
        if (bw < 100.0f) bw = 720.0f;
        _contribBarFill.Size = new Vector2(bw * ratio, 9.0f);
    }

    private void AddQuestCard(QuestDef q)
    {
        if (_rowsBox == null || _progress == null) return;

        bool rankUnlocked = _progress.IsQuestUnlockedByRank(q);
        string reqRankCode = AdventurerRankCatalog.GetByIndex(q.RequiredRankIndex).Code;
        QuestStatus status = _progress.GetQuestStatus(q.Id);
        string progText = _progress.GetQuestProgressText(q);
        string rewardText = FormatReward(q, _progress);

        Color borderCol;
        Color bgCol;
        if (!rankUnlocked)
        {
            borderCol = new Color(0.36f, 0.38f, 0.44f, 0.52f);
            bgCol = new Color(0.08f, 0.08f, 0.11f, 0.86f);
        }
        else if (status == QuestStatus.ReadyToTurnIn)
        {
            borderCol = new Color(0.45f, 0.94f, 1.0f, 0.95f);
            bgCol = new Color(0.10f, 0.15f, 0.20f, 0.96f);
        }
        else if (status == QuestStatus.Active)
        {
            borderCol = new Color(0.92f, 0.78f, 0.42f, 0.78f);
            bgCol = new Color(0.11f, 0.12f, 0.17f, 0.95f);
        }
        else if (status == QuestStatus.Completed)
        {
            borderCol = new Color(0.40f, 0.62f, 0.48f, 0.55f);
            bgCol = new Color(0.08f, 0.11f, 0.10f, 0.88f);
        }
        else
        {
            borderCol = new Color(0.58f, 0.54f, 0.46f, 0.68f);
            bgCol = new Color(0.11f, 0.12f, 0.17f, 0.95f);
        }

        var card = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0.0f, 92.0f),
        };
        card.AddThemeStyleboxOverride("panel", MakeCardStyle(bgCol, borderCol));
        _rowsBox.AddChild(card);

        var hbox = new HBoxContainer();
        hbox.AddThemeConstantOverride("separation", 10);
        card.AddChild(hbox);

        var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        info.AddThemeConstantOverride("separation", 3);
        hbox.AddChild(info);

        string badge = !rankUnlocked
            ? $"  [필요 등급: {reqRankCode}]"
            : (q.IsRepeatable
                ? (status == QuestStatus.ReadyToTurnIn ? " [납품 가능!]" : " [상시 납품]")
                : status switch
                {
                    QuestStatus.ReadyToTurnIn => " [보고 가능!]",
                    QuestStatus.Active => " [진행 중]",
                    QuestStatus.Completed => " [완료]",
                    _ => "",
                });

        var title = new Label { Text = $"[{reqRankCode}] {q.TagLabel} {q.Title}{badge}" };
        title.AddThemeFontOverride("font", _font);
        title.AddThemeFontSizeOverride("font_size", 14);
        title.AddThemeColorOverride("font_color", !rankUnlocked
            ? new Color(0.56f, 0.58f, 0.64f)
            : (status == QuestStatus.ReadyToTurnIn ? new Color(0.56f, 0.96f, 1.0f) : new Color(0.99f, 0.92f, 0.70f)));
        info.AddChild(title);

        string quote = status == QuestStatus.Completed && !q.IsRepeatable
            ? $"“{q.CompletionDialogue}”"
            : $"“{q.StoryPitch}”";
        var pitch = new Label { Text = quote, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        pitch.AddThemeFontOverride("font", _font);
        pitch.AddThemeFontSizeOverride("font_size", 11);
        pitch.AddThemeColorOverride("font_color", !rankUnlocked
            ? new Color(0.54f, 0.56f, 0.62f, 0.85f)
            : new Color(0.86f, 0.88f, 0.92f, 0.96f));
        info.AddChild(pitch);

        var meta = new Label
        {
            Text = $"목표: {q.ObjectiveSummary} ({progText})   |   보상: {rewardText}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        meta.AddThemeFontOverride("font", _font);
        meta.AddThemeFontSizeOverride("font_size", 11);
        meta.AddThemeColorOverride("font_color", !rankUnlocked
            ? new Color(0.62f, 0.54f, 0.48f)
            : new Color(0.76f, 0.88f, 0.74f));
        info.AddChild(meta);

        string btnLabel;
        bool btnEnabled;
        if (!rankUnlocked) { btnLabel = $"잠금 ({reqRankCode})"; btnEnabled = false; }
        else if (q.IsRepeatable)
        {
            btnLabel = status == QuestStatus.ReadyToTurnIn ? "납품하기" : "부산물 부족";
            btnEnabled = status == QuestStatus.ReadyToTurnIn;
        }
        else if (status == QuestStatus.Available) { btnLabel = "의뢰 수주"; btnEnabled = true; }
        else if (status == QuestStatus.ReadyToTurnIn) { btnLabel = "완료 보고"; btnEnabled = true; }
        else if (status == QuestStatus.Active) { btnLabel = "진행 중"; btnEnabled = false; }
        else { btnLabel = "완료됨"; btnEnabled = false; }

        var actionBtn = new Button
        {
            Text = $" {btnLabel} ",
            Disabled = !btnEnabled,
            CustomMinimumSize = new Vector2(108.0f, 38.0f),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            FocusMode = FocusModeEnum.None,
        };
        actionBtn.AddThemeFontOverride("font", _font);
        actionBtn.AddThemeFontSizeOverride("font_size", 12);
        if (btnEnabled && status == QuestStatus.ReadyToTurnIn)
        {
            actionBtn.AddThemeStyleboxOverride("normal", MakeStyle(new Color(0.10f, 0.30f, 0.38f, 0.98f), new Color(0.46f, 0.95f, 1.0f, 1.0f)));
            actionBtn.AddThemeColorOverride("font_color", new Color(0.90f, 1.0f, 1.0f));
        }
        actionBtn.Pressed += () =>
        {
            if (_progress == null) return;
            if (q.IsRepeatable || status == QuestStatus.ReadyToTurnIn)
            {
                if (_progress.TryCompleteQuest(q.Id, out string msg, out _))
                {
                    if (_feedbackLabel != null) _feedbackLabel.Text = $"{msg} — “{q.CompletionDialogue}”";
                    QuestCompleted?.Invoke(q.Id);
                }
                else if (_feedbackLabel != null)
                {
                    _feedbackLabel.Text = msg;
                }
            }
            else if (status == QuestStatus.Available)
            {
                if (_progress.TryAcceptQuest(q.Id, out string msg) && _feedbackLabel != null)
                {
                    _feedbackLabel.Text = msg;
                }
            }
            RefreshRows();
        };
        hbox.AddChild(actionBtn);
    }

    private static string FormatReward(QuestDef q, WorldProgressState progress)
    {
        var parts = new List<string>();
        if (q.RewardGold > 0)
        {
            int boosted = progress.GetBoostedQuestGold(q);
            parts.Add(boosted > q.RewardGold
                ? $"{q.RewardGold}G→{boosted}G (+{progress.QuestGoldBonusPercent}%)"
                : $"{q.RewardGold}G");
        }
        if (q.RewardContribution > 0) parts.Add($"기여도 +{q.RewardContribution}");
        if (q.RewardPotions > 0) parts.Add($"물약 {q.RewardPotions}개");
        if (!string.IsNullOrEmpty(q.RewardResourceId) && q.RewardResourceAmount > 0)
        {
            parts.Add($"{WorldProgressState.GetResourceDisplayName(q.RewardResourceId)} {q.RewardResourceAmount}");
        }
        return string.Join(" · ", parts);
    }

    private static StyleBoxFlat MakeStyle(Color bg, Color border)
    {
        return new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomRight = 6, CornerRadiusBottomLeft = 6,
            ContentMarginLeft = 11, ContentMarginTop = 8, ContentMarginRight = 11, ContentMarginBottom = 8,
        };
    }

    private static StyleBoxFlat MakeCardStyle(Color bg, Color border)
    {
        return new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomRight = 6, CornerRadiusBottomLeft = 6,
            ContentMarginLeft = 11, ContentMarginTop = 8, ContentMarginRight = 11, ContentMarginBottom = 12,
        };
    }
}
