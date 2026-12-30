#nullable enable
using Fronteris.Vfx;
using Godot;

namespace Fronteris.World;

/// <summary>
/// Interactive Fronteris Waystone Shrine:
/// - Dormant Socket Altar (Ring 2 North Uncharted): subtly pulses cyan through deep fog;
///   pressing [F] installs the First Waystone -> rising crystal obelisk, spinning rune ring,
///   towering vertical cyan light beam, pixelfx rune circle, clears Uncharted Fog over 1.2s,
///   and records WaystoneUnlockScope in WorldProgressState.
/// - Active Blue Waystone (Capital / East Frontier / unlocked North Uncharted):
///   enables instant blue rune-ring Waystone fast-travel back to Capital or opens [M] Map.
/// </summary>
public partial class WaystoneNode : Node3D, IWorldInteractable, IWorldStateRestorable
{
    [Export] public string WaystoneId { get; set; } = WorldGraphData.WaystoneCapital;
    [Export] public string RegionId { get; set; } = WorldGraphData.RegionCapital;
    [Export] public string DisplayName { get; set; } = "중앙 대도시 세계수 전이석";
    [Export] public bool StartsDormant { get; set; }
    [Export] public bool OpensAtlasInsteadOfDirectReturn { get; set; }
    [Export] public string ReturnTargetRegionId { get; set; } = WorldGraphData.RegionCapital;
    [Export] public string ReturnTargetSpawnName { get; set; } = "FromWaystone";
    [Export] public float InteractRadius { get; set; } = 3.0f;

    public bool IsActiveVisual { get; private set; }
    public bool IsBeamVisible => _skyBeam != null && _skyBeam.Visible;

    private Node3D? _socketRoot;
    private Node3D? _activeRoot;
    private Node3D? _runeRing;
    private MeshInstance3D? _skyBeam;
    private OmniLight3D? _beaconLight;
    private PixelfxLoopNode? _floorRuneLoop;
    private float _animTime;

    public Vector3 GetInteractWorldPosition() => GlobalPosition;
    public float GetInteractRadius() => InteractRadius;
    public bool CanInteract(WorldProgressState progress) => true;

    public string GetPromptText(WorldProgressState progress)
    {
        bool unlocked = progress.IsWaystoneUnlocked(WaystoneId);
        if (!unlocked)
        {
            return "[F] 최초의 전이석 설치";
        }
        return OpensAtlasInsteadOfDirectReturn
            ? "[F] 대도시 중앙 전이석 (개방된 전이석 이동)"
            : "[F] 파란 전이석 — 중앙 대도시로 즉시 귀환";
    }

    public override void _Ready()
    {
        AddToGroup("world_interactables");
        BuildVisuals();
        ApplyVisualState(!StartsDormant, animateInstall: false);
    }

    public override void _Process(double delta)
    {
        _animTime += (float)delta;
        if (_runeRing != null && _runeRing.Visible)
        {
            _runeRing.RotationDegrees = new Vector3(0.0f, _animTime * 42.0f, 0.0f);
            _runeRing.Position = new Vector3(0.0f, 2.18f + Mathf.Sin(_animTime * 2.4f) * 0.10f, 0.0f);
        }
        if (_beaconLight != null)
        {
            if (IsActiveVisual)
            {
                _beaconLight.LightEnergy = 4.6f + Mathf.Sin(_animTime * 3.0f) * 0.55f;
            }
            else
            {
                // Subtle beckoning cyan heartbeat guiding player through deep uncharted fog (no tutorial text!)
                _beaconLight.LightEnergy = 1.45f + Mathf.Sin(_animTime * 2.2f) * 0.55f;
            }
        }
    }

    public void BindAndRestore(WorldTransitionManager manager, WorldProgressState progress)
    {
        bool unlocked = progress.IsWaystoneUnlocked(WaystoneId);
        ApplyVisualState(unlocked, animateInstall: false);
    }

    public void Interact(WorldTransitionManager manager)
    {
        bool unlocked = manager.Progress.IsWaystoneUnlocked(WaystoneId);
        if (!unlocked)
        {
            if (manager.Progress.TryInstallWaystone(WaystoneId, RegionId, DisplayName, WaystoneUnlockScope.Personal, "프론테리스 여행자"))
            {
                ApplyVisualState(true, animateInstall: true);
                manager.ClearUnchartedFogSmooth(1.2f);
                manager.ShowToast($"최초의 전이석 설치 완료 ({WorldProgressState.GetWaystoneScopeLabel(WaystoneUnlockScope.Personal)}) — 중앙 대도시 귀환 개방!", 3.6f);
            }
            return;
        }

        if (OpensAtlasInsteadOfDirectReturn)
        {
            manager.OpenWorldMapForWaystoneTravel();
        }
        else
        {
            manager.RequestWaystoneTeleport(ReturnTargetRegionId, ReturnTargetSpawnName, DisplayName);
        }
    }

