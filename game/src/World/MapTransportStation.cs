#nullable enable
using System.Collections.Generic;
using Fronteris.Vfx;
using Godot;

namespace Fronteris.World;

/// <summary>
/// Interactive 3D Rideable Transport Station & Live Ambient Landmark:
///   - Stagecoach: spinning 4 wheels, glowing side lanterns, hoof dust puffs, drives through Stone Arch Gate!
///   - CableCar: taut overhead cliff cable, pulley tower, open wooden gondola gliding across canyon!
///   - Ferryboat: gently rocking canal boat & timber pier (live harbor scenery + future South Frontier slot!)
///   - RuneLift: levitating carved rune dais & twin monoliths (live magic scenery + future West Frontier slot!)
/// </summary>
public partial class MapTransportStation : Node3D, IWorldInteractable, IWorldStateRestorable
{
    [Export] public MapTransportMode TransportMode { get; set; } = MapTransportMode.Stagecoach;
    [Export] public string StationId { get; set; } = "capital_east_stagecoach";
    [Export] public string DisplayName { get; set; } = "가로등 역마차 — 동부 개척지행";
    [Export] public string TargetRegionId { get; set; } = WorldGraphData.RegionEastFrontier;
    [Export] public string TargetSpawnName { get; set; } = "FromStagecoach";
    [Export] public bool IsPlayableRoute { get; set; } = true;
    [Export] public string FutureRouteNotice { get; set; } = "남부 개척지 항로 개척 준비 중입니다.";
    [Export] public Vector3 VehicleLocalOffset { get; set; } = Vector3.Zero;
    [Export] public Vector3 DepartureDelta { get; set; } = new Vector3(11.0f, 0.0f, 0.0f);
    [Export] public float VehicleYawDegrees { get; set; }
    [Export] public float TravelSeconds { get; set; } = 1.9f;
    [Export] public float InteractRadius { get; set; } = 3.4f;
    [Export] public bool SpawnStationStructure { get; set; } = true;
    [Export] public float CableRopeLength { get; set; } = 26.0f;
    [Export] public Vector3 CableRopeDirection { get; set; } = new Vector3(0.0f, 0.0f, -1.0f);

    public Node3D? VehicleRoot { get; private set; }
    public bool IsAnimatingRide { get; private set; }

    private readonly List<Node3D> _wheels = new();
    private Vector3 _vehicleHomePos;
    private float _ambientTime;
    private float _dustTimer;

    public Vector3 GetInteractWorldPosition() => GlobalPosition;
    public float GetInteractRadius() => InteractRadius;
    public bool CanInteract(WorldProgressState progress) => !IsAnimatingRide;

    public string GetPromptText(WorldProgressState progress)
    {
        return IsPlayableRoute
            ? $"[F] {DisplayName} 탑승"
            : $"[F] {DisplayName}";
    }

    public override void _Ready()
    {
        AddToGroup("world_interactables");
        BuildTransportVisuals();
    }

    public void BindAndRestore(WorldTransitionManager manager, WorldProgressState progress)
    {
        ResetVehicleToHome();
    }

