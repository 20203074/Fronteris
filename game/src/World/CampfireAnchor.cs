#nullable enable
using Fronteris.Vfx;
using Godot;

namespace Fronteris.World;

/// <summary>
/// Field campsite campfire:
/// - Solid StaticBody3D cylindrical collider (Radius 0.62m) prevents the player from ever clipping into flames
/// - Unlit state: grounded low mossy stone fire-ring + unlit crossed logs sprite
/// - Lit state ([F]): patch-gg/pixelfx campfire_loop flipbook (ZERO 3D orange cones!), warm flickering OmniLight3D,
///   rising embers, and highly visible stepped pixel smoke GPUParticles3D. Persists in WorldProgressState.LitCampfires.
/// </summary>
public partial class CampfireAnchor : StaticBody3D, IWorldInteractable, IWorldStateRestorable
{
    [Export] public string CampfireId { get; set; } = "plains_central_campfire";
    [Export] public float InteractRadius { get; set; } = 2.35f;

    public bool IsLit { get; private set; }

    private WorldSpriteVisual? _unlitVisual;
    private PixelfxLoopNode? _litPixelfx;
    private OmniLight3D? _fireLight;
    private GpuParticles3D? _smokeParticles;
    private GpuParticles3D? _emberParticles;
    private float _flickerTime;

    public Vector3 GetInteractWorldPosition() => GlobalPosition;
    public float GetInteractRadius() => InteractRadius;
    public bool CanInteract(WorldProgressState progress) => true;
    public string GetPromptText(WorldProgressState progress) =>
        (IsLit || progress.IsCampfireLit(CampfireId)) ? "[F] 모닥불 휴식 · 월드 저장" : "[F] 모닥불 점화";

    public override void _Ready()
    {
        AddToGroup("world_interactables");

        // Solid collision cylinder so player cannot clip into the campfire!
        if (GetNodeOrNull<CollisionShape3D>("CollisionShape3D") == null)
        {
            AddChild(new CollisionShape3D
            {
                Name = "CollisionShape3D",
                Shape = new CylinderShape3D { Radius = 0.62f, Height = 0.85f },
                Position = new Vector3(0.0f, 0.42f, 0.0f),
            });
        }

        EnsureStoneRingBase();

        Node3D? visualRoot = GetNodeOrNull<Node3D>("VisualRoot");
        if (visualRoot == null)
        {
            visualRoot = new Node3D { Name = "VisualRoot" };
            AddChild(visualRoot);
        }

        _unlitVisual = visualRoot.GetNodeOrNull<WorldSpriteVisual>("SpriteVisual");
        if (_unlitVisual == null)
        {
            _unlitVisual = new WorldSpriteVisual
            {
                Name = "SpriteVisual",
                DirectSpritePath = "res://assets/sprites/props/campfire_unlit.png",
                PixelSizeOverride = 0.0135f,
                PlaceholderColor = new Color(0.54f, 0.42f, 0.34f, 1.0f),
                EnableContactShadow = true,
                ContactShadowPixelSize = 0.026f,
            };
            visualRoot.AddChild(_unlitVisual);
        }

        _litPixelfx = new PixelfxLoopNode
        {
            Name = "PixelfxCampfireLoop",
            GroupName = "env",
            EffectKey = "campfire_loop",
            PixelSize = 0.0175f,
            TintColor = Colors.White,
            Billboard = true,
            SpriteOffset = new Vector3(0.0f, 0.78f, 0.0f),
            Visible = false,
        };
        visualRoot.AddChild(_litPixelfx);

        _fireLight = new OmniLight3D
        {
            Name = "CampfireLight",
            Position = new Vector3(0.0f, 0.82f, 0.0f),
            LightColor = new Color(1.0f, 0.56f, 0.20f, 1.0f),
            LightEnergy = 3.4f,
            OmniRange = 9.0f,
            OmniAttenuation = 1.32f,
            ShadowEnabled = false,
            Visible = false,
        };
        AddChild(_fireLight);

        _smokeParticles = CreateCampfireSmoke();
        _smokeParticles.Emitting = false;
        _smokeParticles.Visible = false;
        AddChild(_smokeParticles);

        _emberParticles = CreateEmberParticles();
        _emberParticles.Emitting = false;
        _emberParticles.Visible = false;
        AddChild(_emberParticles);
    }

    public override void _Process(double delta)
    {
        if (!IsLit || _fireLight == null) return;
        _flickerTime += (float)delta;
        float stepped = Mathf.Floor(_flickerTime * 8.0f) / 8.0f;
        float pulse = Mathf.Sin(stepped * 6.5f) * 0.30f + Mathf.Cos(stepped * 11.3f) * 0.14f;
        _fireLight.LightEnergy = 3.45f + pulse;
    }

    public void BindAndRestore(WorldTransitionManager manager, WorldProgressState progress)
    {
        if (progress.IsCampfireLit(CampfireId))
        {
            ApplyLitState();
        }
    }