    private void BuildVisuals()
    {
        // Solid stone plinth collider so player walks cleanly around the monument
        var colBody = new StaticBody3D { Name = "WaystoneCollider" };
        colBody.AddChild(new CollisionShape3D
        {
            Shape = new CylinderShape3D { Radius = 1.05f, Height = 2.4f },
            Position = new Vector3(0.0f, 1.2f, 0.0f),
        });
        AddChild(colBody);

        _socketRoot = DioramaAssetHelper.SpawnGlb(this, "prop_waystone_socket.glb", Vector3.Zero, 0.0f, 1.0f);
        _activeRoot = DioramaAssetHelper.SpawnGlb(this, "prop_waystone_active.glb", Vector3.Zero, 0.0f, 1.0f);
        _runeRing = DioramaAssetHelper.SpawnGlb(this, "prop_waystone_ring.glb", new Vector3(0.0f, 2.18f, 0.0f), 0.0f, 1.0f, castShadow: false);

        // Towering translucent cyan Waystone Sky Beam (visible when installed/active!)
        var beamMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.32f, 0.82f, 1.0f, 0.28f),
            EmissionEnabled = true,
            Emission = new Color(0.36f, 0.88f, 1.0f, 1.0f),
            EmissionEnergyMultiplier = 3.2f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
        };
        _skyBeam = new MeshInstance3D
        {
            Name = "WaystoneSkyBeam",
            Mesh = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.56f, Height = 22.0f, RadialSegments = 12, CapTop = false, CapBottom = false },
            Position = new Vector3(0.0f, 11.4f, 0.0f),
            MaterialOverride = beamMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        AddChild(_skyBeam);

        // Ground pixelfx holy rune circle loop
        _floorRuneLoop = new PixelfxLoopNode
        {
            Name = "WaystoneFloorRune",
            GroupName = "env",
            EffectKey = "portal_rune_circle",
            PixelSize = 0.026f,
            TintColor = new Color(0.45f, 0.90f, 1.0f, 1.0f),
            Billboard = false,
            SpriteOffset = new Vector3(0.0f, 0.09f, 0.0f),
            SpriteRotationDegrees = new Vector3(-90.0f, 0.0f, 0.0f),
            Visible = false,
        };
        AddChild(_floorRuneLoop);

        _beaconLight = new OmniLight3D
        {
            Name = "WaystoneBeaconLight",
            Position = new Vector3(0.0f, 2.35f, 0.0f),
            LightColor = new Color(0.36f, 0.82f, 1.0f, 1.0f),
            LightEnergy = 4.5f,
            OmniRange = 10.5f,
            OmniAttenuation = 1.25f,
            ShadowEnabled = false,
        };
        AddChild(_beaconLight);
    }

    public void ApplyVisualState(bool active, bool animateInstall)
    {
        IsActiveVisual = active;
        if (_socketRoot != null) _socketRoot.Visible = !active;
        if (_activeRoot != null) _activeRoot.Visible = active;
        if (_runeRing != null) _runeRing.Visible = active;
        if (_floorRuneLoop != null) _floorRuneLoop.Visible = active;
        if (_skyBeam != null) _skyBeam.Visible = active;

        if (_beaconLight != null)
        {
            _beaconLight.LightEnergy = active ? 4.8f : 1.5f;
            _beaconLight.OmniRange = active ? 11.5f : 7.0f;
        }

        if (active && animateInstall && _activeRoot != null)
        {
            _activeRoot.Position = new Vector3(0.0f, -2.4f, 0.0f);
            Tween tw = CreateTween();
            tw.TweenProperty(_activeRoot, "position:y", 0.0f, 0.78f)
                .SetTrans(Tween.TransitionType.Back)
                .SetEase(Tween.EaseType.Out);

            if (_skyBeam != null)
            {
                _skyBeam.Scale = new Vector3(0.15f, 0.05f, 0.15f);
                tw.Parallel().TweenProperty(_skyBeam, "scale", new Vector3(1.25f, 1.0f, 1.25f), 0.65f)
                    .SetTrans(Tween.TransitionType.Cubic)
                    .SetEase(Tween.EaseType.Out);
                tw.TweenProperty(_skyBeam, "scale", Vector3.One, 0.55f);
            }

            PixelfxLibrary.SpawnOneShot(this, "combat", "holy_judgment_pillar", GlobalPosition + new Vector3(0.0f, 1.8f, 0.0f), pixelSize: 0.028f, billboard: true);
            PixelfxLibrary.SpawnOneShot(this, "combat", "holy_sunburst", GlobalPosition + new Vector3(0.0f, 1.2f, 0.0f), pixelSize: 0.026f, billboard: true);
        }
    }
}
