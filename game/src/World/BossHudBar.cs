#nullable enable
using Godot;

namespace Fronteris.World;

/// <summary>
/// Clean top-center Regional World Boss HUD bar displaying Boss Name, Title, Crimson HP Bar,
/// and Amber Break Gauge (flashes bright gold during 2.5s Break Stagger CC).
/// Automatically fades in when engaging a regional world boss and hides when out of range or defeated.
/// </summary>
public partial class BossHudBar : PanelContainer
{
    private Font? _font;
    private Label? _nameLabel;
    private Label? _hpTextLabel;
    private Label? _breakTextLabel;
    private ColorRect? _hpFill;
    private ColorRect? _breakFill;
    private float _barWidth = 496.0f;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.CenterTop);
        OffsetLeft = -268.0f;
        OffsetTop = 58.0f;
        OffsetRight = 268.0f;
        OffsetBottom = 142.0f;

        _font = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 700,
        };

        AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.05f, 0.09f, 0.88f),
            BorderColor = new Color(0.92f, 0.72f, 0.36f, 0.84f),
            BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
            CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomRight = 6, CornerRadiusBottomLeft = 6,
            ContentMarginLeft = 14, ContentMarginTop = 8, ContentMarginRight = 14, ContentMarginBottom = 8,
        });

        var vbox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        vbox.AddThemeConstantOverride("separation", 5);
        AddChild(vbox);

        var topRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        vbox.AddChild(topRow);

        _nameLabel = new Label
        {
            Text = "월드 보스",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _nameLabel.AddThemeFontOverride("font", _font);
        _nameLabel.AddThemeFontSizeOverride("font_size", 15);
        _nameLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.92f, 0.68f, 1.0f));
        topRow.AddChild(_nameLabel);

        _hpTextLabel = new Label
        {
            Text = "1200 / 1200",
            HorizontalAlignment = HorizontalAlignment.Right,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _hpTextLabel.AddThemeFontOverride("font", _font);
        _hpTextLabel.AddThemeFontSizeOverride("font_size", 13);
        _hpTextLabel.AddThemeColorOverride("font_color", new Color(0.98f, 0.82f, 0.78f, 1.0f));
        topRow.AddChild(_hpTextLabel);

        // Crimson HP Bar
        var hpBg = new ColorRect
        {
            CustomMinimumSize = new Vector2(_barWidth, 14.0f),
            Color = new Color(0.14f, 0.08f, 0.10f, 0.96f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        vbox.AddChild(hpBg);

        _hpFill = new ColorRect
        {
            Color = new Color(0.84f, 0.20f, 0.22f, 1.0f),
            Size = new Vector2(_barWidth, 14.0f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        hpBg.AddChild(_hpFill);

        // Break Gauge Row
        var breakRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        breakRow.AddThemeConstantOverride("separation", 8);
        vbox.AddChild(breakRow);

        var breakBg = new ColorRect
        {
            CustomMinimumSize = new Vector2(340.0f, 9.0f),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            Color = new Color(0.14f, 0.12f, 0.18f, 0.95f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        breakRow.AddChild(breakBg);

        _breakFill = new ColorRect
        {
            Color = new Color(0.96f, 0.74f, 0.24f, 1.0f),
            Size = new Vector2(0.0f, 9.0f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        breakBg.AddChild(_breakFill);

        _breakTextLabel = new Label
        {
            Text = "BREAK 0%",
            CustomMinimumSize = new Vector2(142.0f, 0.0f),
            HorizontalAlignment = HorizontalAlignment.Right,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _breakTextLabel.AddThemeFontOverride("font", _font);
        _breakTextLabel.AddThemeFontSizeOverride("font_size", 11);
        _breakTextLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.86f, 0.44f, 1.0f));
        breakRow.AddChild(_breakTextLabel);

        Visible = false;
    }

    public void UpdateFromBoss(WorldBossUnit? boss)
    {
        if (boss == null || !IsInstanceValid(boss) || boss.IsDefeated)
        {
            Visible = false;
            return;
        }

        Visible = true;
        if (_nameLabel != null)
        {
            _nameLabel.Text = $"{boss.DisplayName}  ·  Lv.{boss.BossLevel} 월드 보스 ({boss.TitleTag})";
        }

        float hpRatio = boss.MaxHp > 0 ? Mathf.Clamp(boss.CurrentHp / (float)boss.MaxHp, 0.0f, 1.0f) : 0.0f;
        if (_hpFill != null)
        {
            float parentW = _hpFill.GetParent<Control>()?.Size.X ?? _barWidth;
            if (parentW < 40.0f) parentW = _barWidth;
            _hpFill.Size = new Vector2(parentW * hpRatio, 14.0f);
            _hpFill.Color = boss.IsBroken
                ? new Color(0.98f, 0.46f, 0.22f, 1.0f)
                : new Color(0.84f, 0.20f, 0.22f, 1.0f);
        }
        if (_hpTextLabel != null)
        {
            _hpTextLabel.Text = $"{boss.CurrentHp} / {boss.MaxHp}";
        }

        float breakRatio = boss.IsBroken
            ? Mathf.Clamp(boss.BreakRemainingSeconds / WorldBossUnit.BreakDurationSeconds, 0.0f, 1.0f)
            : (boss.MaxBreakGauge > 0.01f ? Mathf.Clamp(boss.CurrentBreakGauge / boss.MaxBreakGauge, 0.0f, 1.0f) : 0.0f);

        if (_breakFill != null)
        {
            float bw = _breakFill.GetParent<Control>()?.Size.X ?? 340.0f;
            if (bw < 40.0f) bw = 340.0f;
            _breakFill.Size = new Vector2(bw * breakRatio, 9.0f);
            _breakFill.Color = boss.IsBroken
                ? new Color(0.46f, 0.96f, 1.0f, 1.0f)
                : new Color(0.96f, 0.74f, 0.24f, 1.0f);
        }
        if (_breakTextLabel != null)
        {
            _breakTextLabel.Text = boss.IsBroken
                ? $"BREAK! {boss.BreakRemainingSeconds:F1}s (피해 1.5x)"
                : $"BREAK {Mathf.RoundToInt(breakRatio * 100.0f)}%";
            _breakTextLabel.AddThemeColorOverride("font_color", boss.IsBroken
                ? new Color(0.54f, 0.98f, 1.0f, 1.0f)
                : new Color(1.0f, 0.86f, 0.44f, 1.0f));
        }
    }
}
