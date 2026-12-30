#nullable enable
using System;
using System.Collections.Generic;
using Godot;

namespace Fronteris.World;

/// <summary>
/// [M] Concentric 3-Ring Radial Fronteris World Map Overlay:
/// - Deep forest cartographic canvas with top-left "N ↑" compass rose
/// - Center golden-halo World Tree & Central Capital (Ring 0)
/// - 4 Cardinal dashed transport spokes (CableCar N / Stagecoach E / Ferryboat S / RuneLift W)
/// - Ring 1 dashed circle (Frontiers + active Blue Waystones) & Ring 2 dashed outer Uncharted World
/// - Uncharted Fog darkening on locked Ring 2 zones -> illuminates bright cyan + WaystoneUnlockScope tag when installed
/// - 1-click Waystone Fast-Travel to any unlocked playable Waystone
/// </summary>
public partial class WorldMapOverlay : Control
{
    public event Action<bool>? OverlayVisibilityChanged;
    public event Action<string>? WaystoneFastTravelRequested;

    public bool IsOpen => Visible;

    private WorldGraphData? _graph;
    private WorldProgressState? _progress;
    private string _selectedRegionId = WorldGraphData.RegionCapital;
    private Font? _uiFont;
    private Control? _graphCanvas;
    private Label? _detailTitle;
    private Label? _detailBody;
    private Button? _fastTravelButton;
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

    public void SelectRegion(string regionId)
    {
        if (string.IsNullOrWhiteSpace(regionId)) return;
        _selectedRegionId = regionId;
        RefreshView();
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
        var backdrop = new ColorRect { Color = new Color(0.02f, 0.04f, 0.04f, 0.82f) };
        backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        var frame = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorTop = 0.5f, AnchorRight = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -560.0f, OffsetTop = -315.0f, OffsetRight = 560.0f, OffsetBottom = 315.0f,
        };
        frame.AddThemeStyleboxOverride("panel", CreatePanelStyle(new Color(0.05f, 0.09f, 0.08f, 0.97f), new Color(0.84f, 0.72f, 0.44f, 0.78f)));
        AddChild(frame);

        var rootVbox = new VBoxContainer();
        rootVbox.AddThemeConstantOverride("separation", 10);
        frame.AddChild(rootVbox);

        // Header
        var header = new HBoxContainer();
        rootVbox.AddChild(header);

        var title = new Label
        {
            Text = "프론테리스 동심원 탐험 지도  [M]",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        title.AddThemeFontOverride("font", _uiFont);
        title.AddThemeFontSizeOverride("font_size", 20);
        title.AddThemeColorOverride("font_color", new Color(0.98f, 0.90f, 0.66f, 1.0f));
        header.AddChild(title);

        var legend = new Label
        {
            Text = "◈ 활성 전이석   ● 현재 위치   ☁ 미개척 안개   ★ 개인 북마크",
        };
        legend.AddThemeFontOverride("font", _uiFont);
        legend.AddThemeFontSizeOverride("font_size", 12);
        legend.AddThemeColorOverride("font_color", new Color(0.76f, 0.88f, 0.84f, 0.92f));
        header.AddChild(legend);

        var closeBtn = new Button { Text = " 닫기 [Esc] ", FocusMode = FocusModeEnum.None };
        closeBtn.AddThemeFontOverride("font", _uiFont);
        closeBtn.AddThemeFontSizeOverride("font_size", 13);
        closeBtn.Pressed += () => SetOpen(false);
        header.AddChild(closeBtn);

        // Body split: concentric radial canvas + detail & fast-travel sidebar
        var body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 14);
        rootVbox.AddChild(body);

