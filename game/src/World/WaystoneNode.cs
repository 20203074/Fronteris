#nullable enable
using Fronteris.Vfx;
using Godot;

namespace Fronteris.World;

/// <summary>
/// Interactive Fronteris Waystone Shrine:
/// - Dormant Socket Altar (Ring 2 North Uncharted): subtly pulses cyan through deep fog;
///   pressing [F] installs the First Waystone -> rising crystal obelisk, spinning rune ring,
///   towering vertical cyan sky-beam burst, pixelfx rune circle, clears Uncharted Fog over 1.2s,
///   and records WaystoneUnlockScope in WorldProgressState.
/// - Active Idle Blue Waystone (Capital / East Frontier / unlocked North Uncharted):
///   shows a refined, translucent <=3.4m jade-cyan aura fading softly upward so the giant World Tree
///   trunk & roots remain completely clear! Full sky beam erupts ONLY on install or teleport trigger.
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
    public bool IsBeamVisible => (_idleAura != null && _idleAura.Visible) || (_burstSkyBeam != null && _burstSkyBeam.Visible);
    public bool IsBurstBeamActive => _burstSkyBeam != null && _burstSkyBeam.Visible;

    private Node3D? _socketRoot;
    private Node3D? _activeRoot;
    private Node3D? _runeRing;
    private MeshInstance3D? _idleAura;
    private MeshInstance3D? _burstSkyBeam;
    private StandardMaterial3D? _burstBeamMat;
    private OmniLight3D? _beaconLight;
    private PixelfxLoopNode? _floorRuneLoop;
    private Tween? _burstTween;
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
            _runeRing.RotationDegrees = new Vector3(0.0f, _animTime * 38.0f, 0.0f);
            _runeRing.Position = new Vector3(0.0f, 2.15f + Mathf.Sin(_animTime * 2.4f) * 0.08f, 0.0f);
        }
        if (_beaconLight != null)
        {
            if (IsActiveVisual)
            {
                _beaconLight.LightEnergy = 3.4f + Mathf.Sin(_animTime * 2.8f) * 0.42f;
            }
            else
            {
                // Subtle beckoning cyan heartbeat guiding player through deep uncharted fog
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
            // Guest requests authoritative Personal/Party unlock from Host!
            if (manager.IsGuestSession)
            {
                manager.NetworkManager?.RequestInstallWaystoneFromGuest(WaystoneId, RegionId, DisplayName);
                return;
            }

            WaystoneUnlockScope scope = manager.Progress.SessionDefaultWaystoneScope;
            string pioneer = manager.Progress.HostPlayerName;
            if (manager.Progress.TryInstallWaystone(WaystoneId, RegionId, DisplayName, scope, pioneer))
            {
                ApplyVisualState(true, animateInstall: true);
                manager.ClearUnchartedFogSmooth(1.2f);
                manager.AutoSaveHostWorld("waystone_install");
                manager.ShowToast($"최초의 전이석 설치 완료 ({WorldProgressState.GetWaystoneScopeLabel(scope)}) — 중앙 대도시 귀환 개방!", 3.6f);

                WaystoneRecord? rec = manager.Progress.GetRegionWaystone(RegionId);
                if (rec != null && manager.NetworkManager?.IsNetworkHost == true)
                {
                    manager.NetworkManager.BroadcastHostWaystoneUnlocked(rec, PartyRoomAuthority.HostPeerId);
                }
            }
            return;
        }

        // Mark landmark discovered (used by Rina's East Waystone short quest!)
        manager.Progress.DiscoverLandmark($"{RegionId}_waystone");
        TriggerSkyBeamBurst(holdSec: 1.4f);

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
        var colBody = new StaticBody3D { Name = "WaystoneCollider" };
        colBody.AddChild(new CollisionShape3D
        {
            Shape = new CylinderShape3D { Radius = 1.05f, Height = 2.4f },
            Position = new Vector3(0.0f, 1.2f, 0.0f),
        });
        AddChild(colBody);

        _socketRoot = DioramaAssetHelper.SpawnGlb(this, "prop_waystone_socket.glb", Vector3.Zero, 0.0f, 1.0f);
        _activeRoot = DioramaAssetHelper.SpawnGlb(this, "prop_waystone_active.glb", Vector3.Zero, 0.0f, 1.0f);
        _runeRing = DioramaAssetHelper.SpawnGlb(this, "prop_waystone_ring.glb", new Vector3(0.0f, 2.15f, 0.0f), 0.0f, 1.0f, castShadow: false);

        // 1) Subtle, refined <=3.4m translucent jade-cyan idle aura (never blocks the World Tree behind it!)
        Shader? auraShader = ResourceLoader.Load<Shader>("res://assets/shaders/hd2d_waystone_aura.gdshader");
        Material auraMat;
        if (auraShader != null)
        {
            var sm = new ShaderMaterial { Shader = auraShader };
            sm.SetShaderParameter("aura_color", new Color(0.32f, 0.86f, 0.96f, 1.0f));
            sm.SetShaderParameter("base_alpha", 0.20f);
            sm.SetShaderParameter("glow_strength", 1.55f);
            auraMat = sm;
        }
        else
        {
            auraMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.32f, 0.84f, 0.96f, 0.12f),
                EmissionEnabled = true,
                Emission = new Color(0.34f, 0.88f, 0.96f),
                EmissionEnergyMultiplier = 1.5f,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
            };
        }

        _idleAura = new MeshInstance3D
        {
            Name = "WaystoneIdleAura",
            Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.36f, Height = 3.25f, RadialSegments = 12, CapTop = false, CapBottom = false },
            Position = new Vector3(0.0f, 1.85f, 0.0f),
            MaterialOverride = auraMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        AddChild(_idleAura);

        // 2) Dramatic 22m sky beam — hidden during idle, erupts ONLY on First Installation or Waystone Teleport!
        _burstBeamMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.34f, 0.86f, 1.0f, 0.32f),
            EmissionEnabled = true,
            Emission = new Color(0.38f, 0.90f, 1.0f, 1.0f),
            EmissionEnergyMultiplier = 3.4f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
        };
        _burstSkyBeam = new MeshInstance3D
        {
            Name = "WaystoneBurstSkyBeam",
            Mesh = new CylinderMesh { TopRadius = 0.20f, BottomRadius = 0.54f, Height = 22.0f, RadialSegments = 12, CapTop = false, CapBottom = false },
            Position = new Vector3(0.0f, 11.4f, 0.0f),
            MaterialOverride = _burstBeamMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        AddChild(_burstSkyBeam);

        // Ground pixelfx rune circle loop (refined subtle scale)
        _floorRuneLoop = new PixelfxLoopNode
        {
            Name = "WaystoneFloorRune",
            GroupName = "env",
            EffectKey = "portal_rune_circle",
            PixelSize = 0.023f,
            TintColor = new Color(0.45f, 0.90f, 1.0f, 0.88f),
            Billboard = false,
            SpriteOffset = new Vector3(0.0f, 0.09f, 0.0f),
            SpriteRotationDegrees = new Vector3(-90.0f, 0.0f, 0.0f),
            Visible = false,
        };
        AddChild(_floorRuneLoop);

        _beaconLight = new OmniLight3D
        {
            Name = "WaystoneBeaconLight",
            Position = new Vector3(0.0f, 2.25f, 0.0f),
            LightColor = new Color(0.36f, 0.84f, 0.98f, 1.0f),
            LightEnergy = 3.4f,
            OmniRange = 9.5f,
            OmniAttenuation = 1.30f,
            ShadowEnabled = false,
        };
        AddChild(_beaconLight);
    }

    public void TriggerSkyBeamBurst(float holdSec = 2.4f)
    {
        if (_burstSkyBeam == null || _burstBeamMat == null) return;
        _burstTween?.Kill();
        _burstSkyBeam.Visible = true;
        _burstSkyBeam.Scale = new Vector3(0.18f, 0.05f, 0.18f);
        _burstBeamMat.AlbedoColor = new Color(0.34f, 0.86f, 1.0f, 0.34f);

        _burstTween = CreateTween();
        _burstTween.TweenProperty(_burstSkyBeam, "scale", new Vector3(1.15f, 1.0f, 1.15f), 0.50f)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        _burstTween.TweenInterval(Mathf.Max(0.4f, holdSec));
        _burstTween.TweenProperty(_burstBeamMat, "albedo_color:a", 0.0f, 0.85f)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        _burstTween.Parallel().TweenProperty(_burstSkyBeam, "scale:x", 0.12f, 0.85f);
        _burstTween.Parallel().TweenProperty(_burstSkyBeam, "scale:z", 0.12f, 0.85f);
        _burstTween.TweenCallback(Callable.From(() =>
        {
            if (IsInstanceValid(_burstSkyBeam)) _burstSkyBeam.Visible = false;
        }));
    }

    public void ApplyVisualState(bool active, bool animateInstall)
    {
        IsActiveVisual = active;
        if (_socketRoot != null) _socketRoot.Visible = !active;
        if (_activeRoot != null) _activeRoot.Visible = active;
        if (_runeRing != null) _runeRing.Visible = active;
        if (_floorRuneLoop != null) _floorRuneLoop.Visible = active;
        if (_idleAura != null) _idleAura.Visible = active;
        if (!animateInstall && _burstSkyBeam != null) _burstSkyBeam.Visible = false;

        if (_beaconLight != null)
        {
            _beaconLight.LightEnergy = active ? 3.5f : 1.5f;
            _beaconLight.OmniRange = active ? 9.5f : 7.0f;
        }

        if (active && animateInstall && _activeRoot != null)
        {
            _activeRoot.Position = new Vector3(0.0f, -2.4f, 0.0f);
            Tween tw = CreateTween();
            tw.TweenProperty(_activeRoot, "position:y", 0.0f, 0.78f)
                .SetTrans(Tween.TransitionType.Back)
                .SetEase(Tween.EaseType.Out);

            TriggerSkyBeamBurst(holdSec: 3.4f);

            PixelfxLibrary.SpawnOneShot(this, "combat", "holy_judgment_pillar", GlobalPosition + new Vector3(0.0f, 1.8f, 0.0f), pixelSize: 0.028f, billboard: true);
            PixelfxLibrary.SpawnOneShot(this, "combat", "holy_sunburst", GlobalPosition + new Vector3(0.0f, 1.2f, 0.0f), pixelSize: 0.026f, billboard: true);
        }
    }
}
