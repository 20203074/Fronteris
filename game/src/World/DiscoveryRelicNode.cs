#nullable enable
using Godot;

namespace Fronteris.World;

/// <summary>
/// Diegetic exploration stele/relic node (e.g., hidden forest seal).
/// Grants relic + landmark discovery with radiant pillar light feedback (no verbose exposition).
/// </summary>
public partial class DiscoveryRelicNode : StaticBody3D, IWorldInteractable, IWorldStateRestorable
{
    [Export] public string RelicId { get; set; } = WorldGraphData.RelicForestSeal;
    [Export] public string RelicDisplayName { get; set; } = "숲의 인장";
    [Export] public string LandmarkId { get; set; } = "plains_hidden_forest";
    [Export] public float InteractRadius { get; set; } = 2.3f;

    public bool IsCollected { get; private set; }

    private WorldSpriteVisual? _visual;
    private OmniLight3D? _auraLight;
    private Label3D? _hintLabel;

    public Vector3 GetInteractWorldPosition() => GlobalPosition;
    public float GetInteractRadius() => InteractRadius;
    public bool CanInteract(WorldProgressState progress) => !IsCollected && !progress.HasRelic(RelicId);
    public string GetPromptText(WorldProgressState progress) => $"[F] {RelicDisplayName} 획득";

    public override void _Ready()
    {
        AddToGroup("world_interactables");

        if (GetNodeOrNull<CollisionShape3D>("CollisionShape3D") == null)
        {
            AddChild(new CollisionShape3D
            {
                Name = "CollisionShape3D",
                Shape = new CylinderShape3D { Radius = 0.42f, Height = 1.25f },
                Position = new Vector3(0.0f, 0.62f, 0.0f),
            });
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
            _visual = new WorldSpriteVisual
            {
                Name = "SpriteVisual",
                DirectSpritePath = "res://assets/sprites/props/relic_stele.png",
                PixelSizeOverride = 0.0155f,
                PlaceholderColor = new Color(0.38f, 0.88f, 0.72f, 1.0f),
                EnableContactShadow = true,
                ContactShadowPixelSize = 0.025f,
            };
            visualRoot.AddChild(_visual);
        }

        _auraLight = new OmniLight3D
        {
            Name = "RelicAuraLight",
            Position = new Vector3(0.0f, 1.15f, 0.0f),
            LightColor = new Color(0.36f, 0.96f, 0.78f, 1.0f),
            LightEnergy = 2.4f,
            OmniRange = 6.2f,
            ShadowEnabled = false,
        };
        AddChild(_auraLight);

        var font = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 700,
        };
        _hintLabel = new Label3D
        {
            Text = "✦ 고대 석비",
            Font = font,
            FontSize = 22,
            OutlineSize = 6,
            PixelSize = 0.0068f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Position = new Vector3(0.0f, 1.85f, 0.0f),
            Modulate = new Color(0.66f, 1.0f, 0.86f, 0.95f),
            OutlineModulate = new Color(0.04f, 0.08f, 0.08f, 0.96f),
        };
        AddChild(_hintLabel);
    }

    public void BindAndRestore(WorldTransitionManager manager, WorldProgressState progress)
    {
        if (progress.HasRelic(RelicId))
        {
            ApplyCollectedState();
        }
    }

    public void Interact(WorldTransitionManager manager)
    {
        if (IsCollected) return;
        if (manager.Progress.TryCollectRelic(RelicId, LandmarkId))
        {
            ApplyCollectedState();
            SpawnLightPillar();
            manager.ShowToast($"{RelicDisplayName} 획득! (산길 관문 · 유적 포탈 개방 가능)", 3.2f);
        }
    }

    private void ApplyCollectedState()
    {
        IsCollected = true;
        if (_auraLight != null) _auraLight.LightEnergy = 0.55f;
        if (_hintLabel != null) _hintLabel.Text = "✓ 숲의 인장 회수됨";
    }

    private void SpawnLightPillar()
    {
        var mat = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.42f, 1.0f, 0.82f, 0.55f),
            EmissionEnabled = true,
            Emission = new Color(0.45f, 1.0f, 0.85f, 1.0f),
            EmissionEnergyMultiplier = 2.6f,
        };
        var pillar = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.35f, BottomRadius = 0.52f, Height = 5.5f, Material = mat },
            Position = new Vector3(0.0f, 2.75f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(pillar);

        Tween tw = CreateTween();
        tw.TweenProperty(pillar, "scale", new Vector3(1.6f, 1.15f, 1.6f), 0.75f);
        tw.Parallel().TweenProperty(mat, "albedo_color:a", 0.0f, 0.75f);
        tw.TweenCallback(Callable.From(() => pillar.QueueFree()));
    }
}
