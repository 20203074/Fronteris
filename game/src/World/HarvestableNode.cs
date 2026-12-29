#nullable enable
using Fronteris.Lookdev;
using Fronteris.Vfx;
using Godot;

namespace Fronteris.World;

/// <summary>
/// Hot-swappable resource gathering node (wood stump / stone cluster).
/// Can be harvested either via [F] interaction OR via J/Q combat attacks.
/// Permanently records harvested state in WorldProgressState.HarvestedNodeIds.
/// </summary>
public partial class HarvestableNode : StaticBody3D, IWorldInteractable, IDamageableTarget, IWorldStateRestorable
{
    [Export] public string NodeId { get; set; } = "glade_wood_01";
    [Export] public string ResourceId { get; set; } = WorldProgressState.ResourceWood;
    [Export] public int YieldAmount { get; set; } = 2;
    [Export] public float InteractRadius { get; set; } = 2.0f;

    public bool IsHarvested { get; private set; }

    private WorldSpriteVisual? _visual;
    private CollisionShape3D? _collider;
    private WorldTransitionManager? _manager;
    private WorldProgressState? _progress;
    private Font? _popupFont;

    public Vector3 GetInteractWorldPosition() => GlobalPosition;
    public float GetInteractRadius() => InteractRadius;
    public bool CanInteract(WorldProgressState progress) => !IsHarvested && !progress.IsHarvested(NodeId);
    public Vector3 GetTargetWorldPosition() => GlobalPosition;
    public ulong GetTargetInstanceId() => GetInstanceId();

    public string GetPromptText(WorldProgressState progress)
    {
        string label = ResourceId == WorldProgressState.ResourceStone ? "석재 채집" : "목재 채집";
        return $"[F / J] {label} (+{YieldAmount})";
    }

    public override void _Ready()
    {
        AddToGroup("world_interactables");
        AddToGroup(SkillTargetDummy.TargetGroup);

        _popupFont = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 700,
        };

        _collider = GetNodeOrNull<CollisionShape3D>("CollisionShape3D");
        if (_collider == null)
        {
            _collider = new CollisionShape3D
            {
                Name = "CollisionShape3D",
                Shape = new CylinderShape3D { Radius = 0.42f, Height = 0.72f },
                Position = new Vector3(0.0f, 0.36f, 0.0f),
            };
            AddChild(_collider);
        }

        Node3D? visualRoot = GetNodeOrNull<Node3D>("VisualRoot");
        if (visualRoot == null)
        {
            visualRoot = new Node3D { Name = "VisualRoot" };
            AddChild(visualRoot);
        }

        _visual = visualRoot.GetNodeOrNull<WorldSpriteVisual>("SpriteVisual");
        if (_visual == null)
        {
            string spritePath = ResourceId == WorldProgressState.ResourceStone
                ? "res://assets/sprites/props/harvest_stone.png"
                : "res://assets/sprites/props/harvest_wood.png";
            _visual = new WorldSpriteVisual
            {
                Name = "SpriteVisual",
                DirectSpritePath = spritePath,
                PixelSizeOverride = 0.0126f,
                PlaceholderColor = ResourceId == WorldProgressState.ResourceStone
                    ? new Color(0.58f, 0.62f, 0.68f, 1.0f)
                    : new Color(0.58f, 0.40f, 0.24f, 1.0f),
                EnableContactShadow = true,
                ContactShadowPixelSize = 0.022f,
            };
            visualRoot.AddChild(_visual);
        }
    }

    public void BindAndRestore(WorldTransitionManager manager, WorldProgressState progress)
    {
        _manager = manager;
        _progress = progress;
        if (progress.IsHarvested(NodeId))
        {
            SetHarvestedVisualState();
        }
    }

    public void Interact(WorldTransitionManager manager)
    {
        _manager = manager;
        _progress = manager.Progress;
        ExecuteHarvest();
    }

    public void TakeHit(int damage, Vector3 hitFromWorldPos, Color accentColor, bool isStagger = false)
    {
        if (IsHarvested) return;
        _visual?.TriggerHitFlash(Colors.White, 0.08f);
        ExecuteHarvest();
    }

    private void ExecuteHarvest()
    {
        if (IsHarvested) return;
        bool ok = _progress == null || _progress.TryHarvestNode(NodeId, ResourceId, YieldAmount);
        if (!ok)
        {
            SetHarvestedVisualState();
            return;
        }

        string label = WorldProgressState.GetResourceDisplayName(ResourceId);
        PixelfxLibrary.SpawnOneShot(GetParent() ?? this, "combat", "gather_burst", GlobalPosition + new Vector3(0.0f, 0.45f, 0.0f), pixelSize: 0.014f, billboard: true);
        SpawnGatherPopup($"+{YieldAmount} {label}", ResourceId == WorldProgressState.ResourceStone
            ? new Color(0.76f, 0.88f, 1.0f, 1.0f)
            : new Color(0.98f, 0.82f, 0.46f, 1.0f));
        _manager?.ShowToast($"{label} +{YieldAmount} 채집");
        SetHarvestedVisualState();
    }

    private void SetHarvestedVisualState()
    {
        IsHarvested = true;
        RemoveFromGroup(SkillTargetDummy.TargetGroup);
        if (_collider != null) _collider.Disabled = true;
        if (_visual != null) _visual.Visible = false;
    }

    private void SpawnGatherPopup(string text, Color color)
    {
        var lbl = new Label3D
        {
            Text = text,
            Font = _popupFont,
            FontSize = 34,
            OutlineSize = 8,
            Modulate = color,
            OutlineModulate = new Color(0.05f, 0.04f, 0.08f, 0.96f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            PixelSize = 0.0080f,
            TopLevel = true,
        };
        AddChild(lbl);
        Vector3 start = GlobalPosition + new Vector3(0.32f, 1.15f, 0.0f);
        lbl.GlobalPosition = start;

        Tween tw = CreateTween();
        tw.SetParallel(true);
        tw.TweenProperty(lbl, "global_position", start + new Vector3(0.0f, 0.72f, 0.0f), 0.72f)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tw.TweenProperty(lbl, "modulate:a", 0.0f, 0.40f).SetDelay(0.32f);
        tw.Chain().TweenCallback(Callable.From(() => lbl.QueueFree()));
    }
}
