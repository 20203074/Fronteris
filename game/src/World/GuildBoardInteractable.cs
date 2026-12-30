#nullable enable
using Godot;

namespace Fronteris.World;

/// <summary>
/// Interactive Adventurer's Guild Quest Board standing in Central Capital's Guild Hall Plaza.
/// Shows a subtle floating pixel '!' (available requests) or '?' (ready to turn in) overhead mark.
/// </summary>
public partial class GuildBoardInteractable : Node3D, IWorldInteractable, IWorldStateRestorable
{
    [Export] public float InteractRadius { get; set; } = 3.2f;

    private Label3D? _markerLabel;
    private WorldProgressState? _progress;
    private float _bobTimer;

    public Vector3 GetInteractWorldPosition() => GlobalPosition;
    public float GetInteractRadius() => InteractRadius;
    public bool CanInteract(WorldProgressState progress) => true;

    public string GetPromptText(WorldProgressState progress)
    {
        string mark = progress.GetOverheadMarkerForBoard();
        return mark == "?"
            ? "[F] 모험가 길드 의뢰 게시판 (완료 보고 가능!)"
            : "[F] 모험가 길드 의뢰 게시판 살펴보기";
    }

    public override void _Ready()
    {
        AddToGroup("world_interactables");

        var font = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 800,
        };

        _markerLabel = new Label3D
        {
            Name = "BoardQuestMarker",
            Text = "!",
            Font = font,
            FontSize = 44,
            OutlineSize = 11,
            PixelSize = 0.0086f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            Modulate = new Color(1.0f, 0.86f, 0.32f, 0.96f),
            OutlineModulate = new Color(0.08f, 0.05f, 0.04f, 0.98f),
            Position = new Vector3(0.0f, 3.65f, 0.0f),
        };
        AddChild(_markerLabel);
    }

    public override void _Process(double delta)
    {
        if (_markerLabel == null || !_markerLabel.Visible) return;
        _bobTimer += (float)delta;
        float stepped = Mathf.Floor(_bobTimer * 4.0f) / 4.0f;
        float dy = (Mathf.Sin(stepped * 3.6f) > 0.0f) ? 0.08f : 0.0f;
        _markerLabel.Position = new Vector3(0.0f, 3.65f + dy, 0.0f);
    }

    public void BindAndRestore(WorldTransitionManager manager, WorldProgressState progress)
    {
        if (_progress != null) _progress.StateChanged -= RefreshMarker;
        _progress = progress;
        _progress.StateChanged += RefreshMarker;
        RefreshMarker();
    }

    public override void _ExitTree()
    {
        if (_progress != null) _progress.StateChanged -= RefreshMarker;
    }

    private void RefreshMarker()
    {
        if (_markerLabel == null || _progress == null) return;
        string mark = _progress.GetOverheadMarkerForBoard();
        _markerLabel.Visible = !string.IsNullOrEmpty(mark);
        if (_markerLabel.Visible)
        {
            _markerLabel.Text = mark;
            _markerLabel.Modulate = mark == "?"
                ? new Color(0.46f, 0.95f, 1.0f, 1.0f)
                : new Color(1.0f, 0.86f, 0.32f, 0.96f);
        }
    }

    public void Interact(WorldTransitionManager manager)
    {
        manager.OpenGuildBoardOverlay();
    }
}
