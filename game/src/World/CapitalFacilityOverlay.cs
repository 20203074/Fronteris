#nullable enable
using System;
using System.Collections.Generic;
using Godot;

namespace Fronteris.World;

/// <summary>
/// Clean, lightweight 2.5D dark-fantasy overlay for CHAPTER 01 Capital Facilities:
/// - Merchant Shop (spend Gold on potions & starter gear)
/// - Blacksmith Forge (craft & auto-equip weapons/armor using Wood, Stone, Slime Gel & Hide)
/// Zero tutorial walls — opened purely when the player walks up and presses [F].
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
            OffsetLeft = -330.0f, OffsetTop = -215.0f, OffsetRight = 330.0f, OffsetBottom = 215.0f,
        };
        panel.AddThemeStyleboxOverride("panel", MakeStyle(new Color(0.07f, 0.08f, 0.13f, 0.96f), new Color(0.88f, 0.72f, 0.42f, 0.78f)));
        AddChild(panel);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 10);
        panel.AddChild(root);

        var header = new HBoxContainer();
        root.AddChild(header);

        _titleLabel = new Label { Text = "대장간 장비 제작", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _titleLabel.AddThemeFontOverride("font", _font);
        _titleLabel.AddThemeFontSizeOverride("font_size", 20);
        _titleLabel.AddThemeColorOverride("font_color", new Color(0.98f, 0.88f, 0.62f));
        header.AddChild(_titleLabel);

        var closeBtn = new Button { Text = " 닫기 [Esc] ", FocusMode = FocusModeEnum.None };
        closeBtn.AddThemeFontOverride("font", _font);
        closeBtn.AddThemeFontSizeOverride("font_size", 13);
        closeBtn.Pressed += () => SetOpen(false);
        header.AddChild(closeBtn);

        _statsLabel = new Label();
        _statsLabel.AddThemeFontOverride("font", _font);
        _statsLabel.AddThemeFontSizeOverride("font_size", 13);
        _statsLabel.AddThemeColorOverride("font_color", new Color(0.84f, 0.90f, 0.96f));
        root.AddChild(_statsLabel);

        _rowsBox = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        _rowsBox.AddThemeConstantOverride("separation", 8);
        root.AddChild(_rowsBox);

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
        _titleLabel.Text = isForge ? "⚒ 중앙 대도시 대장간 — 장비 단조" : "✦ 중앙 대도시 여행자 상점";
        _statsLabel.Text =
            $"골드 {_progress.Gold} G  |  물약 {_progress.Potions}개  |  목재 {_progress.Wood} · 석재 {_progress.Stone} · 젤 {_progress.SlimeGel} · 가죽 {_progress.Hide}\n" +
            $"장착 무기: {_progress.EquippedWeaponName} (+{_progress.EquippedAttackBonus} ATK)   ·   방어구: {_progress.EquippedArmorName} (+{_progress.EquippedDefenseBonus} DEF)";

        foreach (Node ch in _rowsBox.GetChildren()) ch.QueueFree();

        if (isForge)
        {
            foreach (CraftRecipeDef r in WorldProgressState.BlacksmithRecipes)
            {
                bool owned = _progress.OwnedEquipmentIds.Contains(r.Id);
                bool canCraft = _progress.CanCraftRecipe(r);
                string costStr = FormatRecipeCost(r);
                AddActionRow(
                    r.DisplayName,
                    $"{r.Description}   [{costStr}]",
                    owned ? "장착 중" : (canCraft ? "단조 제작" : "재료 부족"),
                    !owned && canCraft,
                    () =>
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
                bool canBuy = !owned && _progress.Gold >= item.GoldCost;
                AddActionRow(
                    item.DisplayName,
                    $"{item.Description}   [{item.GoldCost} G]",
                    owned ? "보유 중" : (canBuy ? "구매하기" : "골드 부족"),
                    canBuy,
                    () =>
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

    private void AddActionRow(string name, string desc, string btnText, bool enabled, Action onClick)
    {
        if (_rowsBox == null) return;
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", MakeStyle(new Color(0.11f, 0.12f, 0.18f, 0.94f), new Color(0.46f, 0.48f, 0.60f, 0.50f)));
        _rowsBox.AddChild(card);

        var hbox = new HBoxContainer();
        hbox.AddThemeConstantOverride("separation", 12);
        card.AddChild(hbox);

        var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        hbox.AddChild(info);

        var lblName = new Label { Text = name };
        lblName.AddThemeFontOverride("font", _font);
        lblName.AddThemeFontSizeOverride("font_size", 15);
        lblName.AddThemeColorOverride("font_color", new Color(0.98f, 0.93f, 0.78f));
        info.AddChild(lblName);

        var lblDesc = new Label { Text = desc };
        lblDesc.AddThemeFontOverride("font", _font);
        lblDesc.AddThemeFontSizeOverride("font_size", 12);
        lblDesc.AddThemeColorOverride("font_color", new Color(0.76f, 0.82f, 0.90f));
        info.AddChild(lblDesc);

        var btn = new Button
        {
            Text = $" {btnText} ",
            Disabled = !enabled,
            CustomMinimumSize = new Vector2(106.0f, 36.0f),
            FocusMode = FocusModeEnum.None,
        };
        btn.AddThemeFontOverride("font", _font);
        btn.AddThemeFontSizeOverride("font_size", 13);
        btn.Pressed += onClick;
        hbox.AddChild(btn);
    }

    private static string FormatRecipeCost(CraftRecipeDef r)
    {
        var parts = new List<string>();
        if (r.WoodCost > 0) parts.Add($"목재 {r.WoodCost}");
        if (r.StoneCost > 0) parts.Add($"석재 {r.StoneCost}");
        if (r.SlimeGelCost > 0) parts.Add($"슬라임 젤 {r.SlimeGelCost}");
        if (r.HideCost > 0) parts.Add($"가죽 {r.HideCost}");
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
            ContentMarginLeft = 12, ContentMarginTop = 10, ContentMarginRight = 12, ContentMarginBottom = 10,
        };
    }
}