    public void ResetVehicleToHome()
    {
        IsAnimatingRide = false;
        if (VehicleRoot != null)
        {
            VehicleRoot.Position = _vehicleHomePos;
            VehicleRoot.RotationDegrees = new Vector3(0.0f, VehicleYawDegrees, 0.0f);
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _ambientTime += dt;

        if (VehicleRoot == null) return;

        if (IsAnimatingRide)
        {
            if (TransportMode == MapTransportMode.Stagecoach)
            {
                foreach (Node3D w in _wheels)
                {
                    w.RotateZ(-dt * 7.8f);
                }
                _dustTimer -= dt;
                if (_dustTimer <= 0.0f)
                {
                    _dustTimer = 0.24f;
                    PixelfxLibrary.SpawnOneShot(this, "combat", "dash_burst", VehicleRoot.GlobalPosition + new Vector3(-1.2f, 0.25f, 0.0f), pixelSize: 0.011f, billboard: true);
                }
            }
            return;
        }

        // Live diegetic ambient animation while parked (makes the Capital feel alive!)
        switch (TransportMode)
        {
            case MapTransportMode.Ferryboat:
                VehicleRoot.Position = _vehicleHomePos + new Vector3(0.0f, Mathf.Sin(_ambientTime * 1.8f) * 0.07f, 0.0f);
                VehicleRoot.RotationDegrees = new Vector3(
                    Mathf.Sin(_ambientTime * 1.5f) * 2.2f,
                    VehicleYawDegrees,
                    Mathf.Cos(_ambientTime * 1.2f) * 1.8f);
                break;
            case MapTransportMode.RuneLift:
                VehicleRoot.Position = _vehicleHomePos + new Vector3(0.0f, Mathf.Sin(_ambientTime * 2.1f) * 0.16f, 0.0f);
                VehicleRoot.RotationDegrees = new Vector3(0.0f, VehicleYawDegrees + _ambientTime * 14.0f, 0.0f);
                break;
            case MapTransportMode.CableCar:
                // Gentle wind sway on hanging wooden cliff gondola!
                VehicleRoot.RotationDegrees = new Vector3(
                    Mathf.Sin(_ambientTime * 1.6f) * 1.4f,
                    VehicleYawDegrees,
                    Mathf.Cos(_ambientTime * 1.3f) * 1.8f);
                break;
        }
    }

    public void Interact(WorldTransitionManager manager)
    {
        if (IsAnimatingRide) return;
        if (!IsPlayableRoute)
        {
            manager.ShowToast(FutureRouteNotice, 2.8f);
            return;
        }
        manager.RequestTransportTransition(this);
    }

    public void PreviewDepartureOffset(float progress01)
    {
        if (VehicleRoot == null) return;
        IsAnimatingRide = true;
        VehicleRoot.Position = _vehicleHomePos + DepartureDelta * Mathf.Clamp(progress01, 0.0f, 1.0f);
    }

    /// <summary>
    /// Animates the physical 3D vehicle departing from the station while the camera tracks it.
    /// </summary>
    public Tween StartDepartureAnimation(Node3D? riderFollowAnchor, out Vector3 riderSeatOffset)
    {
        IsAnimatingRide = true;
        riderSeatOffset = TransportMode == MapTransportMode.CableCar
            ? new Vector3(0.0f, 0.18f, 0.0f)
            : new Vector3(0.0f, 0.95f, 0.0f);

        Vector3 targetPos = _vehicleHomePos + DepartureDelta;
        Tween tw = CreateTween();
        if (VehicleRoot != null)
        {
            tw.TweenProperty(VehicleRoot, "position", targetPos, TravelSeconds)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.InOut);
        }
        else
        {
            tw.TweenInterval(TravelSeconds);
        }
        return tw;
    }

    /// <summary>
    /// Animates the physical 3D vehicle arriving smoothly into the destination station before dismounting.
    /// </summary>
    public Tween StartArrivalAnimation(Vector3 incomingDelta, float duration = 1.05f)
    {
        IsAnimatingRide = true;
        Tween tw = CreateTween();
        if (VehicleRoot != null)
        {
            VehicleRoot.Position = _vehicleHomePos + incomingDelta;
            tw.TweenProperty(VehicleRoot, "position", _vehicleHomePos, duration)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
        }
        else
        {
            tw.TweenInterval(duration);
        }
        tw.TweenCallback(Callable.From(() => IsAnimatingRide = false));
        return tw;
    }