        var canvasPanel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 1.72f,
        };
        canvasPanel.AddThemeStyleboxOverride("panel", CreatePanelStyle(new Color(0.05f, 0.11f, 0.09f, 0.98f), new Color(0.46f, 0.58f, 0.48f, 0.52f)));
        body.AddChild(canvasPanel);

        _graphCanvas = new AtlasGraphCanvas(this)
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        canvasPanel.AddChild(_graphCanvas);

        var sidePanel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(305.0f, 0.0f),
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        sidePanel.AddThemeStyleboxOverride("panel", CreatePanelStyle(new Color(0.07f, 0.10f, 0.12f, 0.96f), new Color(0.84f, 0.72f, 0.44f, 0.52f)));
        body.AddChild(sidePanel);

        var sideVbox = new VBoxContainer();
        sideVbox.AddThemeConstantOverride("separation", 10);
        sidePanel.AddChild(sideVbox);

        _detailTitle = new Label { Text = "중앙 대도시" };
        _detailTitle.AddThemeFontOverride("font", _uiFont);
        _detailTitle.AddThemeFontSizeOverride("font_size", 18);
        _detailTitle.AddThemeColorOverride("font_color", new Color(0.98f, 0.90f, 0.64f, 1.0f));
        sideVbox.AddChild(_detailTitle);

        _detailBody = new Label
        {
            Text = "",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        _detailBody.AddThemeFontOverride("font", _uiFont);
        _detailBody.AddThemeFontSizeOverride("font_size", 13);
        _detailBody.AddThemeColorOverride("font_color", new Color(0.88f, 0.92f, 0.94f, 0.96f));
        sideVbox.AddChild(_detailBody);

        _fastTravelButton = new Button
        {
            Text = "◈ 파란 전이석 즉시 이동",
            CustomMinimumSize = new Vector2(0.0f, 38.0f),
            FocusMode = FocusModeEnum.None,
        };
        _fastTravelButton.AddThemeFontOverride("font", _uiFont);
        _fastTravelButton.AddThemeFontSizeOverride("font_size", 14);
        _fastTravelButton.Pressed += OnFastTravelPressed;
        sideVbox.AddChild(_fastTravelButton);

        _bookmarkButton = new Button
        {
            Text = "★ 이 지역에 개인 북마크 핀 고정",
            FocusMode = FocusModeEnum.None,
        };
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
            bool isCenter = reg.RingIndex == 0 && _graph.IsConcentricLayout;
            var btn = new Button
            {
                CustomMinimumSize = isCenter ? new Vector2(118.0f, 40.0f) : new Vector2(104.0f, 32.0f),
                FocusMode = FocusModeEnum.None,
            };
            btn.AddThemeFontOverride("font", _uiFont);
            btn.AddThemeFontSizeOverride("font_size", isCenter ? 12 : 10);
            btn.Pressed += () =>
            {
                _selectedRegionId = rid;
                RefreshView();
            };
            _graphCanvas.AddChild(btn);
            _nodeButtons[rid] = btn;
        }
    }

    private void OnFastTravelPressed()
    {
        if (_graph == null || _progress == null) return;
        if (!_graph.TryGetRegion(_selectedRegionId, out WorldRegionDef? reg) || reg == null || !reg.IsPlayable) return;
        if (!_progress.IsRegionWaystoneUnlocked(reg.Id)) return;
        if (string.Equals(_progress.CurrentRegionId, reg.Id, StringComparison.OrdinalIgnoreCase)) return;

        SetOpen(false);
        WaystoneFastTravelRequested?.Invoke(reg.Id);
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
            bool inFog = _progress.IsRegionInUnchartedFog(reg.Id, _graph);
            bool wsUnlocked = _progress.IsRegionWaystoneUnlocked(reg.Id);

            string icon = isCurrent ? "● " : (inFog ? "☁ " : (wsUnlocked ? "◈ " : (visited ? "○ " : "? ")));
            string star = bookmarked ? " ★" : "";
            btn.Text = $"{icon}{reg.DisplayName}{star}";

            bool isSelected = string.Equals(_selectedRegionId, reg.Id, StringComparison.OrdinalIgnoreCase);
            Color borderCol;
            Color bgCol;
            if (reg.RingIndex == 0 && _graph.IsConcentricLayout)
            {
                borderCol = new Color(1.0f, 0.86f, 0.42f, 1.0f);
                bgCol = new Color(0.24f, 0.19f, 0.09f, 0.96f);
            }
            else if (isSelected)
            {
                borderCol = new Color(0.55f, 0.92f, 1.0f, 1.0f);
                bgCol = inFog ? new Color(0.08f, 0.10f, 0.14f, 0.94f) : new Color(0.10f, 0.22f, 0.26f, 0.96f);
            }
            else if (inFog)
            {
                borderCol = new Color(0.32f, 0.36f, 0.44f, 0.72f);
                bgCol = new Color(0.05f, 0.06f, 0.09f, 0.92f);
            }
            else if (wsUnlocked)
            {
                borderCol = new Color(0.38f, 0.82f, 1.0f, 0.92f);
                bgCol = new Color(0.09f, 0.18f, 0.22f, 0.94f);
            }
            else
            {
                borderCol = Color.FromHtml(reg.AccentHex);
                bgCol = new Color(0.09f, 0.14f, 0.12f, 0.92f);
            }

            btn.AddThemeStyleboxOverride("normal", CreatePanelStyle(bgCol, borderCol));
            btn.AddThemeStyleboxOverride("hover", CreatePanelStyle(bgCol.Lightened(0.12f), borderCol));
            btn.AddThemeStyleboxOverride("pressed", CreatePanelStyle(bgCol.Lightened(0.18f), borderCol));
            btn.Modulate = inFog && !isCurrent ? new Color(0.72f, 0.76f, 0.84f, 0.86f) : Colors.White;
        }

        UpdateSelectedDetail();
    }

    private void LayoutNodeButtons()
    {
        if (_graphCanvas == null || _graph == null) return;
        Vector2 sz = _graphCanvas.Size;
        if (sz.X < 100.0f || sz.Y < 100.0f) sz = new Vector2(620.0f, 500.0f);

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

        bool isCurrent = string.Equals(_progress.CurrentRegionId, reg.Id, StringComparison.OrdinalIgnoreCase);
        bool inFog = _progress.IsRegionInUnchartedFog(reg.Id, _graph);
        WaystoneRecord? ws = _progress.GetRegionWaystone(reg.Id);
        bool wsUnlocked = ws != null && ws.IsUnlocked;
        bool bookmarked = string.Equals(_progress.BookmarkedRegionId, reg.Id, StringComparison.OrdinalIgnoreCase);

        _detailTitle.Text = reg.DisplayName + (isCurrent ? "  [현재 위치]" : "");

        string ringLabel = reg.RingIndex switch
        {
            0 => "Ring 0 · 중앙 대도시 (안전 지대)",
            1 => $"Ring 1 · 개척지 (위험도 Lv.{reg.DangerLevel})",
            _ => $"Ring {reg.RingIndex}+ · 미개척 세계 (위험도 Lv.{reg.DangerLevel}+)",
        };

        var lines = new List<string>
        {
            reg.Subtitle,
            "",
            $"• 구역 위상: {ringLabel}",
            $"• 여행자 흔적: {reg.TravelerTracePercent}%",
            $"• 연결 이동수단: {WorldGraphData.GetTransportLabel(reg.TransportFromCapital)}",
        };

        if (wsUnlocked && ws != null)
        {
            lines.Add($"• 파란 전이석: ◈ 개방됨 ({WorldProgressState.GetWaystoneScopeLabel(ws.Scope)})");
            lines.Add($"  최초 개척자: {ws.PioneerName}");
        }
        else if (inFog)
        {
            lines.Add("• 파란 전이석: ☁ 미설치 (짙은 미개척 안개)");
            lines.Add("  최심부 제단에 전이석 설치 시 안개 해제 · 즉시 귀환 개방");
        }
        else
        {
            lines.Add("• 파란 전이석: 개척 예정 구역");
        }

        lines.Add("");
        lines.Add($"[{_progress.FormatRankProgressShort()}]");
        lines.Add($"• 칭호: {_progress.CurrentRankTitle} (상점 -{_progress.ShopDiscountPercent}% · 의뢰 골드 +{_progress.QuestGoldBonusPercent}%)");
        lines.Add($"• 골드 {_progress.Gold}G · 물약 {_progress.Potions}개 · ATK +{_progress.EquippedAttackBonus} / DEF +{_progress.EquippedDefenseBonus}");
        lines.Add($"• 부산물/자재: 목재 {_progress.Wood} · 석재 {_progress.Stone} · 젤 {_progress.SlimeGel} · 가죽 {_progress.Hide} · 뿔 {_progress.HornShard}");
        lines.Add($"• 장착: {_progress.EquippedWeaponName} / {_progress.EquippedArmorName}");

        _detailBody.Text = string.Join("\n", lines);

        if (_fastTravelButton != null)
        {
            bool canFastTravel = reg.IsPlayable && wsUnlocked && !isCurrent;
            _fastTravelButton.Disabled = !canFastTravel;
            _fastTravelButton.Text = isCurrent
                ? "● 현재 이 지역에 위치함"
                : (canFastTravel ? $"◈ {reg.DisplayName} 전이석 즉시 이동" : (inFog ? "☁ 전이석 미설치 (이동 불가)" : "이동 준비 중"));
            if (canFastTravel)
            {
                _fastTravelButton.AddThemeStyleboxOverride("normal", CreatePanelStyle(new Color(0.10f, 0.30f, 0.38f, 0.98f), new Color(0.45f, 0.94f, 1.0f, 1.0f)));
                _fastTravelButton.AddThemeColorOverride("font_color", new Color(0.84f, 0.98f, 1.0f, 1.0f));
            }
            else
            {
                _fastTravelButton.RemoveThemeStyleboxOverride("normal");
                _fastTravelButton.RemoveThemeColorOverride("font_color");
            }
        }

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

        if (!_graph.IsConcentricLayout)
        {
            DrawLegacyConnections(canvas, sz);
            return;
        }

        Vector2 center = new Vector2(sz.X * 0.50f, sz.Y * 0.50f);
        float minDim = Mathf.Min(sz.X, sz.Y);
        float rRing1 = minDim * 0.215f;
        float rRing2 = minDim * 0.365f;

        // 1) Subtle radial darkness gradient for Outer Uncharted Ring 2+
        canvas.DrawCircle(center, rRing2 + 44.0f, new Color(0.03f, 0.06f, 0.06f, 0.55f));
        canvas.DrawCircle(center, rRing2, new Color(0.06f, 0.13f, 0.10f, 0.55f));
        canvas.DrawCircle(center, rRing1, new Color(0.09f, 0.18f, 0.13f, 0.50f));
        // Golden World Tree aura behind Ring 0 Center!
        canvas.DrawCircle(center, 58.0f, new Color(0.95f, 0.78f, 0.34f, 0.15f));
        canvas.DrawCircle(center, 38.0f, new Color(1.0f, 0.86f, 0.44f, 0.20f));

        // 2) Concentric dashed circles for Ring 1 (개척지) & Ring 2 (미개척 세계)
        DrawDashedCircle(canvas, center, rRing1, new Color(0.84f, 0.78f, 0.56f, 0.58f), 2.0f, 44);
        DrawDashedCircle(canvas, center, rRing2, new Color(0.46f, 0.72f, 0.84f, 0.46f), 2.0f, 64);

        // 3) Cardinal N/E/S/W dashed transport axes
        Color spokeCol = new Color(0.88f, 0.80f, 0.54f, 0.65f);
        DrawDashedLine(canvas, center, new Vector2(center.X, sz.Y * 0.145f), spokeCol, 2.2f);
        DrawDashedLine(canvas, center, new Vector2(sz.X * 0.875f, center.Y), spokeCol, 2.2f);
        DrawDashedLine(canvas, center, new Vector2(center.X, sz.Y * 0.86f), spokeCol, 2.2f);
        DrawDashedLine(canvas, center, new Vector2(sz.X * 0.125f, center.Y), spokeCol, 2.2f);

        // 4) Glowing cyan Waystone teleport arcs between unlocked Waystones and Center Capital!
        foreach (WorldRegionDef reg in _graph.OrderedRegions)
        {
            if (reg.RingIndex == 0 || !_progress.IsRegionWaystoneUnlocked(reg.Id)) continue;
            Vector2 pt = new Vector2(reg.MapNormX * sz.X, reg.MapNormY * sz.Y);
            canvas.DrawLine(center, pt, new Color(0.32f, 0.84f, 1.0f, 0.52f), 2.8f, antialiased: true);
            // Glowing cyan crystal marker right beside unlocked Waystone node
            canvas.DrawCircle(pt + new Vector2(0.0f, -24.0f), 5.5f, new Color(0.36f, 0.90f, 1.0f, 0.95f));
        }

        // 5) Cartographic Labels: Top-left "N ↑" Compass, Ring names & Cardinal Transport labels!
        if (_uiFont != null)
        {
            canvas.DrawString(_uiFont, new Vector2(20, 34), "N ↑", HorizontalAlignment.Left, -1, 18, new Color(0.96f, 0.86f, 0.56f));
            canvas.DrawString(_uiFont, new Vector2(center.X + 76, center.Y - rRing1 + 26), "Ring 1 · 개척지", HorizontalAlignment.Left, -1, 10, new Color(0.84f, 0.90f, 0.72f, 0.86f));
            canvas.DrawString(_uiFont, new Vector2(center.X + 116, center.Y - rRing2 + 24), "Ring 2+ · 미개척 세계", HorizontalAlignment.Left, -1, 10, new Color(0.64f, 0.84f, 0.94f, 0.86f));

            // Transport annotations cleanly positioned away from node buttons
            canvas.DrawString(_uiFont, new Vector2(center.X + 10, sz.Y * 0.385f), "절벽 케이블카", HorizontalAlignment.Left, -1, 10, new Color(0.92f, 0.86f, 0.66f, 0.90f));
            canvas.DrawString(_uiFont, new Vector2(sz.X * 0.595f, center.Y - 12), "가로등 역마차", HorizontalAlignment.Left, -1, 10, new Color(0.92f, 0.86f, 0.66f, 0.90f));
            canvas.DrawString(_uiFont, new Vector2(center.X + 10, sz.Y * 0.625f), "등불 나룻배", HorizontalAlignment.Left, -1, 10, new Color(0.76f, 0.88f, 0.94f, 0.86f));
            canvas.DrawString(_uiFont, new Vector2(sz.X * 0.315f, center.Y - 12), "부유석 승강기", HorizontalAlignment.Left, -1, 10, new Color(0.78f, 0.90f, 0.80f, 0.86f));

            // Scope badge on unlocked North Uncharted Waystone!
            WaystoneRecord? northWs = _progress.GetRegionWaystone(WorldGraphData.RegionNorthUncharted);
            if (northWs != null && northWs.IsUnlocked)
            {
                string tag = $"◈ {WorldProgressState.GetWaystoneScopeLabel(northWs.Scope)} 완료";
                canvas.DrawString(_uiFont, new Vector2(center.X + 68, sz.Y * 0.155f), tag, HorizontalAlignment.Left, -1, 12, new Color(0.45f, 0.94f, 1.0f));
            }
        }
    }

    private static void DrawDashedCircle(Control c, Vector2 center, float radius, Color col, float width, int dashes)
    {
        for (int i = 0; i < dashes; i += 2)
        {
            float a0 = (i / (float)dashes) * Mathf.Tau;
            float a1 = ((i + 1) / (float)dashes) * Mathf.Tau;
            Vector2 p0 = center + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * radius;
            Vector2 p1 = center + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * radius;
            c.DrawLine(p0, p1, col, width, antialiased: true);
        }
    }

    private static void DrawDashedLine(Control c, Vector2 a, Vector2 b, Color col, float width)
    {
        float len = a.DistanceTo(b);
        int segs = Mathf.Max(6, (int)(len / 12.0f));
        for (int i = 0; i < segs; i += 2)
        {
            float t0 = i / (float)segs;
            float t1 = Mathf.Min(1.0f, (i + 1) / (float)segs);
            c.DrawLine(a.Lerp(b, t0), a.Lerp(b, t1), col, width, antialiased: true);
        }
    }

    private void DrawLegacyConnections(Control canvas, Vector2 sz)
    {
        if (_graph == null || _progress == null) return;
        var drawn = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (WorldRegionDef reg in _graph.OrderedRegions)
        {
            Vector2 pA = new Vector2(reg.MapNormX * sz.X, reg.MapNormY * sz.Y);
            foreach (WorldEdgeDef edge in reg.Edges)
            {
                if (!_graph.TryGetRegion(edge.TargetRegionId, out WorldRegionDef? dst) || dst == null) continue;
                string key = string.CompareOrdinal(reg.Id, dst.Id) < 0 ? $"{reg.Id}|{dst.Id}" : $"{dst.Id}|{reg.Id}";
                if (!drawn.Add(key)) continue;
                Vector2 pB = new Vector2(dst.MapNormX * sz.X, dst.MapNormY * sz.Y);
                canvas.DrawLine(pA, pB, new Color(0.86f, 0.76f, 0.52f, 0.80f), 2.4f, antialiased: true);
            }
        }
    }

    private static StyleBoxFlat CreatePanelStyle(Color bg, Color border)
    {
        return new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomRight = 6, CornerRadiusBottomLeft = 6,
            ContentMarginLeft = 6, ContentMarginTop = 5, ContentMarginRight = 6, ContentMarginBottom = 5,
        };
    }

    private sealed partial class AtlasGraphCanvas : Control
    {
        private readonly WorldMapOverlay _owner;
        public AtlasGraphCanvas(WorldMapOverlay owner) { _owner = owner; }
        public override void _Draw() => _owner.DrawGraphConnections(this);
    }
}
