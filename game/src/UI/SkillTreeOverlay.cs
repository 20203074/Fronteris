#nullable enable
using System;
using System.Collections.Generic;
using System.Text;
using Fronteris.Skills;
using Godot;

namespace Fronteris.UI;

public partial class SkillTreeOverlay : Control
{
    public event Action? BuildChanged;
    public event Action<bool>? OverlayVisibilityChanged;

    [ExportGroup("Top Bar")]
    [Export] public Label? SpLabel { get; set; }
    [Export] public Button? CloseButton { get; set; }

    [ExportGroup("Filter Buttons")]
    [Export] public Label? ActiveClassLabel { get; set; }
    [Export] public Button? FilterAllButton { get; set; }
    [Export] public Button? FilterCoreButton { get; set; }
    [Export] public Button? FilterActiveButton { get; set; }
    [Export] public Button? FilterPassiveButton { get; set; }
    [Export] public Button? FilterEvolutionButton { get; set; }
    [Export] public Button? FilterBridgeButton { get; set; }

    [ExportGroup("Center Graph")]
    [Export] public RadialSkillGraphCanvas? GraphCanvas { get; set; }

    [ExportGroup("Right Detail Panel")]
    [Export] public Label? DetailTitleLabel { get; set; }
    [Export] public Label? DetailMetaLabel { get; set; }
    [Export] public HFlowContainer? TagBadgeContainer { get; set; }
    [Export] public Label? DetailStatsLabel { get; set; }
    [Export] public Label? DetailDescriptionLabel { get; set; }
    [Export] public Label? DetailNextLevelLabel { get; set; }
    [Export] public Label? DetailStatusLabel { get; set; }
    [Export] public Button? AllocateButton { get; set; }
    [Export] public Button? RefundButton { get; set; }

    [ExportGroup("Bottom Bar")]
    [Export] public Button? ZoomOutButton { get; set; }
    [Export] public Button? ZoomResetButton { get; set; }
    [Export] public Button? ZoomInButton { get; set; }
    [Export] public Button? ResetAllButton { get; set; }
    [Export] public Button? Preset1Button { get; set; }
    [Export] public Button? Preset2Button { get; set; }
    [Export] public Button? Preset3Button { get; set; }

    public bool IsOpen => Visible;
    public CompiledSkillLoadout? CurrentLoadout { get; private set; }

    private SkillTreeData? _tree;
    private SkillBuildState? _state;
    private SkillTreeEvaluator? _evaluator;
    private string _selectedNodeId = StarterSkillTreeFactory.CoreOathId;
    private Font? _uiFont;

    public override void _Ready()
    {
        _uiFont = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 600,
            SubpixelPositioning = TextServer.SubpixelPositioning.Auto,
        };

        WireSignals();

