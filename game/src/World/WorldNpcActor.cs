#nullable enable
using Godot;

namespace Fronteris.World;

/// <summary>
/// Minimal-story hot-swappable NPC slot.
/// Zero long dialogue walls: displays only a tiny pixel icon bubble nearby and a 1-line functional hint on [F].
/// </summary>
public partial class WorldNpcActor : StaticBody3D, IWorldInteractable, IWorldStateRestorable
{
    [Export] public string NpcId { get; set; } = "town_artisan";
    [Export] public string DisplayName { get; set; } = "마을 목수";
    [Export] public string HintWhenUnbuilt { get; set; } = "광장의 빈 터에서 [F]로 시설을 직접 세울 수 있습니다.";
    [Export] public string HintWhenBuilt { get; set; } = "광장에 불이 켜지니 마을이 살아나는군요.";
    [Export] public float InteractRadius { get; set; } = 2.25f;
    [Export] public float PixelSizeOverride { get; set; } = 0.0138f;

    public WorldSpriteVisual? Visual => _visual;

    private WorldSpriteVisual? _visual;
    private Label3D? _bubbleIcon;
    private Font? _uiFont;
    private float _bobTimer;

    public Vector3 GetInteractWorldPosition() => GlobalPosition;
    public float GetInteractRadius() => InteractRadius;
    public bool CanInteract(WorldProgressState progress) => true;
    public string GetPromptText(WorldProgressState progress) => $"[F] {DisplayName}";

    public override void _Ready()
    {
        AddToGroup("world_interactables");

        _uiFont = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 700,
        };

        if (GetNodeOrNull<CollisionShape3D>("CollisionShape3D") == null)
        {
            AddChild(new CollisionShape3D
            {
                Name = "CollisionShape3D",
                Shape = new CapsuleShape3D { Radius = 0.30f, Height = 1.0f },
                Position = new Vector3(0.0f, 0.50f, 0.0f),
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
                EntityCategory = "npcs",
                EntityId = NpcId,
                PixelSizeOverride = PixelSizeOverride,
                PlaceholderColor = new Color(0.76f, 0.54f, 0.36f, 1.0f),
                EnableContactShadow = true,
            };
            visualRoot.AddChild(_visual);
        }

        // Tiny diegetic overhead pixel icon bubble (never a long dialogue wall)
        _bubbleIcon = new Label3D
        {
            Name = "DiegeticBubble",
            Text = "···",
            Font = _uiFont,
            FontSize = 26,
            OutlineSize = 7,
            PixelSize = 0.0072f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            Modulate = new Color(0.98f, 0.90f, 0.62f, 0.92f),
            OutlineModulate = new Color(0.07f, 0.06f, 0.10f, 0.96f),
            Position = new Vector3(0.0f, 1.48f, 0.0f),
        };
        AddChild(_bubbleIcon);
    }

    public override void _Process(double delta)
    {
        if (_bubbleIcon == null) return;
        // Crisp 4fps stepped pixel bob for tiny icon bubble
        _bobTimer += (float)delta;
        float stepped = Mathf.Floor(_bobTimer * 4.0f) / 4.0f;
        float dy = (Mathf.Sin(stepped * 3.0f) > 0.0f) ? 0.04f : 0.0f;
        _bubbleIcon.Position = new Vector3(0.0f, 1.48f + dy, 0.0f);
    }

    public void BindAndRestore(WorldTransitionManager manager, WorldProgressState progress)
    {
        if (_bubbleIcon != null)
        {
            _bubbleIcon.Text = progress.BuiltStructures.Count > 0 ? "★" : "···";
        }
    }

    public void Interact(WorldTransitionManager manager)
    {
        string hint = manager.Progress.BuiltStructures.Count > 0 ? HintWhenBuilt : HintWhenUnbuilt;
        manager.ShowToast($"{DisplayName}: {hint}", 3.0f);
    }
}