    public void Interact(WorldTransitionManager manager)
    {
        if (IsLit)
        {
            manager.AutoSaveHostWorld("campfire_rest");
            manager.ShowToast("모닥불에서 잠시 숨을 돌렸습니다. (호스트 월드 자동 저장 완료)");
            return;
        }
        if (manager.Progress.TryLightCampfire(CampfireId))
        {
            ApplyLitState();
            manager.AutoSaveHostWorld("campfire_ignite");
            manager.ShowToast("야영지 모닥불이 점화되었습니다. (호스트 월드 자동 저장 완료)");
        }
    }

    public void ApplyLitState()
    {
        IsLit = true;
        if (_unlitVisual != null) _unlitVisual.Visible = false;
        if (_litPixelfx != null)
        {
            _litPixelfx.Visible = true;
            if (_litPixelfx.ActiveSprite == null) _litPixelfx.ReloadEffect();
        }
        if (_fireLight != null) _fireLight.Visible = true;
        if (_smokeParticles != null)
        {
            _smokeParticles.Visible = true;
            _smokeParticles.Emitting = true;
        }
        if (_emberParticles != null)
        {
            _emberParticles.Visible = true;
            _emberParticles.Emitting = true;
        }
    }

    private void EnsureStoneRingBase()
    {
        if (GetNodeOrNull("StoneRingBase") != null) return;
        var ringRoot = new Node3D { Name = "StoneRingBase" };
        AddChild(ringRoot);
        Material? stoneMat = ResourceLoader.Load<Material>("res://assets/materials/env/mat_mossy_stone.tres");
        var rockMesh = new BoxMesh { Size = new Vector3(0.26f, 0.16f, 0.22f), Material = stoneMat };
        const int count = 8;
        for (int i = 0; i < count; i++)
        {
            float a = (i / (float)count) * Mathf.Tau;
            ringRoot.AddChild(new MeshInstance3D
            {
                Mesh = rockMesh,
                Position = new Vector3(Mathf.Cos(a) * 0.48f, 0.08f, Mathf.Sin(a) * 0.44f),
                Rotation = new Vector3(0.0f, -a, 0.0f),
            });
        }
    }

    private static GpuParticles3D CreateCampfireSmoke()
    {
        var grad = new Gradient();
        grad.Offsets = new[] { 0.0f, 0.18f, 0.65f, 1.0f };
        grad.Colors = new[]
        {
            new Color(0.92f, 0.90f, 0.94f, 0.0f),
            new Color(0.88f, 0.88f, 0.92f, 0.30f),
            new Color(0.76f, 0.80f, 0.88f, 0.14f),
            new Color(0.70f, 0.74f, 0.84f, 0.0f),
        };
        var pm = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(0.06f, 0.03f, 0.06f),
            Direction = new Vector3(0.14f, 1.0f, -0.04f),
            Spread = 10.0f,
            InitialVelocityMin = 0.34f,
            InitialVelocityMax = 0.52f,
            Gravity = new Vector3(0.04f, 0.05f, 0.0f),
            ScaleMin = 0.32f,
            ScaleMax = 0.68f,
            ColorRamp = new GradientTexture1D { Gradient = grad },
        };

        Material? smokeMat = ResourceLoader.Load<Material>("res://assets/materials/env/mat_smoke_particle.tres");
        return new GpuParticles3D
        {
            Name = "CampfireSmoke",
            Position = new Vector3(0.0f, 1.06f, 0.0f),
            Amount = 8,
            Lifetime = 1.95,
            Preprocess = 1.2,
            FixedFps = 10,
            ProcessMaterial = pm,
            DrawPass1 = new QuadMesh { Size = new Vector2(0.24f, 0.24f), Material = smokeMat },
        };
    }

    private static GpuParticles3D CreateEmberParticles()
    {
        var grad = new Gradient();
        grad.Offsets = new[] { 0.0f, 0.25f, 0.80f, 1.0f };
        grad.Colors = new[]
        {
            new Color(1.0f, 0.92f, 0.52f, 1.0f),
            new Color(1.0f, 0.68f, 0.22f, 0.95f),
            new Color(0.96f, 0.34f, 0.12f, 0.70f),
            new Color(0.85f, 0.22f, 0.08f, 0.0f),
        };
        var pm = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(0.24f, 0.08f, 0.24f),
            Direction = new Vector3(0.10f, 1.0f, 0.0f),
            Spread = 28.0f,
            InitialVelocityMin = 0.65f,
            InitialVelocityMax = 1.35f,
            Gravity = new Vector3(0.0f, 0.15f, 0.0f),
            ScaleMin = 0.08f,
            ScaleMax = 0.16f,
            ColorRamp = new GradientTexture1D { Gradient = grad },
        };
        Material? moteMat = ResourceLoader.Load<Material>("res://assets/materials/env/mat_mote_particle.tres");
        return new GpuParticles3D
        {
            Name = "CampfireEmbers",
            Position = new Vector3(0.0f, 0.55f, 0.0f),
            Amount = 16,
            Lifetime = 1.8,
            Preprocess = 1.0,
            FixedFps = 12,
            ProcessMaterial = pm,
            DrawPass1 = new QuadMesh { Size = new Vector2(0.35f, 0.35f), Material = moteMat },
        };
    }
}