        // Fallback self-init when previewing overlay scene standalone
        if (_tree == null)
        {
            SkillTreeData tree = StarterSkillTreeFactory.CreateStarterTree();
            var state = new SkillBuildState(tree);
            var evaluator = new SkillTreeEvaluator(tree, state);
            Initialize(tree, state, evaluator);
        }
    }

    public void Initialize(SkillTreeData tree, SkillBuildState state, SkillTreeEvaluator evaluator)
    {
        _tree = tree;
        _state = state;
        _evaluator = evaluator;
        _selectedNodeId = StarterSkillTreeFactory.AtkWhirlwindId;

        GraphCanvas?.Bind(tree, state, evaluator);
        GraphCanvas?.SetSelectedNode(_selectedNodeId);

        RecompileAndRefresh(notifyListeners: false);
    }

    public void SetOpen(bool open)
    {
        if (Visible == open)
        {
            return;
        }
        Visible = open;
        if (open)
        {
            RecompileAndRefresh(notifyListeners: false);
        }
        OverlayVisibilityChanged?.Invoke(Visible);
    }

    public void ToggleOpen()
    {
        SetOpen(!Visible);
    }

    public void SelectNode(string nodeId)
    {
        if (_tree == null || !_tree.NodesById.ContainsKey(nodeId))
        {
            return;
        }
        _selectedNodeId = nodeId;
        GraphCanvas?.SetSelectedNode(nodeId);
        RefreshDetailPanel();
    }

    public void SwitchPresetFromExternal(int presetIndex)
    {
        if (_state == null) return;
        if (_state.SwitchPreset(presetIndex))
        {
            RecompileAndRefresh(notifyListeners: true);
        }
    }

    public void SetActiveCharacterClass(string displayName, string subtitle, Color accentColor)
    {
        if (ActiveClassLabel == null) return;
        ActiveClassLabel.Text = string.IsNullOrEmpty(subtitle)
            ? $"현재 직업\n{displayName}"
            : $"현재 직업\n{displayName}\n({subtitle})";
        ActiveClassLabel.Modulate = accentColor.Lightened(0.25f);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible)
        {
            return;
        }
        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (key.Keycode == Key.Escape || key.Keycode == Key.K)
            {
                SetOpen(false);
                GetViewport().SetInputAsHandled();
            }
        }
    }

    private void WireSignals()
    {
        if (CloseButton != null) CloseButton.Pressed += () => SetOpen(false);

        if (FilterAllButton != null) FilterAllButton.Pressed += () => SetFilter(null);
        if (FilterCoreButton != null) FilterCoreButton.Pressed += () => SetFilter(SkillNodeKind.Core);
        if (FilterActiveButton != null) FilterActiveButton.Pressed += () => SetFilter(SkillNodeKind.Active);
        if (FilterPassiveButton != null) FilterPassiveButton.Pressed += () => SetFilter(SkillNodeKind.Passive);
        if (FilterEvolutionButton != null) FilterEvolutionButton.Pressed += () => SetFilter(SkillNodeKind.Evolution);
        if (FilterBridgeButton != null) FilterBridgeButton.Pressed += () => SetFilter(SkillNodeKind.Bridge);

        if (GraphCanvas != null)
        {
            GraphCanvas.NodeSelected += OnNodeSelected;
            GraphCanvas.NodeAllocateRequested += OnAllocateNode;
            GraphCanvas.NodeRefundRequested += OnRefundNode;
            GraphCanvas.ZoomChanged += OnZoomChanged;
        }

        if (AllocateButton != null) AllocateButton.Pressed += () => OnAllocateNode(_selectedNodeId);
        if (RefundButton != null) RefundButton.Pressed += () => OnRefundNode(_selectedNodeId);

        if (ZoomOutButton != null) ZoomOutButton.Pressed += () => GraphCanvas?.AdjustZoom(-0.15f);
        if (ZoomResetButton != null) ZoomResetButton.Pressed += () => GraphCanvas?.ResetView();
        if (ZoomInButton != null) ZoomInButton.Pressed += () => GraphCanvas?.AdjustZoom(0.15f);

        if (ResetAllButton != null)
        {
            ResetAllButton.Pressed += () =>
            {
                _state?.ResetAll();
                RecompileAndRefresh(notifyListeners: true);
            };
        }

        if (Preset1Button != null) Preset1Button.Pressed += () => SwitchPresetFromExternal(0);
        if (Preset2Button != null) Preset2Button.Pressed += () => SwitchPresetFromExternal(1);
        if (Preset3Button != null) Preset3Button.Pressed += () => SwitchPresetFromExternal(2);
    }

    private void SetFilter(SkillNodeKind? filter)
    {
        GraphCanvas?.SetKindFilter(filter);
        UpdateFilterButtonHighlights(filter);
    }

    private void UpdateFilterButtonHighlights(SkillNodeKind? active)
    {
        SetButtonHighlight(FilterAllButton, active == null);
        SetButtonHighlight(FilterCoreButton, active == SkillNodeKind.Core);
        SetButtonHighlight(FilterActiveButton, active == SkillNodeKind.Active);
        SetButtonHighlight(FilterPassiveButton, active == SkillNodeKind.Passive);
        SetButtonHighlight(FilterEvolutionButton, active == SkillNodeKind.Evolution);
        SetButtonHighlight(FilterBridgeButton, active == SkillNodeKind.Bridge);
    }

    private void OnNodeSelected(string nodeId)
    {
        _selectedNodeId = nodeId;
        RefreshDetailPanel();
    }

    private void OnAllocateNode(string nodeId)
    {
        if (_evaluator == null) return;
        _selectedNodeId = nodeId;
        if (_evaluator.TryAllocate(nodeId, out string reason))
        {
            RecompileAndRefresh(notifyListeners: true);
        }
        else if (DetailStatusLabel != null)
        {
            DetailStatusLabel.Text = reason;
            DetailStatusLabel.Modulate = new Color(1.0f, 0.56f, 0.48f, 1.0f);
        }
    }

    private void OnRefundNode(string nodeId)
    {
        if (_evaluator == null) return;
        _selectedNodeId = nodeId;
        if (_evaluator.TryRefund(nodeId, out string reason))
        {
            RecompileAndRefresh(notifyListeners: true);
        }
        else if (DetailStatusLabel != null)
        {
            DetailStatusLabel.Text = reason;
            DetailStatusLabel.Modulate = new Color(1.0f, 0.62f, 0.44f, 1.0f);
        }
    }

    private void OnZoomChanged(float zoom)
    {
        if (ZoomResetButton != null)
        {
            ZoomResetButton.Text = $"{Mathf.RoundToInt(zoom * 100.0f)}%";
        }
    }

    private void RecompileAndRefresh(bool notifyListeners)
    {
        if (_tree == null || _state == null) return;

        CurrentLoadout = SkillCompiler.Compile(_tree, _state);

        if (SpLabel != null)
        {
            SpLabel.Text = $"보유 SP: {_state.RemainingSp} / {_state.TotalSp}  (사용 {_state.SpentSp})";
        }

        UpdateFilterButtonHighlights(GraphCanvas?.KindFilter);
        UpdatePresetButtonHighlights();
        OnZoomChanged(GraphCanvas?.Zoom ?? 1.0f);
        GraphCanvas?.Refresh();
        RefreshDetailPanel();

        if (notifyListeners)
        {
            BuildChanged?.Invoke();
        }
    }

    private void UpdatePresetButtonHighlights()
    {
        int active = _state?.ActivePresetIndex ?? 0;
        SetButtonHighlight(Preset1Button, active == 0);
        SetButtonHighlight(Preset2Button, active == 1);
        SetButtonHighlight(Preset3Button, active == 2);
    }

    private static void SetButtonHighlight(Button? btn, bool active)
    {
        if (btn == null) return;
        btn.Modulate = active
            ? new Color(1.0f, 0.90f, 0.56f, 1.0f)
            : new Color(0.80f, 0.82f, 0.88f, 0.88f);
    }

    private void RefreshDetailPanel()
    {
        if (_tree == null || _state == null || _evaluator == null || CurrentLoadout == null)
        {
            return;
        }
        if (!_tree.TryGetNode(_selectedNodeId, out SkillNodeData? node) || node == null)
        {
            return;
        }

        int lv = _state.GetLevel(node.Id);
        CompiledSkillSpec? relatedSpec = ResolveRelatedCompiledSpec(node);

        if (DetailTitleLabel != null)
        {
            string title = node.DisplayName;
            if (node.Kind == SkillNodeKind.Active && relatedSpec != null && relatedSpec.DisplayName != node.DisplayName)
            {
                title = $"{relatedSpec.DisplayName} ({node.DisplayName})";
            }
            DetailTitleLabel.Text = title;
        }

        if (DetailMetaLabel != null)
        {
            string slotPart = node.Slot != SkillSlot.None ? $" · 슬롯 [{SkillDisplayText.SlotName(node.Slot)}]" : string.Empty;
            DetailMetaLabel.Text = $"{SkillDisplayText.BranchName(node.Branch)} 계열 · {SkillDisplayText.KindName(node.Kind)}{slotPart} · Lv.{lv}/{node.MaxLevel}";
        }

        RebuildTagBadges(node, relatedSpec);

        if (DetailStatsLabel != null)
        {
            DetailStatsLabel.Text = BuildCompiledStatsText(node, relatedSpec);
        }

        if (DetailDescriptionLabel != null)
        {
            DetailDescriptionLabel.Text = node.Description;
        }

        if (DetailNextLevelLabel != null)
        {
            DetailNextLevelLabel.Text = $"다음 레벨 효과:\n{node.GetNextLevelSummary(lv)}";
        }

        SkillActionResult allocCheck = _evaluator.CheckCanAllocate(node.Id);
        SkillActionResult refundCheck = _evaluator.CheckCanRefund(node.Id);

        if (AllocateButton != null)
        {
            AllocateButton.Disabled = !allocCheck.Success;
            AllocateButton.Text = lv >= node.MaxLevel
                ? "최대 레벨"
                : $"레벨 업 ({node.SpCostPerLevel} SP)";
        }

        if (RefundButton != null)
        {
            RefundButton.Disabled = !refundCheck.Success;
            RefundButton.Text = node.SpCostPerLevel > 0
                ? $"환불 (+{node.SpCostPerLevel} SP)"
                : "환불 불가";
        }

        if (DetailStatusLabel != null)
        {
            if (lv >= node.MaxLevel)
            {
                DetailStatusLabel.Text = "마스터 완료 — 우클릭 또는 [환불]로 회수 가능";
                DetailStatusLabel.Modulate = new Color(0.95f, 0.85f, 0.48f, 1.0f);
            }
            else if (allocCheck.Success)
            {
                DetailStatusLabel.Text = "투자 가능 (더블클릭 또는 [레벨 업])";
                DetailStatusLabel.Modulate = new Color(0.62f, 0.94f, 0.72f, 1.0f);
            }
            else
            {
                DetailStatusLabel.Text = allocCheck.Reason;
                DetailStatusLabel.Modulate = new Color(0.96f, 0.58f, 0.50f, 1.0f);
            }
        }
    }

    private CompiledSkillSpec? ResolveRelatedCompiledSpec(SkillNodeData node)
    {
        if (CurrentLoadout == null) return null;
        if (node.Slot != SkillSlot.None)
        {
            return CurrentLoadout.GetBySlot(node.Slot);
        }
        if (!string.IsNullOrEmpty(node.TargetSkillId))
        {
            return CurrentLoadout.GetBySkillId(node.TargetSkillId);
        }
        return null;
    }

    private void RebuildTagBadges(SkillNodeData node, CompiledSkillSpec? relatedSpec)
    {
        if (TagBadgeContainer == null) return;

        foreach (Node child in TagBadgeContainer.GetChildren())
        {
            child.QueueFree();
        }

        SkillTag baseMask;
        SkillTag mutatedMask;

        if (relatedSpec != null)
        {
            baseMask = relatedSpec.BaseTags;
            mutatedMask = relatedSpec.MutatedTags;
            // If inspecting an unallocated Evolution/Bridge node, also preview its GrantedTags
            if (node.GrantedTags != SkillTag.None && (relatedSpec.EffectiveTags & node.GrantedTags) == 0)
            {
                mutatedMask |= node.GrantedTags;
            }
        }
        else
        {
            baseMask = node.BaseTags;
            mutatedMask = node.GrantedTags;
        }

        IReadOnlyList<SkillTag> allTags = SkillDisplayText.EnumerateTags(baseMask | mutatedMask);
        if (allTags.Count == 0)
        {
            AddTagPill("핵심 서약", isMutated: false);
            return;
        }

        foreach (SkillTag tag in allTags)
        {
            bool isMutated = (mutatedMask & tag) != 0 && (baseMask & tag) == 0;
            string text = isMutated
                ? $"+ {SkillDisplayText.TagName(tag)} (변이)"
                : SkillDisplayText.TagName(tag);
            AddTagPill(text, isMutated);
        }
    }

    private void AddTagPill(string text, bool isMutated)
    {
        if (TagBadgeContainer == null) return;

        var panel = new PanelContainer();
        var style = new StyleBoxFlat
        {
            BgColor = isMutated
                ? new Color(0.36f, 0.16f, 0.34f, 0.96f)
                : new Color(0.14f, 0.16f, 0.24f, 0.94f),
            BorderColor = isMutated
                ? new Color(1.0f, 0.72f, 0.32f, 0.95f)
                : new Color(0.62f, 0.56f, 0.42f, 0.65f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ContentMarginTop = 3,
            ContentMarginBottom = 3,
        };
        panel.AddThemeStyleboxOverride("panel", style);

        var lbl = new Label
        {
            Text = text,
            TextureFilter = TextureFilterEnum.Linear,
            LabelSettings = new LabelSettings
            {
                Font = _uiFont,
                FontSize = 12,
                FontColor = isMutated
                    ? new Color(1.0f, 0.90f, 0.56f, 1.0f)
                    : new Color(0.88f, 0.90f, 0.95f, 1.0f),
            },
        };
        panel.AddChild(lbl);
        TagBadgeContainer.AddChild(panel);
    }

    private string BuildCompiledStatsText(SkillNodeData node, CompiledSkillSpec? spec)
    {
        if (spec == null)
        {
            return $"현재 적용: {node.GetCurrentLevelSummary(_state?.GetLevel(node.Id) ?? 0)}";
        }

        var sb = new StringBuilder();
        sb.AppendLine($"[실시간 컴파일 스펙 — {spec.DisplayName}]");
        if (spec.DamageMultiplier > 0.0f)
        {
            int pct = Mathf.RoundToInt(spec.DamageMultiplier * 100.0f);
            sb.AppendLine($"• 피해 배율: {pct}% × {spec.HitCount}타" +
                          (spec.BonusBurstMultiplier > 0.0f ? $" (+성광 폭발 {Mathf.RoundToInt(spec.BonusBurstMultiplier * 100)}%)" : string.Empty));
        }
        sb.AppendLine($"• 쿨타임: {spec.Cooldown:F2}초");
        if (spec.Radius > 0.0f)
        {
            sb.AppendLine($"• 유효 반경: {spec.Radius:F2}m");
        }
        if (spec.ProjectileCount > 0)
        {
            sb.AppendLine($"• 투사체 수: {spec.ProjectileCount}갈래 (관통)");
        }
        if (spec.MoveDistance > 0.0f)
        {
            sb.AppendLine($"• 돌진 거리: {spec.MoveDistance:F2}m");
        }
        if (spec.Slot == SkillSlot.ActiveR)
        {
            sb.AppendLine($"• 방벽 지속: {spec.Duration:F2}초");
        }
        if (spec.HealPerHit > 0)
        {
            sb.AppendLine($"• 적중 회복: 타격당 +{spec.HealPerHit} HP");
        }
        if ((spec.BehaviorFlags & SkillBehaviorFlags.CounterSlash) != 0)
        {
            sb.AppendLine("• 연계 효과: 시전 직후 [방어] 강화 회전베기 자동 발동");
        }

        return sb.ToString().TrimEnd();
    }
}
