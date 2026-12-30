#nullable enable
using System;
using System.Collections.Generic;
using Godot;

namespace Fronteris.World;

/// <summary>
/// Clean, lightweight 2.5D dark-fantasy overlay for Capital Facilities:
/// - Merchant Shop: real-time Adventurer Rank discount pricing (e.g. 50G -> 44G (-12%))
/// - Blacksmith Forge: rank-gated basic forging ([E]) & Boss rare-material forging ([D-])
/// Zero Lv/EXP text — driven 100% by the 18-tier Adventurer Rank & Byproduct Economy.
/// </summary>
public partial class CapitalFacilityOverlay : Control
{
    public event Action<bool>? OverlayVisibilityChanged;
    public event Action? EquipmentStatsChanged;

    public bool IsOpen => Visible;
    public CapitalFacilityKind ActiveKind { get; private set; } = CapitalFacilityKind.BlacksmithForge;

    private WorldProgressState? _progress;
    private Font? _font;
    private Label? _titleLabel;
    private Label? _statsLabel;
    private Label? _feedbackLabel;
    private VBoxContainer? _rowsBox;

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

    public void Open(CapitalFacilityKind kind)
    {
        ActiveKind = kind;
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
            OffsetLeft = -390.0f, OffsetTop = -265.0f, OffsetRight = 390.0f, OffsetBottom = 265.0f,
        };
        panel.AddThemeStyleboxOverride("panel", MakeStyle(new Color(0.07f, 0.08f, 0.13f, 0.96f), new Color(0.88f, 0.72f, 0.42f, 0.80f)));
        AddChild(panel);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 10);
        panel.AddChild(root);

        var header = new HBoxContainer();
        root.AddChild(header);

        _titleLabel = new Label { Text = "대장간 장비 제작", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _titleLabel.AddThemeFontOverride("font", _font);
        _titleLabel.AddThemeFontSizeOverride("font_size", 19);
        _titleLabel.AddThemeColorOverride("font_color", new Color(0.98f, 0.88f, 0.62f));
        header.AddChild(_titleLabel);

        var closeBtn = new Button { Text = " 닫기 [Esc] ", FocusMode = FocusModeEnum.None };
        closeBtn.AddThemeFontOverride("font", _font);
        closeBtn.AddThemeFontSizeOverride("font_size", 13);
        closeBtn.Pressed += () => SetOpen(false);
        header.AddChild(closeBtn);

        _statsLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _statsLabel.AddThemeFontOverride("font", _font);
        _statsLabel.AddThemeFontSizeOverride("font_size", 12);
        _statsLabel.AddThemeColorOverride("font_color", new Color(0.84f, 0.90f, 0.96f));
        root.AddChild(_statsLabel);

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        root.AddChild(scroll);

        _rowsBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rowsBox.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_rowsBox);

        _feedbackLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _feedbackLabel.AddThemeFontOverride("font", _font);
        _feedbackLabel.AddThemeFontSizeOverride("font_size", 13);
        _feedbackLabel.AddThemeColorOverride("font_color", new Color(0.68f, 0.96f, 0.76f));
        root.AddChild(_feedbackLabel);
    }

    public void RefreshRows()
    {
        if (_progress == null || _rowsBox == null || _titleLabel == null || _statsLabel == null) return;

        bool isForge = ActiveKind == CapitalFacilityKind.BlacksmithForge;
        int disc = _progress.ShopDiscountPercent;
        _titleLabel.Text = isForge
            ? $"⚒ 중앙 대도시 대장간 — 장비 단조 (기본 [E] · 보스 소재 [D-])"
            : (disc > 0
                ? $"✦ 중앙 대도시 여행자 상점 (모험가 등급 [{_progress.CurrentRankCode}] · -{disc}% 할인 적용)"
                : $"✦ 중앙 대도시 여행자 상점 (모험가 등급 [{_progress.CurrentRankCode}])");

        _statsLabel.Text =
            $"{_progress.FormatRankProgressShort()}  |  골드 {_progress.Gold}G · 물약 {_progress.Potions}개\n" +
            $"부산물/자재: 목재 {_progress.Wood} · 석재 {_progress.Stone} · 젤 {_progress.SlimeGel} · 가죽 {_progress.Hide} · 뿔 조각 {_progress.HornShard} · 황금 엄니 {_progress.BossGoldenTusk} · 룬 핵심 {_progress.BossRuneCore}\n" +
            $"장착: {_progress.EquippedWeaponName} (+{_progress.EquippedAttackBonus} ATK)  ·  {_progress.EquippedArmorName} (+{_progress.EquippedDefenseBonus} DEF)";

        foreach (Node ch in _rowsBox.GetChildren()) ch.QueueFree();

        if (isForge)
        {
            foreach (CraftRecipeDef r in WorldProgressState.BlacksmithRecipes)
            {
                bool rankOk = _progress.IsRecipeUnlockedByRank(r);
                int reqIdx = AdventurerRankCatalog.GetRequiredRankIndexForUnlock(r.RequiredRankUnlock);
                string reqCode = AdventurerRankCatalog.GetByIndex(reqIdx).Code;
                bool owned = _progress.OwnedEquipmentIds.Contains(r.Id);
                bool canCraft = _progress.CanCraftRecipe(r);
                string costStr = FormatRecipeCost(r);
                string tag = rankOk ? $"[{reqCode} 해금]" : $"[필요 등급: {reqCode}]";

                AddActionRow(
                    $"{r.DisplayName}  {tag}",
                    $"{r.Description}   [{costStr}]",
                    owned ? "장착 중" : (!rankOk ? $"잠금 ({reqCode})" : (canCraft ? "단조 제작" : "재료 부족")),
                    !owned && rankOk && canCraft,
                    lockedByRank: !rankOk,
                    onClick: () =>
                    {
                        if (_progress.TryCraftRecipe(r.Id, out string msg))
                        {
                            if (_feedbackLabel != null) _feedbackLabel.Text = msg;
                            EquipmentStatsChanged?.Invoke();
                            RefreshRows();
                        }
                        else if (_feedbackLabel != null)
                        {
                            _feedbackLabel.Text = msg;
                        }
                    });
            }
        }
        else
        {
            foreach (ShopItemDef item in WorldProgressState.CapitalShopCatalog)
            {
                bool owned = !item.IsConsumable && _progress.OwnedEquipmentIds.Contains(item.Id);
                int price = _progress.GetDiscountedShopPrice(item);
                bool canBuy = !owned && _progress.Gold >= price;
                string priceTag = disc > 0
                    ? $"{item.GoldCost}G → {price}G (-{disc}%)"
                    : $"{price}G";

                AddActionRow(
                    item.DisplayName,
                    $"{item.Description}   [{priceTag}]",
                    owned ? "보유 중" : (canBuy ? "구매하기" : "골드 부족"),
                    canBuy,
                    lockedByRank: false,
                    onClick: () =>
                    {
                        if (_progress.TryBuyShopItem(item.Id, out string msg))
                        {
                            if (_feedbackLabel != null) _feedbackLabel.Text = msg;
                            EquipmentStatsChanged?.Invoke();
                            RefreshRows();
                        }
                        else if (_feedbackLabel != null)
                        {
                            _feedbackLabel.Text = msg;
                        }
                    });
            }
        }
    }

    private void AddActionRow(string name, string desc, string btnText, bool enabled, bool lockedByRank, Action onClick)
    {
        if (_rowsBox == null) return;
        var card = new PanelContainer();
        Color bg = lockedByRank ? new Color(0.08f, 0.08f, 0.11f, 0.86f) : new Color(0.11f, 0.12f, 0.18f, 0.94f);
        Color border = lockedByRank ? new Color(0.36f, 0.38f, 0.44f, 0.48f) : new Color(0.46f, 0.48f, 0.60f, 0.54f);
        card.AddThemeStyleboxOverride("panel", MakeStyle(bg, border));
        _rowsBox.AddChild(card);

        var hbox = new HBoxContainer();
        hbox.AddThemeConstantOverride("separation", 12);
        card.AddChild(hbox);

        var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        hbox.AddChild(info);

        var lblName = new Label { Text = name };
        lblName.AddThemeFontOverride("font", _font);
        lblName.AddThemeFontSizeOverride("font_size", 14);
        lblName.AddThemeColorOverride("font_color", lockedByRank ? new Color(0.56f, 0.58f, 0.64f) : new Color(0.98f, 0.93f, 0.78f));
        info.AddChild(lblName);

        var lblDesc = new Label { Text = desc, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        lblDesc.AddThemeFontOverride("font", _font);
        lblDesc.AddThemeFontSizeOverride("font_size", 12);
        lblDesc.AddThemeColorOverride("font_color", lockedByRank ? new Color(0.54f, 0.56f, 0.62f) : new Color(0.76f, 0.82f, 0.90f));
        info.AddChild(lblDesc);

        var btn = new Button
        {
            Text = $" {btnText} ",
            Disabled = !enabled,
            CustomMinimumSize = new Vector2(114.0f, 36.0f),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            FocusMode = FocusModeEnum.None,
        };
        btn.AddThemeFontOverride("font", _font);
        btn.AddThemeFontSizeOverride("font_size", 12);
        if (enabled)
        {
            btn.AddThemeStyleboxOverride("normal", MakeStyle(new Color(0.12f, 0.28f, 0.24f, 0.98f), new Color(0.52f, 0.94f, 0.78f, 0.96f)));
            btn.AddThemeColorOverride("font_color", new Color(0.90f, 1.0f, 0.94f));
        }
        btn.Pressed += onClick;
        hbox.AddChild(btn);
    }

    private static string FormatRecipeCost(CraftRecipeDef r)
    {
        var parts = new List<string>();
        if (r.WoodCost > 0) parts.Add($"목재 {r.WoodCost}");
        if (r.StoneCost > 0) parts.Add($"석재 {r.StoneCost}");
        if (r.SlimeGelCost > 0) parts.Add($"슬라임 젤 {r.SlimeGelCost}");
        if (r.HideCost > 0) parts.Add($"야수 가죽 {r.HideCost}");
        if (!string.IsNullOrEmpty(r.SpecialResourceId) && r.SpecialResourceCost > 0)
        {
            parts.Add($"{WorldProgressState.GetResourceDisplayName(r.SpecialResourceId)} {r.SpecialResourceCost}");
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
            ContentMarginLeft = 12, ContentMarginTop = 9, ContentMarginRight = 12, ContentMarginBottom = 9,
        };
    }
}
