#nullable enable
using Fronteris.Vfx;
using Godot;

namespace Fronteris.World;

/// <summary>
/// Starter Town hub construction plot.
/// - Proximity-only 3D plot label (hidden until player approaches within 3.5m -> zero clipped edge text!)
/// - Anti-clipping player push-out before spawning built prefab + colliders
/// - Spawns patch-gg/pixelfx gather_burst construction puff on completion
/// </summary>
public partial class HubBuildSlot : Node3D, IWorldInteractable, IWorldStateRestorable
{
    [Export] public string SlotId { get; set; } = "town_hub_campfire";
    [Export] public string DisplayName { get; set; } = "광장 모닥불 휴식터";
    [Export] public int WoodCost { get; set; } = 2;
    [Export] public int StoneCost { get; set; } = 0;
    [Export(PropertyHint.File, "*.tscn")] public string BuiltPrefabPath { get; set; } = "res://scenes/world/props/hub_plaza_campfire.tscn";
    [Export] public float InteractRadius { get; set; } = 2.4f;
    [Export] public float LabelRevealRadius { get; set; } = 3.5f;
    [Export] public float PushOutSafeRadius { get; set; } = 1.65f;

    public bool IsBuilt { get; private set; }

    private Node3D? _emptyPlotRoot;
    private Node3D? _builtRoot;
    private Label3D? _plotLabel;
    private WorldTransitionManager? _manager;

    public Vector3 GetInteractWorldPosition() => GlobalPosition;
    public float GetInteractRadius() => InteractRadius;
    public bool CanInteract(WorldProgressState progress) => !IsBuilt && !progress.IsStructureBuilt(SlotId);

    public string GetPromptText(WorldProgressState progress)
    {
        string cost = FormatCost();
        bool affordable = progress.HasResources(WoodCost, StoneCost);
        return affordable
            ? $"[F] 건설: {DisplayName} ({cost})"
            : $"[F] {DisplayName} — 재료 부족 ({cost})";
    }

    public override void _Ready()
    {
        AddToGroup("world_interactables");
        _emptyPlotRoot = GetNodeOrNull<Node3D>("EmptyPlotVisual");
        _builtRoot = GetNodeOrNull<Node3D>("BuiltRoot");
        if (_builtRoot == null)
        {
            _builtRoot = new Node3D { Name = "BuiltRoot" };
            AddChild(_builtRoot);
        }
        EnsureFallbackEmptyPlotVisual();
    }

    public void BindAndRestore(WorldTransitionManager manager, WorldProgressState progress)
    {
        _manager = manager;
        if (progress.IsStructureBuilt(SlotId))
        {
            SpawnBuiltPrefab(flash: false);
        }
    }

    public override void _Process(double delta)
    {
        if (IsBuilt || _plotLabel == null || _manager?.Player == null) return;
        Vector3 p = _manager.Player.GlobalPosition;
        float dist = new Vector2(p.X - GlobalPosition.X, p.Z - GlobalPosition.Z).Length();
        // Hide 3D label whenever the bottom [F] prompt is already active (dist <= InteractRadius) to prevent duplicate text & face overlap!
        bool show = dist > InteractRadius && dist <= LabelRevealRadius;
        _plotLabel.Visible = show;
        if (show)
        {
            float alpha = Mathf.Clamp(1.0f - (dist - InteractRadius) / Mathf.Max(0.4f, LabelRevealRadius - InteractRadius), 0.45f, 0.92f);
            _plotLabel.Modulate = new Color(0.98f, 0.90f, 0.66f, alpha);
        }
    }

    public void Interact(WorldTransitionManager manager)
    {
        _manager = manager;
        if (IsBuilt) return;

        if (!manager.Progress.HasResources(WoodCost, StoneCost))
        {
            manager.ShowToast($"{DisplayName} 건설 재료 부족 ({FormatCost()})");
            return;
        }

        if (manager.Progress.TryBuildStructure(SlotId, WoodCost, StoneCost))
        {
            PushPlayerClearOfFootprint(manager);
            SpawnBuiltPrefab(flash: true);
            PixelfxLibrary.SpawnOneShot(this, "combat", "gather_burst", GlobalPosition + new Vector3(0.0f, 0.55f, 0.0f), pixelSize: 0.020f, billboard: true);
            manager.ShowToast($"{DisplayName} 건설 완료!");
        }
    }

