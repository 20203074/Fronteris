#nullable enable
using System.Collections.Generic;
using Godot;

namespace Fronteris.World;

/// <summary>
/// Slim right-middle mini quest tracker showing up to 3 active quests accepted by the player.
/// Hidden automatically when no quests are active, toggleable with [T], and synced with [H] HUD toggle.
/// </summary>
public partial class QuestTrackerHud : PanelContainer
{
    public bool UserTrackerEnabled { get; private set; } = true;

    private WorldProgressState? _progress;
    private Font? _font;
    private VBoxContainer? _vbox;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.CenterRight);
        OffsetLeft = -278.0f;
        OffsetTop = -92.0f;
        OffsetRight = -14.0f;
        OffsetBottom = 78.0f;

        _font = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 600,
        };

        AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.05f, 0.07f, 0.11f, 0.78f),
            BorderColor = new Color(0.86f, 0.72f, 0.42f, 0.52f),
            BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomRight = 6, CornerRadiusBottomLeft = 6,
            ContentMarginLeft = 10, ContentMarginTop = 8, ContentMarginRight = 10, ContentMarginBottom = 8,
        });

        _vbox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _vbox.AddThemeConstantOverride("separation", 6);
        AddChild(_vbox);

        Visible = false;
    }

    public void Initialize(WorldProgressState progress)
    {
        _progress = progress;
        _progress.StateChanged += Refresh;
        Refresh();
    }

    public override void _ExitTree()
    {
        if (_progress != null) _progress.StateChanged -= Refresh;
    }

    public void ToggleTracker()
    {
        UserTrackerEnabled = !UserTrackerEnabled;
        Refresh();
    }

    public void SetTrackerEnabled(bool enabled)
    {
        UserTrackerEnabled = enabled;
        Refresh();
    }

    public void Refresh()
    {
        if (_progress == null || _vbox == null) return;

        List<QuestDef> active = _progress.GetTrackedActiveQuests(3);
        if (!UserTrackerEnabled || active.Count == 0)
        {
            Visible = false;
            return;
        }

        Visible = true;
        foreach (Node ch in _vbox.GetChildren()) ch.QueueFree();

        var hdr = new Label
        {
            Text = "진행 중 의뢰  [T] 숨김",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        hdr.AddThemeFontOverride("font", _font);
        hdr.AddThemeFontSizeOverride("font_size", 11);
        hdr.AddThemeColorOverride("font_color", new Color(0.96f, 0.86f, 0.56f, 0.96f));
        _vbox.AddChild(hdr);

        foreach (QuestDef q in active)
        {
            QuestStatus st = _progress.GetQuestStatus(q.Id);
            string prog = _progress.GetQuestProgressText(q);
            string mark = st == QuestStatus.ReadyToTurnIn ? "◈ " : "• ";
            var itemLbl = new Label
            {
                Text = $"{mark}{q.Title}\n   {prog}",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            itemLbl.AddThemeFontOverride("font", _font);
            itemLbl.AddThemeFontSizeOverride("font_size", 11);
            itemLbl.AddThemeColorOverride("font_color", st == QuestStatus.ReadyToTurnIn
                ? new Color(0.52f, 0.96f, 1.0f, 1.0f)
                : new Color(0.88f, 0.91f, 0.95f, 0.94f));
            _vbox.AddChild(itemLbl);
        }
    }
}