    private void BuildTransportVisuals()
    {
        _vehicleHomePos = VehicleLocalOffset;
        VehicleRoot = new Node3D
        {
            Name = "VehicleRoot",
            Position = _vehicleHomePos,
            RotationDegrees = new Vector3(0.0f, VehicleYawDegrees, 0.0f),
        };
        AddChild(VehicleRoot);

        switch (TransportMode)
        {
            case MapTransportMode.Stagecoach:
            {
                DioramaAssetHelper.SpawnGlb(VehicleRoot, "transport_stagecoach.glb", Vector3.Zero, 0.0f, 1.0f);
                // 4 independent rotating spoked wheels
                Vector3[] wheelOffsets =
                {
                    new(-0.98f, 0.52f,  0.84f),
                    new( 0.98f, 0.52f,  0.84f),
                    new(-0.98f, 0.52f, -0.84f),
                    new( 0.98f, 0.52f, -0.84f),
                };
                foreach (Vector3 wo in wheelOffsets)
                {
                    Node3D? wh = DioramaAssetHelper.SpawnGlb(VehicleRoot, "transport_coach_wheel.glb", wo, 0.0f, 1.0f);
                    if (wh != null) _wheels.Add(wh);
                }
                // Warm stagecoach lantern OmniLight
                VehicleRoot.AddChild(new OmniLight3D
                {
                    Name = "CoachLanternLight",
                    Position = new Vector3(0.95f, 1.95f, 0.0f),
                    LightColor = new Color(1.0f, 0.76f, 0.36f),
                    LightEnergy = 2.6f,
                    OmniRange = 7.2f,
                    ShadowEnabled = false,
                });
                break;
            }
            case MapTransportMode.CableCar:
            {
                if (SpawnStationStructure)
                {
                    DioramaAssetHelper.SpawnGlb(this, "prop_cable_tower.glb", new Vector3(0.0f, 0.0f, 0.0f), VehicleYawDegrees, 1.0f);
                }
                // Taut overhead steel cable stretching across cliff canyon
                Material? ironMat = DioramaAssetHelper.LoadExternalMaterial("mat_diorama_iron");
                Vector3 dir = CableRopeDirection.Normalized();
                var rope = new MeshInstance3D
                {
                    Name = "OverheadCableRope",
                    Mesh = new BoxMesh { Size = new Vector3(0.08f, 0.08f, CableRopeLength), Material = ironMat },
                    Position = new Vector3(0.0f, 4.02f, 0.0f) + dir * (CableRopeLength * 0.44f),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                };
                AddChild(rope);

                // Hanging wooden cliff gondola positioned right beneath pulley line (roof grip at y+2.68 -> floor at y=1.34!)
                _vehicleHomePos = VehicleLocalOffset + new Vector3(0.0f, 1.32f, 0.0f);
                VehicleRoot.Position = _vehicleHomePos;
                DioramaAssetHelper.SpawnGlb(VehicleRoot, "transport_cable_car.glb", Vector3.Zero, 0.0f, 1.0f);
                VehicleRoot.AddChild(new OmniLight3D
                {
                    Name = "GondolaLanternLight",
                    Position = new Vector3(0.0f, 1.85f, 0.75f),
                    LightColor = new Color(1.0f, 0.78f, 0.40f),
                    LightEnergy = 2.4f,
                    OmniRange = 6.8f,
                    ShadowEnabled = false,
                });
                break;
            }
            case MapTransportMode.Ferryboat:
            {
                if (SpawnStationStructure)
                {
                    DioramaAssetHelper.SpawnGlb(this, "prop_ferry_dock.glb", new Vector3(0.0f, 0.0f, -1.6f), 0.0f, 1.0f, addTrimeshCollision: true);
                }
                DioramaAssetHelper.SpawnGlb(VehicleRoot, "transport_ferry_boat.glb", Vector3.Zero, 0.0f, 1.0f);
                VehicleRoot.AddChild(new OmniLight3D
                {
                    Name = "FerryLanternLight",
                    Position = new Vector3(1.65f, 1.50f, 0.0f),
                    LightColor = new Color(1.0f, 0.74f, 0.34f),
                    LightEnergy = 2.6f,
                    OmniRange = 6.8f,
                    ShadowEnabled = false,
                });
                break;
            }
            case MapTransportMode.RuneLift:
            {
                if (SpawnStationStructure)
                {
                    DioramaAssetHelper.SpawnGlb(this, "prop_rune_shrine.glb", Vector3.Zero, VehicleYawDegrees, 1.0f);
                }
                DioramaAssetHelper.SpawnGlb(VehicleRoot, "transport_rune_lift.glb", Vector3.Zero, 0.0f, 1.0f);
                VehicleRoot.AddChild(new OmniLight3D
                {
                    Name = "RuneLiftLight",
                    Position = new Vector3(0.0f, 0.95f, 0.0f),
                    LightColor = new Color(0.45f, 0.85f, 1.0f),
                    LightEnergy = 3.0f,
                    OmniRange = 7.4f,
                    ShadowEnabled = false,
                });
                break;
            }
        }
    }
}