    /// <summary>
    /// Smoothly repositions the player outside the build footprint before instantiating solid colliders,
    /// preventing any character/structure overlap or clipping.
    /// </summary>
    private void PushPlayerClearOfFootprint(WorldTransitionManager manager)
    {
        if (manager.Player == null) return;
        Vector3 p = manager.Player.GlobalPosition;
        Vector2 delta = new Vector2(p.X - GlobalPosition.X, p.Z - GlobalPosition.Z);
        if (delta.Length() < PushOutSafeRadius)
        {
            Vector2 dir = delta.Length() > 0.15f ? delta.Normalized() : new Vector2(0.0f, 1.0f);
            // Bias slightly toward camera (+Z) so the player remains clearly visible in front of the new build
            if (dir.Y < 0.25f) dir = new Vector2(dir.X * 0.5f, 1.0f).Normalized();
            manager.Player.GlobalPosition = new Vector3(
                GlobalPosition.X + dir.X * (PushOutSafeRadius + 0.15f),
                p.Y,
                GlobalPosition.Z + dir.Y * (PushOutSafeRadius + 0.15f));
            manager.Player.ResetForMapTransition();
        }
    }

    private void SpawnBuiltPrefab(bool flash)
    {
        if (IsBuilt) return;
        IsBuilt = true;

        if (_emptyPlotRoot != null)
        {
            _emptyPlotRoot.Visible = false;
        }

        if (_builtRoot != null && !string.IsNullOrWhiteSpace(BuiltPrefabPath) && ResourceLoader.Exists(BuiltPrefabPath))
        {
            PackedScene? prefab = ResourceLoader.Load<PackedScene>(BuiltPrefabPath);
            if (prefab != null)
            {
                Node inst = prefab.Instantiate();
                _builtRoot.AddChild(inst);
            }
        }

        if (flash)
        {
            var flashLight = new OmniLight3D
            {
                Position = new Vector3(0.0f, 1.15f, 0.0f),
                LightColor = new Color(1.0f, 0.84f, 0.42f, 1.0f),
                LightEnergy = 4.2f,
                OmniRange = 6.5f,
                ShadowEnabled = false,
            };
            AddChild(flashLight);
            Tween tw = CreateTween();
            tw.TweenProperty(flashLight, "light_energy", 0.0f, 0.45f);
            tw.TweenCallback(Callable.From(() => flashLight.QueueFree()));
        }
    }

    private void EnsureFallbackEmptyPlotVisual()
    {
        if (_emptyPlotRoot != null) return;

        _emptyPlotRoot = new Node3D { Name = "EmptyPlotVisual" };
        AddChild(_emptyPlotRoot);

        Material? timberMat = ResourceLoader.Load<Material>("res://assets/materials/env/mat_dark_timber.tres");
        Material? stoneMat = ResourceLoader.Load<Material>("res://assets/materials/env/mat_mossy_stone.tres");

        // Corner boundary pegs & low stone pad marking an available construction plot
        var pad = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(1.85f, 0.06f, 1.45f), Material = stoneMat },
            Position = new Vector3(0.0f, 0.03f, 0.0f),
        };
        _emptyPlotRoot.AddChild(pad);

        Vector3[] pegs =
        {
            new(-0.85f, 0.24f, -0.65f),
            new(0.85f, 0.24f, -0.65f),
            new(-0.85f, 0.24f, 0.65f),
            new(0.85f, 0.24f, 0.65f),
        };
        var pegMesh = new BoxMesh { Size = new Vector3(0.10f, 0.48f, 0.10f), Material = timberMat };
        foreach (Vector3 p in pegs)
        {
            _emptyPlotRoot.AddChild(new MeshInstance3D { Mesh = pegMesh, Position = p });
        }

        // Proximity-only diegetic sign label (hidden until player approaches within 3.5m -> zero clipped edge text!)
        var font = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 700,
        };
        _plotLabel = new Label3D
        {
            Text = $"⚒ {DisplayName}\n({FormatCost()})",
            Font = font,
            FontSize = 20,
            OutlineSize = 6,
            PixelSize = 0.0064f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Position = new Vector3(0.0f, 0.62f, -0.68f),
            Modulate = new Color(0.98f, 0.90f, 0.66f, 0.92f),
            OutlineModulate = new Color(0.05f, 0.05f, 0.08f, 0.96f),
            Visible = false,
        };
        _emptyPlotRoot.AddChild(_plotLabel);
    }

    private string FormatCost()
    {
        if (WoodCost > 0 && StoneCost > 0) return $"목재 {WoodCost}, 석재 {StoneCost}";
        if (WoodCost > 0) return $"목재 {WoodCost}";
        if (StoneCost > 0) return $"석재 {StoneCost}";
        return "무료";
    }
}
