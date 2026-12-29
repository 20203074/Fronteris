#nullable enable
using System;
using System.Collections.Generic;
using Godot;

namespace Fronteris.World;

/// <summary>
/// [M] Player Exploration Atlas Overlay:
/// Displays the semi-open 8-region (+ starting glade) world graph, visited vs unexplored states,
/// per-region player footprints (built structures, lit campfires, landmarks, unlocked routes),
/// and clickable personal bookmark pin toggling. Mutually exclusive with [K] SkillTreeOverlay.
/// </summary>
public partial class WorldMapOverlay : Control
{
    public event Action<bool>? OverlayVisibilityChanged;

    public bool IsOpen => Visible;

    private WorldGraphData? _graph;
    private WorldProgressState? _progress;
    private string _selectedRegionId = WorldGraphData.RegionPlains;
    private Font? _uiFont;
    private Control? _graphCanvas;
    private Label? _detailTitle;
    private Label? _detailBody;
    private Button? _bookmarkButton;
    private readonly Dictionary<string, Button> _nodeButtons = new(StringComparer.OrdinalIgnoreCase);

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;

        _uiFont = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 600,
        };

        BuildUiLayout();
        Visible = false;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized && Visible)
        {
            RefreshView();
        }
    }

    public void Initialize(WorldGraphData graph, WorldProgressState progress)
    {
        _graph = graph;
        _progress = progress;
        _selectedRegionId = progress.CurrentRegionId;
        _progress.StateChanged += RefreshView;
        RebuildNodeButtons();
        RefreshView();
    }

    public override void _ExitTree()
    {
        if (_progress != null)
        {
            _progress.StateChanged -= RefreshView;
        }
    }

    public void SetOpen(bool open)
    {
        if (Visible == open) return;
        Visible = open;
        if (open)
        {
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            if (_progress != null) _selectedRegionId = _progress.CurrentRegionId;
            CallDeferred(MethodName.RefreshView);
        }
        OverlayVisibilityChanged?.Invoke(open);
    }

    public void ToggleOpen() => SetOpen(!Visible);

    private void BuildUiLayout()
    {
        // Dim translucent dark-fantasy backdrop
        var backdrop = new ColorRect
        {
            Color = new Color(0.03f, 0.04f, 0.08f, 0.80f),
        };
        backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        var frame = new PanelContainer
        {
            AnchorLeft = 0.5f,
            AnchorTop = 0.5f,
            AnchorRight = 0.5f,
            AnchorBottom = 0.5f,
            OffsetLeft = -480.0f,
            OffsetTop = -285.0f,
            OffsetRight = 480.0f,
            OffsetBottom = 285.0f,
        };
        frame.AddThemeStyleboxOverride("panel", CreatePanelStyle(new Color(0.07f, 0.08f, 0.14f, 0.96f), new Color(0.86f, 0.72f, 0.44f, 0.72f)));
        AddChild(frame);

        var rootVbox = new VBoxContainer();
        rootVbox.AddThemeConstantOverride("separation", 10);
        frame.AddChild(rootVbox);

        // Header bar
        var header = new HBoxContainer();
        rootVbox.AddChild(header);

        var title = new Label
        {
            Text = "프론테리스 탐험 기록도  [M]",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        title.AddThemeFontOverride("font", _uiFont);
        title.AddThemeFontSizeOverride("font_size", 20);
        title.AddThemeColorOverride("font_color", new Color(0.98f, 0.90f, 0.68f, 1.0f));
        header.AddChild(title);

        var legend = new Label
        {
            Text = "● 현재 위치   ◆ 개척 흔적   ★ 개인 북마크   [클릭: 핀 지정]",
        };
        legend.AddThemeFontOverride("font", _uiFont);
        legend.AddThemeFontSizeOverride("font_size", 12);
        legend.AddThemeColorOverride("font_color", new Color(0.76f, 0.80f, 0.90f, 0.92f));
        header.AddChild(legend);

        var closeBtn = new Button { Text = " 닫기 [Esc] " };
        closeBtn.AddThemeFontOverride("font", _uiFont);
        closeBtn.AddThemeFontSizeOverride("font_size", 13);
        closeBtn.Pressed += () => SetOpen(false);
        header.AddChild(closeBtn);

        // Main split: left graph canvas + right footprint detail panel
        var body = new HBoxContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        body.AddThemeConstantOverride("separation", 14);
        rootVbox.AddChild(body);

        var canvasPanel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 1.65f,
        };
        canvasPanel.AddThemeStyleboxOverride("panel", CreatePanelStyle(new Color(0.05f, 0.06f, 0.11f, 0.95f), new Color(0.42f, 0.46f, 0.62f, 0.45f)));
        body.AddChild(canvasPanel);

        _graphCanvas = new AtlasGraphCanvas(this)
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        canvasPanel.AddChild(_graphCanvas);

        var sidePanel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(285.0f, 0.0f),
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        sidePanel.AddThemeStyleboxOverride("panel", CreatePanelStyle(new Color(0.09f, 0.10f, 0.16f, 0.95f), new Color(0.84f, 0.70f, 0.42f, 0.45f)));
        body.AddChild(sidePanel);

        var sideVbox = new VBoxContainer();
        sideVbox.AddThemeConstantOverride("separation", 10);
        sidePanel.AddChild(sideVbox);

        _detailTitle = new Label { Text = "지역 선택" };
        _detailTitle.AddThemeFontOverride("font", _uiFont);
        _detailTitle.AddThemeFontSizeOverride("font_size", 18);
        _detailTitle.AddThemeColorOverride("font_color", new Color(0.98f, 0.90f, 0.66f, 1.0f));
        sideVbox.AddChild(_detailTitle);

        _detailBody = new Label
        {
            Text = "",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        _detailBody.AddThemeFontOverride("font", _uiFont);
        _detailBody.AddThemeFontSizeOverride("font_size", 13);
        _detailBody.AddThemeColorOverride("font_color", new Color(0.88f, 0.90f, 0.96f, 0.95f));
        sideVbox.AddChild(_detailBody);

        _bookmarkButton = new Button { Text = "★ 이 지역에 개인 북마크 핀 고정" };
        _bookmarkButton.AddThemeFontOverride("font", _uiFont);
        _bookmarkButton.AddThemeFontSizeOverride("font_size", 13);
        _bookmarkButton.Pressed += OnToggleBookmarkPressed;
        sideVbox.AddChild(_bookmarkButton);
    }

    private void RebuildNodeButtons()
    {
        if (_graphCanvas == null || _graph == null) return;
        foreach (Button b in _nodeButtons.Values)
        {
            if (IsInstanceValid(b)) b.QueueFree();
        }
        _nodeButtons.Clear();

        foreach (WorldRegionDef reg in _graph.OrderedRegions)
        {
            string rid = reg.Id;
            var btn = new Button
            {
                CustomMinimumSize = new Vector2(118.0f, 40.0f),
                FocusMode = FocusModeEnum.None,
            };
            btn.AddThemeFontOverride("font", _uiFont);
            btn.AddThemeFontSizeOverride("font_size", 12);
            btn.Pressed += () =>
            {
                _selectedRegionId = rid;
                RefreshView();
            };
            _graphCanvas.AddChild(btn);
            _nodeButtons[rid] = btn;
        }
    }

    private void OnToggleBookmarkPressed()
    {
        if (_progress == null || string.IsNullOrWhiteSpace(_selectedRegionId)) return;
        _progress.ToggleBookmark(_selectedRegionId);
        RefreshView();
    }

    public void RefreshView()
    {
        if (_graph == null || _progress == null) return;

        LayoutNodeButtons();
        _graphCanvas?.QueueRedraw();

        foreach (WorldRegionDef reg in _graph.OrderedRegions)
        {
            if (!_nodeButtons.TryGetValue(reg.Id, out Button? btn)) continue;
            bool isCurrent = string.Equals(_progress.CurrentRegionId, reg.Id, StringComparison.OrdinalIgnoreCase);
            bool visited = _progress.VisitedRegions.Contains(reg.Id);
            bool bookmarked = string.Equals(_progress.BookmarkedRegionId, reg.Id, StringComparison.OrdinalIgnoreCase);
            RegionFootprintSummary fp = _progress.GetRegionFootprints(reg);
            bool hasFootprint = fp.BuiltCount > 0 || fp.LitCampfires > 0 || fp.DiscoveredLandmarks > 0 || fp.UnlockedRoutes > 0;

            string prefix = isCurrent ? "● " : (bookmarked ? "★ " : (hasFootprint ? "◆ " : (visited ? "○ " : "? ")));
            string suffix = bookmarked && !isCurrent ? "" : (bookmarked ? " ★" : "");
            btn.Text = $"{prefix}{reg.DisplayName}{suffix}";

            Color borderCol = isCurrent
                ? new Color(1.0f, 0.86f, 0.42f, 1.0f)
                : (string.Equals(_selectedRegionId, reg.Id, StringComparison.OrdinalIgnoreCase)
                    ? new Color(0.62f, 0.90f, 1.0f, 0.95f)
                    : (visited ? Color.FromHtml(reg.AccentHex) : new Color(0.38f, 0.40f, 0.50f, 0.72f)));

            Color bgCol = isCurrent
                ? new Color(0.24f, 0.19f, 0.10f, 0.95f)
                : (visited ? new Color(0.11f, 0.13f, 0.21f, 0.92f) : new Color(0.07f, 0.08f, 0.12f, 0.86f));

            btn.AddThemeStyleboxOverride("normal", CreatePanelStyle(bgCol, borderCol));
            btn.AddThemeStyleboxOverride("hover", CreatePanelStyle(bgCol.Lightened(0.12f), borderCol));
            btn.AddThemeStyleboxOverride("pressed", CreatePanelStyle(bgCol.Lightened(0.18f), borderCol));
            btn.Modulate = visited || reg.IsPlayable ? Colors.White : new Color(0.76f, 0.78f, 0.86f, 0.85f);
        }

        UpdateSelectedDetail();
    }

    private void LayoutNodeButtons()
    {
        if (_graphCanvas == null || _graph == null) return;
        Vector2 sz = _graphCanvas.Size;
        if (sz.X < 100.0f || sz.Y < 100.0f)
        {
            sz = new Vector2(580.0f, 470.0f);
        }

        foreach (WorldRegionDef reg in _graph.OrderedRegions)
        {
            if (!_nodeButtons.TryGetValue(reg.Id, out Button? btn)) continue;
            Vector2 center = new Vector2(reg.MapNormX * sz.X, reg.MapNormY * sz.Y);
            btn.Position = center - btn.CustomMinimumSize * 0.5f;
        }
    }

    private void UpdateSelectedDetail()
    {
        if (_graph == null || _progress == null || _detailTitle == null || _detailBody == null) return;
        if (!_graph.TryGetRegion(_selectedRegionId, out WorldRegionDef? reg) || reg == null) return;

        bool visited = _progress.VisitedRegions.Contains(reg.Id);
        bool isCurrent = string.Equals(_progress.CurrentRegionId, reg.Id, StringComparison.OrdinalIgnoreCase);
        bool bookmarked = string.Equals(_progress.BookmarkedRegionId, reg.Id, StringComparison.OrdinalIgnoreCase);
        RegionFootprintSummary fp = _progress.GetRegionFootprints(reg);

        _detailTitle.Text = $"{reg.DisplayName}" + (isCurrent ? "  [현재 위치]" : "");

        var lines = new List<string>
        {
            reg.Subtitle,
            "",
            $"탐험 상태: {(visited ? "방문함" : (reg.IsPlayable ? "미방문" : "미개척 지역"))}",
            $"개인 북마크: {(bookmarked ? "★ 고정됨" : "없음")}",
            "",
            "[플레이어 개척 흔적]",
        };

        if (fp.TotalBuildSlots > 0) lines.Add($"• 거점 시설 건설: {fp.BuiltCount} / {fp.TotalBuildSlots}");
        if (fp.TotalCampfires > 0) lines.Add($"• 야영지 모닥불 점화: {fp.LitCampfires} / {fp.TotalCampfires}");
        if (fp.TotalLandmarks > 0) lines.Add($"• 발견 명소: {fp.DiscoveredLandmarks} / {fp.TotalLandmarks}");
        if (fp.TotalRoutes > 0) lines.Add($"• 개방된 경로·포탈: {fp.UnlockedRoutes} / {fp.TotalRoutes}");
        if (fp.TotalBuildSlots == 0 && fp.TotalCampfires == 0 && fp.TotalLandmarks == 0 && fp.TotalRoutes == 0)
        {
            lines.Add(reg.IsPlayable ? "• 자유 탐험 및 채집 가능 구역" : "• 인접 분기를 통해 개척 예정");
        }

        lines.Add("");
        lines.Add("[보유 자원 · 전리품 · 유물]");
        lines.Add($"• 목재: {_progress.Wood}   석재: {_progress.Stone}");
        if (_progress.SlimeGel > 0 || _progress.Hide > 0)
        {
            lines.Add($"• 슬라임 젤: {_progress.SlimeGel}   가죽: {_progress.Hide}");
        }
        lines.Add($"• 숲의 인장: {(_progress.HasRelic(WorldGraphData.RelicForestSeal) ? "보유 (산길·포탈 개방 가능)" : "미획득")}");
        lines.Add($"• 방문 지역: {_progress.VisitedRegions.Count} / {_graph.OrderedRegions.Count}");

        _detailBody.Text = string.Join("\n", lines);

        if (_bookmarkButton != null)
        {
            _bookmarkButton.Text = bookmarked ? "★ 북마크 핀 해제" : "★ 이 지역에 개인 북마크 핀 고정";
        }
    }

    internal void DrawGraphConnections(Control canvas)
    {
        if (_graph == null || _progress == null) return;
        LayoutNodeButtons();
        Vector2 sz = canvas.Size;

        var drawnPairs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (WorldRegionDef reg in _graph.OrderedRegions)
        {
            Vector2 pA = new Vector2(reg.MapNormX * sz.X, reg.MapNormY * sz.Y);
            foreach (WorldEdgeDef edge in reg.Edges)
            {
                if (!_graph.TryGetRegion(edge.TargetRegionId, out WorldRegionDef? dst) || dst == null) continue;
                string key = string.CompareOrdinal(reg.Id, dst.Id) < 0 ? $"{reg.Id}|{dst.Id}" : $"{dst.Id}|{reg.Id}";
                if (!drawnPairs.Add(key)) continue;

                Vector2 pB = new Vector2(dst.MapNormX * sz.X, dst.MapNormY * sz.Y);
                bool unlocked = _progress.IsRouteUnlocked(edge.RouteId, edge.RequiredRelicId);

                Color lineColor;
                float width;
                if (edge.ExitKind == WorldExitKind.Portal)
                {
                    lineColor = unlocked ? new Color(0.76f, 0.56f, 1.0f, 0.92f) : new Color(0.46f, 0.36f, 0.62f, 0.52f);
                    width = unlocked ? 3.2f : 2.0f;
                }
                else if (unlocked)
                {
                    lineColor = new Color(0.86f, 0.76f, 0.52f, 0.80f);
                    width = 2.6f;
                }
                else
                {
                    lineColor = new Color(0.48f, 0.44f, 0.46f, 0.45f);
                    width = 2.0f;
                }

                if (edge.ExitKind == WorldExitKind.Portal)
                {
                    // Clean orthogonal elbow shortcut for the ancient portal (plains -> ruins)
                    Vector2 elbow = new Vector2(pA.X + (pB.X - pA.X) * 0.48f, pB.Y);
                    canvas.DrawLine(new Vector2(pA.X, pA.Y + 20.0f), new Vector2(elbow.X, pA.Y + 20.0f), lineColor, width, antialiased: true);
                    canvas.DrawLine(new Vector2(elbow.X, pA.Y + 20.0f), elbow, lineColor, width, antialiased: true);
                    canvas.DrawLine(elbow, pB, lineColor, width, antialiased: true);
                }
                else
                {
                    // Crisp straight vertical/horizontal orthogonal grid connection
                    canvas.DrawLine(pA, pB, lineColor, width, antialiased: true);
                }
            }
        }
    }

    private static StyleBoxFlat CreatePanelStyle(Color bg, Color border)
    {
        return new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomRight = 6,
            CornerRadiusBottomLeft = 6,
            ContentMarginLeft = 12,
            ContentMarginTop = 8,
            ContentMarginRight = 12,
            ContentMarginBottom = 8,
        };
    }

    private sealed partial class AtlasGraphCanvas : Control
    {
        private readonly WorldMapOverlay _owner;
        public AtlasGraphCanvas(WorldMapOverlay owner) { _owner = owner; }
        public override void _Draw() => _owner.DrawGraphConnections(this);
    }
}
