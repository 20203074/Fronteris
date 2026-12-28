#nullable enable
using System;
using System.Collections.Generic;
using Fronteris.Skills;
using Godot;

namespace Fronteris.UI;

public partial class RadialSkillGraphCanvas : Control
{
    public const float MinZoom = 0.60f;
    public const float MaxZoom = 1.60f;

    public event Action<string>? NodeSelected;
    public event Action<string>? NodeAllocateRequested;
    public event Action<string>? NodeRefundRequested;
    public event Action<float>? ZoomChanged;

    public float Zoom { get; private set; } = 1.0f;
    public Vector2 PanOffset { get; private set; } = Vector2.Zero;
    public SkillNodeKind? KindFilter { get; private set; }
    public string SelectedNodeId { get; private set; } = StarterSkillTreeFactory.CoreOathId;

    private SkillTreeData? _tree;
    private SkillBuildState? _state;
    private SkillTreeEvaluator? _evaluator;
    private Font? _labelFont;

    private string? _hoveredNodeId;
    private bool _isPressingLeft;
    private bool _isDragging;
    private Vector2 _pressStartPos;
    private Vector2 _panStartOffset;

    public override void _Ready()
    {
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Stop;
        TextureFilter = TextureFilterEnum.Linear;

        var sysFont = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 600,
            SubpixelPositioning = TextServer.SubpixelPositioning.Auto,
        };
        _labelFont = sysFont;
    }

    public void Bind(SkillTreeData tree, SkillBuildState state, SkillTreeEvaluator evaluator)
    {
        _tree = tree;
        _state = state;
        _evaluator = evaluator;
        SelectedNodeId = tree.CoreNodeId;
        QueueRedraw();
    }

    public void SetSelectedNode(string nodeId)
    {
        SelectedNodeId = nodeId;
        QueueRedraw();
    }

    public void SetKindFilter(SkillNodeKind? filter)
    {
        KindFilter = filter;
        QueueRedraw();
    }

    public void SetZoom(float newZoom)
    {
        float clamped = Mathf.Clamp(newZoom, MinZoom, MaxZoom);
        if (Mathf.Abs(clamped - Zoom) < 0.001f)
        {
            return;
        }
        Zoom = clamped;
        ZoomChanged?.Invoke(Zoom);
        QueueRedraw();
    }

    public void AdjustZoom(float delta)
    {
        SetZoom(Zoom + delta);
    }

    public void ResetView()
    {
        PanOffset = Vector2.Zero;
        Zoom = 1.0f;
        ZoomChanged?.Invoke(Zoom);
        QueueRedraw();
    }

    public void Refresh()
    {
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (_tree == null)
        {
            return;
        }

        if (@event is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
            {
                AdjustZoom(0.10f);
                AcceptEvent();
                return;
            }
            if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed)
            {
                AdjustZoom(-0.10f);
                AcceptEvent();
                return;
            }

            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (mb.Pressed)
                {
                    if (mb.DoubleClick)
                    {
                        string? hit = FindNodeAt(mb.Position);
                        if (hit != null)
                        {
                            SelectedNodeId = hit;
                            NodeSelected?.Invoke(hit);
                            NodeAllocateRequested?.Invoke(hit);
                            QueueRedraw();
                            AcceptEvent();
                            return;
                        }
                    }

                    _isPressingLeft = true;
                    _isDragging = false;
                    _pressStartPos = mb.Position;
                    _panStartOffset = PanOffset;
                    AcceptEvent();
                }
                else
                {
                    if (_isPressingLeft && !_isDragging)
                    {
                        string? hit = FindNodeAt(mb.Position);
                        if (hit != null)
                        {
                            SelectedNodeId = hit;
                            NodeSelected?.Invoke(hit);
                            QueueRedraw();
                        }
                    }
                    _isPressingLeft = false;
                    _isDragging = false;
                    AcceptEvent();
                }
                return;
            }

            if (mb.ButtonIndex == MouseButton.Right && mb.Pressed)
            {
                string? hit = FindNodeAt(mb.Position);
                if (hit != null)
                {
                    SelectedNodeId = hit;
                    NodeSelected?.Invoke(hit);
                    NodeRefundRequested?.Invoke(hit);
                    QueueRedraw();
                    AcceptEvent();
                }
            }
        }
        else if (@event is InputEventMouseMotion mm)
        {
            if (_isPressingLeft)
            {
                Vector2 diff = mm.Position - _pressStartPos;
                if (!_isDragging && diff.Length() > 5.0f)
                {
                    _isDragging = true;
                }
                if (_isDragging)
                {
                    PanOffset = _panStartOffset + diff;
                    QueueRedraw();
                    AcceptEvent();
                    return;
                }
            }

            string? hovered = FindNodeAt(mm.Position);
            if (hovered != _hoveredNodeId)
            {
                _hoveredNodeId = hovered;
                QueueRedraw();
            }
        }
    }

    public override void _Draw()
    {
        if (_tree == null || _state == null || _evaluator == null)
        {
            return;
        }

        Vector2 center = Size * 0.5f + PanOffset;
        float maxRadius = MathF.Min(Size.X, Size.Y) * 0.41f * Zoom;

        // 1. Subtle radial constellation background & concentric guide rings
        DrawCircle(center, maxRadius * 1.12f, new Color(0.06f, 0.07f, 0.12f, 0.55f));
        DrawCircle(center, maxRadius * 0.72f, new Color(0.09f, 0.10f, 0.17f, 0.42f));

        float[] ringFactors = { 0.37f, 0.63f, 0.92f };
        foreach (float rf in ringFactors)
        {
            DrawArc(center, maxRadius * rf, 0.0f, Mathf.Tau, 72, new Color(0.76f, 0.65f, 0.38f, 0.16f), 1.3f, true);
        }

        // Subtle radial sector guidelines between branches (-30, +90, -150 deg)
        float[] sectorLines = { -30.0f, 90.0f, -150.0f };
        foreach (float deg in sectorLines)
        {
            float rad = Mathf.DegToRad(deg);
            Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            DrawLine(center + dir * (maxRadius * 0.16f), center + dir * (maxRadius * 1.04f), new Color(0.70f, 0.60f, 0.38f, 0.10f), 1.0f, true);
        }

        // Subtle branch watermark labels
        if (_labelFont != null)
        {
            DrawBranchWatermark(center, maxRadius, -90.0f, 1.07f, "공격 계열", new Color(0.95f, 0.45f, 0.42f, 0.52f));
            DrawBranchWatermark(center, maxRadius, 30.0f, 1.08f, "기동 계열", new Color(0.38f, 0.86f, 0.70f, 0.52f));
            DrawBranchWatermark(center, maxRadius, 150.0f, 1.08f, "방어 계열", new Color(0.46f, 0.70f, 0.98f, 0.52f));
        }

        // Precompute node screen positions
        var positions = new Dictionary<string, Vector2>(_tree.Nodes.Count, StringComparer.Ordinal);
        foreach (SkillNodeData n in _tree.Nodes)
        {
            positions[n.Id] = GetNodePosition(n, center, maxRadius);
        }

        // 2. Draw edges between prerequisite parents and children
        foreach (SkillGraphEdge edge in _tree.Edges)
        {
            if (!positions.TryGetValue(edge.FromNodeId, out Vector2 fromPos) ||
                !positions.TryGetValue(edge.ToNodeId, out Vector2 toPos))
            {
                continue;
            }

            int fromLv = _state.GetLevel(edge.FromNodeId);
            int toLv = _state.GetLevel(edge.ToNodeId);
            bool parentMeets = fromLv >= edge.RequiredLevel;
            bool excluded = _evaluator.IsExcludedBySibling(edge.ToNodeId);
            bool canUnlock = !excluded && _evaluator.CanAllocate(edge.ToNodeId);

            Color lineColor;
            float width;
            bool glow = false;

            if (parentMeets && toLv > 0)
            {
                lineColor = edge.IsOrRequirement
                    ? new Color(0.98f, 0.80f, 0.42f, 0.96f)
                    : new Color(0.95f, 0.78f, 0.36f, 0.94f);
                width = 2.8f * Zoom;
                glow = true;
            }
            else if (parentMeets && canUnlock)
            {
                lineColor = new Color(0.86f, 0.76f, 0.48f, 0.62f);
                width = 2.0f * Zoom;
            }
            else
            {
                lineColor = new Color(0.30f, 0.33f, 0.42f, 0.42f);
                width = 1.5f * Zoom;
            }

            if (KindFilter.HasValue)
            {
                SkillNodeData toNode = _tree.GetNode(edge.ToNodeId);
                SkillNodeData fromNode = _tree.GetNode(edge.FromNodeId);
                if (toNode.Kind != KindFilter.Value && fromNode.Kind != KindFilter.Value)
                {
                    lineColor.A *= 0.32f;
                    glow = false;
                }
            }

            if (glow)
            {
                DrawLine(fromPos, toPos, new Color(lineColor.R, lineColor.G, lineColor.B, 0.24f), width * 2.5f, true);
            }
            DrawLine(fromPos, toPos, lineColor, width, true);
        }

        // 3. Draw every node medallion, status icon, level pill, and label
        foreach (SkillNodeData n in _tree.Nodes)
        {
            Vector2 pos = positions[n.Id];
            DrawSkillNode(n, pos);
        }
    }

    private void DrawBranchWatermark(Vector2 center, float maxRadius, float angleDeg, float rFactor, string text, Color color)
    {
        if (_labelFont == null) return;
        float rad = Mathf.DegToRad(angleDeg);
        Vector2 p = center + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * (maxRadius * rFactor);
        int fontSize = Mathf.Clamp(Mathf.RoundToInt(13 * Zoom), 10, 18);
        Vector2 sz = _labelFont.GetStringSize(text, HorizontalAlignment.Center, -1, fontSize);
        DrawString(_labelFont, p - new Vector2(sz.X * 0.5f, -sz.Y * 0.35f), text, HorizontalAlignment.Left, -1, fontSize, color);
    }

    private void DrawSkillNode(SkillNodeData node, Vector2 pos)
    {
        if (_state == null || _evaluator == null) return;

        int lv = _state.GetLevel(node.Id);
        bool allocated = lv > 0;
        bool maxed = lv >= node.MaxLevel;
        bool excluded = _evaluator.IsExcludedBySibling(node.Id);
        bool canAlloc = !excluded && _evaluator.CanAllocate(node.Id);
        bool selected = node.Id == SelectedNodeId;
        bool hovered = node.Id == _hoveredNodeId;

        bool dimmedByFilter = KindFilter.HasValue && node.Kind != KindFilter.Value;
        float alphaMul = dimmedByFilter ? 0.28f : 1.0f;

        float radius = GetNodeRadius(node.Kind);
        Color branchAccent = GetBranchColor(node.Branch, node.Kind);

        Color fillColor;
        Color borderColor;
        if (allocated)
        {
            fillColor = branchAccent.Darkened(0.55f);
            fillColor.A = 0.96f;
            borderColor = maxed
                ? new Color(1.0f, 0.86f, 0.44f, 1.0f)
                : branchAccent.Lightened(0.25f);
        }
        else if (excluded)
        {
            fillColor = new Color(0.11f, 0.10f, 0.13f, 0.92f);
            borderColor = new Color(0.45f, 0.24f, 0.26f, 0.78f);
        }
        else if (canAlloc)
        {
            fillColor = new Color(0.14f, 0.15f, 0.22f, 0.95f);
            borderColor = new Color(0.90f, 0.78f, 0.46f, 0.92f);
        }
        else
        {
            fillColor = new Color(0.09f, 0.10f, 0.15f, 0.90f);
            borderColor = new Color(0.32f, 0.35f, 0.44f, 0.72f);
        }

        if (dimmedByFilter)
        {
            fillColor = Desaturate(fillColor, alphaMul);
            borderColor = Desaturate(borderColor, alphaMul);
        }

        // Outer glow / selection ring
        if (selected)
        {
            DrawArc(pos, radius + 6.0f * Zoom, 0, Mathf.Tau, 48, new Color(1.0f, 0.92f, 0.62f, 0.95f * alphaMul), 2.5f * Zoom, true);
        }
        else if (hovered)
        {
            DrawArc(pos, radius + 4.5f * Zoom, 0, Mathf.Tau, 48, new Color(0.95f, 0.88f, 0.68f, 0.65f * alphaMul), 1.8f * Zoom, true);
        }

        if (allocated && !dimmedByFilter)
        {
            DrawCircle(pos, radius + 4.0f * Zoom, new Color(branchAccent.R, branchAccent.G, branchAccent.B, 0.20f));
        }

        // Main node shape: Diamond for Evolution, Hexagon for Bridge, Circle for Core/Active/Passive
        if (node.Kind == SkillNodeKind.Evolution)
        {
            DrawPolygonNode(pos, radius * 1.12f, 4, Mathf.Pi * 0.25f, fillColor, borderColor, 2.4f * Zoom);
        }
        else if (node.Kind == SkillNodeKind.Bridge)
        {
            DrawPolygonNode(pos, radius * 1.08f, 6, 0.0f, fillColor, borderColor, 2.4f * Zoom);
        }
        else
        {
            DrawCircle(pos, radius, fillColor);
            DrawArc(pos, radius, 0, Mathf.Tau, 40, borderColor, (node.Kind == SkillNodeKind.Core ? 3.2f : 2.3f) * Zoom, true);
            if (node.Kind == SkillNodeKind.Core || node.Kind == SkillNodeKind.Active)
            {
                DrawArc(pos, radius - 4.0f * Zoom, 0, Mathf.Tau, 36, new Color(borderColor.R, borderColor.G, borderColor.B, borderColor.A * 0.45f), 1.2f * Zoom, true);
            }
        }

        // Vector emblem or lock/exclusive icon inside node
        Color iconColor = allocated
            ? new Color(1.0f, 0.95f, 0.82f, alphaMul)
            : (canAlloc ? new Color(0.86f, 0.82f, 0.72f, 0.85f * alphaMul) : new Color(0.45f, 0.48f, 0.56f, 0.72f * alphaMul));

        if (excluded)
        {
            float s = radius * 0.38f;
            Color xCol = new Color(0.86f, 0.34f, 0.34f, 0.90f * alphaMul);
            DrawLine(pos + new Vector2(-s, -s), pos + new Vector2(s, s), xCol, 2.4f * Zoom, true);
            DrawLine(pos + new Vector2(s, -s), pos + new Vector2(-s, s), xCol, 2.4f * Zoom, true);
        }
        else if (!allocated && !canAlloc)
        {
            DrawPadlockIcon(pos, radius * 0.42f, iconColor);
        }
        else
        {
            DrawNodeEmblem(node, pos, radius * 0.46f, iconColor);
        }

        if (_labelFont == null)
        {
            return;
        }

        // Active slot pill (Q / E / R) above Active nodes
        if (node.Slot != SkillSlot.None)
        {
            string slotKey = SkillDisplayText.SlotName(node.Slot);
            int slotFs = Mathf.Clamp(Mathf.RoundToInt(11 * Zoom), 9, 15);
            Vector2 pillPos = pos + new Vector2(0.0f, -radius - 10.0f * Zoom);
            float pw = 20.0f * Zoom;
            float ph = 15.0f * Zoom;
            DrawRect(new Rect2(pillPos.X - pw * 0.5f, pillPos.Y - ph * 0.5f, pw, ph), new Color(0.10f, 0.11f, 0.18f, 0.92f * alphaMul), true);
            DrawRect(new Rect2(pillPos.X - pw * 0.5f, pillPos.Y - ph * 0.5f, pw, ph), borderColor, false, 1.2f);
            Vector2 sSz = _labelFont.GetStringSize(slotKey, HorizontalAlignment.Center, -1, slotFs);
            DrawString(_labelFont, pillPos + new Vector2(-sSz.X * 0.5f, sSz.Y * 0.32f), slotKey, HorizontalAlignment.Left, -1, slotFs, new Color(1.0f, 0.92f, 0.68f, alphaMul));
        }

        // Level badge (e.g., 3/3) tucked at lower edge
        string lvText = $"{lv}/{node.MaxLevel}";
        int lvFs = Mathf.Clamp(Mathf.RoundToInt(11 * Zoom), 9, 15);
        Vector2 lvSz = _labelFont.GetStringSize(lvText, HorizontalAlignment.Center, -1, lvFs);
        Vector2 badgePos = pos + new Vector2(0.0f, radius + 7.0f * Zoom);
        float bw = lvSz.X + 10.0f * Zoom;
        float bh = lvSz.Y + 2.0f * Zoom;
        Color badgeBg = allocated ? new Color(0.16f, 0.13f, 0.08f, 0.95f * alphaMul) : new Color(0.08f, 0.09f, 0.14f, 0.90f * alphaMul);
        DrawRect(new Rect2(badgePos.X - bw * 0.5f, badgePos.Y - bh * 0.5f, bw, bh), badgeBg, true);
        DrawRect(new Rect2(badgePos.X - bw * 0.5f, badgePos.Y - bh * 0.5f, bw, bh), borderColor, false, 1.0f);
        Color lvCol = maxed ? new Color(1.0f, 0.88f, 0.45f, alphaMul) : new Color(0.92f, 0.92f, 0.94f, alphaMul);
        DrawString(_labelFont, badgePos + new Vector2(-lvSz.X * 0.5f, lvSz.Y * 0.32f), lvText, HorizontalAlignment.Left, -1, lvFs, lvCol);

        // Short Korean display name under level badge
        string shortName = GetCompactNodeName(node);
        int nameFs = Mathf.Clamp(Mathf.RoundToInt(12 * Zoom), 9, 16);
        Vector2 nameSz = _labelFont.GetStringSize(shortName, HorizontalAlignment.Center, -1, nameFs);
        Vector2 namePos = pos + new Vector2(0.0f, radius + bh + 11.0f * Zoom);
        DrawString(_labelFont, namePos + new Vector2(-nameSz.X * 0.5f + 1.0f, 1.0f), shortName, HorizontalAlignment.Left, -1, nameFs, new Color(0, 0, 0, 0.78f * alphaMul));
        DrawString(_labelFont, namePos + new Vector2(-nameSz.X * 0.5f, 0.0f), shortName, HorizontalAlignment.Left, -1, nameFs, new Color(0.96f, 0.94f, 0.88f, alphaMul));
    }

    private void DrawPolygonNode(Vector2 center, float radius, int sides, float rotOffset, Color fill, Color border, float borderWidth)
    {
        var pts = new Vector2[sides];
        for (int i = 0; i < sides; i++)
        {
            float a = rotOffset + i * Mathf.Tau / sides;
            pts[i] = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
        }
        DrawColoredPolygon(pts, fill);
        var closed = new Vector2[sides + 1];
        Array.Copy(pts, closed, sides);
        closed[sides] = pts[0];
        DrawPolyline(closed, border, borderWidth, true);
    }

    private void DrawPadlockIcon(Vector2 pos, float s, Color col)
    {
        DrawArc(pos + new Vector2(0, -s * 0.35f), s * 0.45f, Mathf.Pi, Mathf.Tau, 16, col, 1.8f * Zoom, true);
        DrawRect(new Rect2(pos.X - s * 0.65f, pos.Y - s * 0.25f, s * 1.3f, s * 1.05f), col, false, 1.8f * Zoom);
    }

    private void DrawNodeEmblem(SkillNodeData node, Vector2 pos, float s, Color col)
    {
        float w = 2.0f * Zoom;
        switch (node.Kind)
        {
            case SkillNodeKind.Core:
                // 4-point Fronteris star crest
                DrawLine(pos + new Vector2(0, -s), pos + new Vector2(0, s), col, w, true);
                DrawLine(pos + new Vector2(-s, 0), pos + new Vector2(s, 0), col, w, true);
                DrawCircle(pos, s * 0.28f, col);
                break;

            case SkillNodeKind.Evolution:
                // Radiating diamond star
                DrawLine(pos + new Vector2(-s, 0), pos + new Vector2(0, -s), col, w, true);
                DrawLine(pos + new Vector2(0, -s), pos + new Vector2(s, 0), col, w, true);
                DrawLine(pos + new Vector2(s, 0), pos + new Vector2(0, s), col, w, true);
                DrawLine(pos + new Vector2(0, s), pos + new Vector2(-s, 0), col, w, true);
                DrawCircle(pos, s * 0.26f, col);
                break;

            case SkillNodeKind.Bridge:
                // Dual interlocking rings (fusion symbol)
                DrawArc(pos + new Vector2(-s * 0.35f, 0), s * 0.50f, 0, Mathf.Tau, 20, col, w, true);
                DrawArc(pos + new Vector2(s * 0.35f, 0), s * 0.50f, 0, Mathf.Tau, 20, col, w, true);
                break;

            default:
                if (node.Branch == SkillBranch.Attack)
                {
                    // Diagonal blade + slash arc
                    DrawLine(pos + new Vector2(-s * 0.8f, s * 0.8f), pos + new Vector2(s * 0.8f, -s * 0.8f), col, w, true);
                    DrawArc(pos, s * 0.72f, -Mathf.Pi * 0.75f, Mathf.Pi * 0.25f, 16, col, w * 0.85f, true);
                }
                else if (node.Branch == SkillBranch.Mobility)
                {
                    // Double wind chevron >>
                    DrawLine(pos + new Vector2(-s * 0.7f, -s * 0.55f), pos + new Vector2(0, 0), col, w, true);
                    DrawLine(pos + new Vector2(0, 0), pos + new Vector2(-s * 0.7f, s * 0.55f), col, w, true);
                    DrawLine(pos + new Vector2(0, -s * 0.55f), pos + new Vector2(s * 0.7f, 0), col, w, true);
                    DrawLine(pos + new Vector2(s * 0.7f, 0), pos + new Vector2(0, s * 0.55f), col, w, true);
                }
                else
                {
                    // Shield crest
                    Vector2[] shield =
                    {
                        pos + new Vector2(-s * 0.72f, -s * 0.65f),
                        pos + new Vector2(s * 0.72f, -s * 0.65f),
                        pos + new Vector2(s * 0.64f, s * 0.15f),
                        pos + new Vector2(0, s * 0.85f),
                        pos + new Vector2(-s * 0.64f, s * 0.15f),
                        pos + new Vector2(-s * 0.72f, -s * 0.65f),
                    };
                    DrawPolyline(shield, col, w, true);
                }
                break;
        }
    }

    private string? FindNodeAt(Vector2 localPos)
    {
        if (_tree == null) return null;
        Vector2 center = Size * 0.5f + PanOffset;
        float maxRadius = MathF.Min(Size.X, Size.Y) * 0.41f * Zoom;

        string? closest = null;
        float bestDist = float.MaxValue;
        foreach (SkillNodeData n in _tree.Nodes)
        {
            Vector2 p = GetNodePosition(n, center, maxRadius);
            float hitR = GetNodeRadius(n.Kind) + 6.0f * Zoom;
            float dist = p.DistanceTo(localPos);
            if (dist <= hitR && dist < bestDist)
            {
                bestDist = dist;
                closest = n.Id;
            }
        }
        return closest;
    }

    private static Vector2 GetNodePosition(SkillNodeData node, Vector2 center, float maxRadius)
    {
        float rad = Mathf.DegToRad(node.AngleDeg);
        return center + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * (node.RadiusNorm * maxRadius);
    }

    private float GetNodeRadius(SkillNodeKind kind) => kind switch
    {
        SkillNodeKind.Core => 29.0f * Zoom,
        SkillNodeKind.Active => 24.0f * Zoom,
        SkillNodeKind.Evolution => 23.0f * Zoom,
        SkillNodeKind.Bridge => 22.0f * Zoom,
        _ => 19.0f * Zoom,
    };

    private static Color GetBranchColor(SkillBranch branch, SkillNodeKind kind)
    {
        if (kind == SkillNodeKind.Core) return new Color(0.95f, 0.79f, 0.42f, 1.0f);
        if (kind == SkillNodeKind.Bridge) return new Color(0.90f, 0.64f, 0.96f, 1.0f);
        return branch switch
        {
            SkillBranch.Attack => new Color(0.92f, 0.37f, 0.34f, 1.0f),
            SkillBranch.Mobility => new Color(0.30f, 0.82f, 0.66f, 1.0f),
            SkillBranch.Defense => new Color(0.42f, 0.67f, 0.96f, 1.0f),
            _ => new Color(0.86f, 0.74f, 0.44f, 1.0f),
        };
    }

    private static Color Desaturate(Color c, float alphaMul)
    {
        float lum = c.R * 0.299f + c.G * 0.587f + c.B * 0.114f;
        return new Color(
            Mathf.Lerp(c.R, lum, 0.75f),
            Mathf.Lerp(c.G, lum, 0.75f),
            Mathf.Lerp(c.B, lum, 0.75f),
            c.A * alphaMul
        );
    }

    private static string GetCompactNodeName(SkillNodeData node)
    {
        if (node.Kind == SkillNodeKind.Core) return "서약";
        return node.DisplayName
            .Replace("진화 A: ", "진화A ")
            .Replace("진화 B: ", "진화B ")
            .Replace("융합: ", "융합 ");
    }
}
