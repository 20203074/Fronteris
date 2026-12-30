#nullable enable
using Godot;

namespace Fronteris.World;

/// <summary>
/// Hot-swappable NPC slot supporting optional Direct Short Story Quests:
/// - Displays a crisp stepped pixel '!' (quest available) or '?' (turn-in ready) marker when QuestGiverId is set.
/// - Zero forced dialogue walls: opens clean GuildQuestOverlay only when player approaches and presses [F].
/// </summary>
public partial class WorldNpcActor : StaticBody3D, IWorldInteractable, IWorldStateRestorable
{
    [Export] public string NpcId { get; set; } = "town_artisan";
    [Export] public string DisplayName { get; set; } = "마을 목수";
    [Export] public string QuestGiverId { get; set; } = string.Empty;
    [Export] public string HintWhenUnbuilt { get; set; } = "광장의 빈 터에서 [F]로 시설을 직접 세울 수 있습니다.";
    [Export] public string HintWhenBuilt { get; set; } = "광장에 불이 켜지니 마을이 살아나는군요.";
    [Export] public float InteractRadius { get; set; } = 2.45f;
    [Export] public float PixelSizeOverride { get; set; } = 0.0138f;

    public WorldSpriteVisual? Visual => _visual;

    private WorldSpriteVisual? _visual;
    private WorldProgressState? _progress;
    private Label3D? _bubbleIcon;
    private Font? _uiFont;
    private float _bobTimer;

    public Vector3 GetInteractWorldPosition() => GlobalPosition;
    public float GetInteractRadius() => InteractRadius;
    public bool CanInteract(WorldProgressState progress) => true;

    public string GetPromptText(WorldProgressState progress)
    {
        if (!string.IsNullOrWhiteSpace(QuestGiverId))
        {
            string m = progress.GetOverheadMarkerForNpc(QuestGiverId);
            if (m == "?") return $"[F] {DisplayName} (의뢰 보고)";
            if (m == "!") return $"[F] {DisplayName} (의뢰 이야기 듣기)";
        }
        return $"[F] {DisplayName}";
    }

    public override void _Ready()
    {
        AddToGroup("world_interactables");

        _uiFont = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 800,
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

        _bubbleIcon = new Label3D
        {
            Name = "DiegeticBubble",
            Text = "···",
            Font = _uiFont,
            FontSize = 30,
            OutlineSize = 8,
            PixelSize = 0.0076f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            Modulate = new Color(0.98f, 0.90f, 0.62f, 0.94f),
            OutlineModulate = new Color(0.07f, 0.06f, 0.10f, 0.98f),
            Position = new Vector3(0.0f, 1.54f, 0.0f),
        };
        AddChild(_bubbleIcon);
    }

    public override void _Process(double delta)
    {
        if (_bubbleIcon == null || !_bubbleIcon.Visible) return;
        _bobTimer += (float)delta;
        float stepped = Mathf.Floor(_bobTimer * 4.0f) / 4.0f;
        float dy = (Mathf.Sin(stepped * 3.4f) > 0.0f) ? 0.05f : 0.0f;
        _bubbleIcon.Position = new Vector3(0.0f, 1.54f + dy, 0.0f);
    }

    public void BindAndRestore(WorldTransitionManager manager, WorldProgressState progress)
    {
        if (_progress != null) _progress.StateChanged -= RefreshBubble;
        _progress = progress;
        _progress.StateChanged += RefreshBubble;
        RefreshBubble();
    }

    public override void _ExitTree()
    {
        if (_progress != null) _progress.StateChanged -= RefreshBubble;
    }

    private void RefreshBubble()
    {
        if (_bubbleIcon == null || _progress == null) return;
        if (!string.IsNullOrWhiteSpace(QuestGiverId))
        {
            string m = _progress.GetOverheadMarkerForNpc(QuestGiverId);
            if (!string.IsNullOrEmpty(m))
            {
                _bubbleIcon.Visible = true;
                _bubbleIcon.Text = m;
                _bubbleIcon.FontSize = 38;
                _bubbleIcon.Modulate = m == "?"
                    ? new Color(0.46f, 0.95f, 1.0f, 1.0f)
                    : new Color(1.0f, 0.86f, 0.30f, 1.0f);
                return;
            }
            _bubbleIcon.Visible = false;
            return;
        }

        _bubbleIcon.Visible = true;
        _bubbleIcon.FontSize = 26;
        _bubbleIcon.Text = _progress.BuiltStructures.Count > 0 ? "★" : "···";
        _bubbleIcon.Modulate = new Color(0.98f, 0.90f, 0.62f, 0.92f);
    }

    public void Interact(WorldTransitionManager manager)
    {
        if (!string.IsNullOrWhiteSpace(QuestGiverId))
        {
            manager.OpenNpcQuestOverlay(QuestGiverId);
            return;
        }

        string hint = manager.Progress.BuiltStructures.Count > 0 ? HintWhenBuilt : HintWhenUnbuilt;
        manager.ShowToast($"{DisplayName}: {hint}", 3.0f);
    }
}
