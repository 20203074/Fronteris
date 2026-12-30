#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Fronteris.World;
using Godot;

namespace Fronteris.Lookdev;

public enum DioramaTimePreset
{
    Daylight = 0,
    GoldenAfternoon = 1,
    LanternNight = 2,
}

public sealed class RosterV2Manifest
{
    [JsonPropertyName("canvasSize")] public int CanvasSize { get; set; } = 256;
    [JsonPropertyName("baselineY")] public int BaselineY { get; set; } = 244;
    [JsonPropertyName("characters")] public List<RosterV2Character> Characters { get; set; } = new();
}

public sealed class RosterV2Character
{
    [JsonPropertyName("id")] public string Id { get; set; } = string.Empty;
    [JsonPropertyName("displayName")] public string DisplayName { get; set; } = string.Empty;
    [JsonPropertyName("subtitle")] public string Subtitle { get; set; } = string.Empty;
    [JsonPropertyName("basePath")] public string BasePath { get; set; } = string.Empty;
    [JsonPropertyName("normalPath")] public string NormalPath { get; set; } = string.Empty;
    [JsonPropertyName("defaultFacingRight")] public bool DefaultFacingRight { get; set; }
    [JsonPropertyName("accentColor")] public float[] AccentColor { get; set; } = { 1.0f, 0.85f, 0.42f };
}

/// <summary>
/// Standalone Octopath Traveler 0 / Elliot HD-2D 20m x 20m Diorama Benchmark Controller.
/// - Assembles 21 sculpted Blender .glb models from res://assets/models/diorama/ (0 primitive box houses, 0 2D card trees)
/// - Overrides every GLB material slot with external hot-swappable pixel PBR .tres materials in res://assets/materials/diorama/
/// - Configures Forward+ AgX tonemapper, SSAO, SSIL, diagonal Volumetric Fog god-rays, telephoto FOV (20/24/28 deg) + Auto DoF
/// - Drives 9 unaltered user-authored characters (res://assets/sprites/roster_v2/) with WASD bridge/stair walking,
///   8fps 2px integer chibi walk bounce, raycast contact shadow, and _normal.png L/R lighting relief.
/// </summary>
public partial class Hd2dDioramaController : Node3D
{
    private const string ModelsDir = "res://assets/models/diorama";
    private const string MaterialsDir = "res://assets/materials/diorama";
    private const string RosterManifestPath = "res://assets/sprites/roster_v2/roster_manifest.json";
    private const float SpritePixelSize = 0.0086f;
    private const float SpriteFootOffsetPx = 116.0f; // 256/2 - (256 - 244) = 116 -> feet y=243 sit dead-on Y=0.0!

    public DioramaTimePreset CurrentTimePreset { get; private set; } = DioramaTimePreset.GoldenAfternoon;
    public float CurrentFov { get; private set; } = 24.0f;
    public int CurrentRosterIndex { get; private set; }
    public string CurrentRosterId => _roster.Count > 0 ? _roster[CurrentRosterIndex].Id : string.Empty;
    public int RosterCount => _roster.Count;
    public int GlbInstancesLoaded { get; private set; }
    public bool HudVisible { get; private set; } = true;

    private readonly Dictionary<string, Material> _matCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<RosterV2Character> _roster = new();
    private readonly List<OmniLight3D> _lanternLights = new();
    private readonly List<OmniLight3D> _windowAccentLights = new();
    private readonly List<Node3D> _lineupActors = new();

    private Node3D _dioramaRoot = null!;
    private WorldEnvironment _worldEnv = null!;
    private Godot.Environment _env = null!;
    private ProceduralSkyMaterial _skyMat = null!;
    private DirectionalLight3D _sunLight = null!;
    private Camera3D _camera = null!;
    private CameraAttributesPractical _camAttrs = null!;

    private CharacterBody3D _player = null!;
    private Sprite3D _playerSprite = null!;
    private ShaderMaterial _playerSpriteMat = null!;
    private OmniLight3D _playerLantern = null!;
    private MeshInstance3D _contactShadow = null!;

    private PanelContainer _hudPanel = null!;
    private Label _hudLabel = null!;

    private Shader? _spriteShader;
    private StandardMaterial3D? _windowGlowMat;

    private Vector3 _camFocusCurrent = new(0.0f, 0.55f, 0.60f);
    private bool _facingRight;
    private float _walkBounceTimer;
    private int _walkBounceStep;
    private bool _lanternEnabled = true;

    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    public override void _Ready()
    {
        _spriteShader = ResourceLoader.Load<Shader>("res://assets/shaders/hd2d_pixel_sprite.gdshader");
        PreloadExternalMaterials();
        LoadRosterManifest();

        BuildEnvironmentAndLighting();
        BuildDioramaArchitectureAndNature();
        BuildAtmosphericParticles();
        BuildPlayerAndCamera();
        BuildMinimalHud();

        ApplyTimePreset(DioramaTimePreset.GoldenAfternoon);
        SetCameraFov(24.0f);
        SelectRosterCharacter(0);
        SnapCameraToPlayer();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo)
        {
            return;
        }

        switch (key.Keycode)
        {
            case Key.Key1:
                if (key.ShiftPressed) SelectRosterCharacter(0);
                else ApplyTimePreset(DioramaTimePreset.Daylight);
                GetViewport().SetInputAsHandled();
                break;
            case Key.Key2:
                if (key.ShiftPressed) SelectRosterCharacter(1);
                else ApplyTimePreset(DioramaTimePreset.GoldenAfternoon);
                GetViewport().SetInputAsHandled();
                break;
            case Key.Key3:
                if (key.ShiftPressed) SelectRosterCharacter(2);
                else ApplyTimePreset(DioramaTimePreset.LanternNight);
                GetViewport().SetInputAsHandled();
                break;
            case Key.Key4:
                SelectRosterCharacter(3);
                GetViewport().SetInputAsHandled();
                break;
            case Key.Key5:
                SelectRosterCharacter(4);
                GetViewport().SetInputAsHandled();
                break;
            case Key.Key6:
                SelectRosterCharacter(5);
                GetViewport().SetInputAsHandled();
                break;
            case Key.Key7:
                SelectRosterCharacter(6);
                GetViewport().SetInputAsHandled();
                break;
            case Key.Key8:
                SelectRosterCharacter(7);
                GetViewport().SetInputAsHandled();
                break;
            case Key.Key9:
                SelectRosterCharacter(8);
                GetViewport().SetInputAsHandled();
                break;
            case Key.Kp1: SelectRosterCharacter(0); GetViewport().SetInputAsHandled(); break;
            case Key.Kp2: SelectRosterCharacter(1); GetViewport().SetInputAsHandled(); break;
            case Key.Kp3: SelectRosterCharacter(2); GetViewport().SetInputAsHandled(); break;
            case Key.Kp4: SelectRosterCharacter(3); GetViewport().SetInputAsHandled(); break;
            case Key.Kp5: SelectRosterCharacter(4); GetViewport().SetInputAsHandled(); break;
            case Key.Kp6: SelectRosterCharacter(5); GetViewport().SetInputAsHandled(); break;
            case Key.Kp7: SelectRosterCharacter(6); GetViewport().SetInputAsHandled(); break;
            case Key.Kp8: SelectRosterCharacter(7); GetViewport().SetInputAsHandled(); break;
            case Key.Kp9: SelectRosterCharacter(8); GetViewport().SetInputAsHandled(); break;
            case Key.Tab:
            case Key.Bracketright:
                SelectRosterCharacter(CurrentRosterIndex + 1);
                GetViewport().SetInputAsHandled();
                break;
            case Key.Bracketleft:
                SelectRosterCharacter(CurrentRosterIndex - 1);
                GetViewport().SetInputAsHandled();
                break;
            case Key.F1:
                SetCameraFov(20.0f);
                GetViewport().SetInputAsHandled();
                break;
            case Key.F2:
                SetCameraFov(24.0f);
                GetViewport().SetInputAsHandled();
                break;
            case Key.F3:
                SetCameraFov(28.0f);
                GetViewport().SetInputAsHandled();
                break;
            case Key.H:
                SetHudVisible(!HudVisible);
                GetViewport().SetInputAsHandled();
                break;
            case Key.L:
                _lanternEnabled = !_lanternEnabled;
                ApplyTimePreset(CurrentTimePreset);
                GetViewport().SetInputAsHandled();
                break;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        Vector2 moveIn = Vector2.Zero;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) moveIn.Y -= 1.0f;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) moveIn.Y += 1.0f;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) moveIn.X -= 1.0f;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) moveIn.X += 1.0f;

        bool isMoving = moveIn.LengthSquared() > 0.01f;
        if (isMoving)
        {
            moveIn = moveIn.Normalized();
            if (Mathf.Abs(moveIn.X) > 0.08f)
            {
                SetFacingRight(moveIn.X > 0.0f);
            }
        }

        float speed = Input.IsKeyPressed(Key.Shift) ? 4.8f : 3.4f;
        Vector3 vel = _player.Velocity;
        vel.X = moveIn.X * speed;
        vel.Z = moveIn.Y * speed;
        if (_player.IsOnFloor())
        {
            vel.Y = -0.35f;
        }
        else
        {
            vel.Y = Mathf.Max(-14.0f, vel.Y - 22.0f * dt);
        }
        _player.Velocity = vel;
        _player.MoveAndSlide();

        // Keep player inside the 20m x 20m walkable village bounds (avoid walking into deep water off-bridge)
        Vector3 p = _player.GlobalPosition;
        p.X = Mathf.Clamp(p.X, -6.2f, 6.2f);
        p.Z = Mathf.Clamp(p.Z, -4.1f, 7.6f);
        if (p.Y < -0.35f)
        {
            p.Y = 0.05f;
        }
        _player.GlobalPosition = p;

        // 8fps stepped 2px integer chibi walk bounce (zero smooth float wobble!)
        if (isMoving)
        {
            _walkBounceTimer += dt;
            if (_walkBounceTimer >= 0.125f) // 8 fps
            {
                _walkBounceTimer -= 0.125f;
                _walkBounceStep = (_walkBounceStep + 1) % 4;
            }
            float pxBounce = (_walkBounceStep == 1 || _walkBounceStep == 3) ? 2.0f : 0.0f;
            _playerSprite.Offset = new Vector2(0.0f, SpriteFootOffsetPx + pxBounce);
        }
        else
        {
            _walkBounceTimer = 0.0f;
            _walkBounceStep = 0;
            _playerSprite.Offset = new Vector2(0.0f, SpriteFootOffsetPx);
        }

        UpdateContactShadowRaycast();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        UpdateTelephotoCameraAndAutoDof(dt);
        UpdateHudText();
    }

    // =========================================================================
    // PUBLIC API (Interactive Controls & Automated Benchmark Recorder Hooks)
    // =========================================================================
    public void SetCameraFov(float fovDeg)
    {
        CurrentFov = Mathf.Clamp(fovDeg, 16.0f, 36.0f);
        if (_camera != null)
        {
            _camera.Fov = CurrentFov;
        }
        UpdateHudText();
    }

    public void SetHudVisible(bool visible)
    {
        HudVisible = visible;
        if (_hudPanel != null)
        {
            _hudPanel.Visible = visible;
        }
    }

    public void SetPlayerWorldPosition(Vector3 pos, bool faceRight = false)
    {
        _player.GlobalPosition = pos;
        _player.Velocity = Vector3.Zero;
        SetFacingRight(faceRight);
        UpdateContactShadowRaycast();
        SnapCameraToPlayer();
    }

    public void SetFacingRight(bool right)
    {
        _facingRight = right;
        if (_roster.Count == 0 || _playerSprite == null) return;
        RosterV2Character ch = _roster[CurrentRosterIndex];
        bool flip = ch.DefaultFacingRight ? !right : right;
        _playerSprite.FlipH = flip;
        _playerSpriteMat?.SetShaderParameter("flip_h", flip);
    }

    public void SelectRosterCharacter(int index)
    {
        if (_roster.Count == 0) return;
        CurrentRosterIndex = ((index % _roster.Count) + _roster.Count) % _roster.Count;
        RosterV2Character ch = _roster[CurrentRosterIndex];

        Texture2D? baseTex = LoadTex(ch.BasePath);
        Texture2D? normTex = LoadTex(ch.NormalPath);
        if (baseTex != null)
        {
            _playerSprite.Texture = baseTex;
            _playerSpriteMat.SetShaderParameter("albedo_tex", baseTex);
        }
        if (normTex != null)
        {
            _playerSpriteMat.SetShaderParameter("normal_tex", normTex);
            _playerSpriteMat.SetShaderParameter("use_normal_map", true);
        }
        else
        {
            _playerSpriteMat.SetShaderParameter("use_normal_map", false);
        }

        SetFacingRight(_facingRight);
        UpdateHudText();
    }

    public void ApplyTimePreset(DioramaTimePreset preset)
    {
        CurrentTimePreset = preset;
        if (_env == null || _sunLight == null || _skyMat == null) return;

        switch (preset)
        {
            case DioramaTimePreset.Daylight:
                // [1] Crisp Daylight — clear sunlit village showing sculpted eaves, stone stairs, rocks & transparent stream!
                _skyMat.SkyTopColor = new Color(0.24f, 0.44f, 0.72f);
                _skyMat.SkyHorizonColor = new Color(0.68f, 0.77f, 0.84f);
                _skyMat.GroundBottomColor = new Color(0.16f, 0.17f, 0.14f);
                _skyMat.GroundHorizonColor = new Color(0.46f, 0.48f, 0.42f);

                _sunLight.RotationDegrees = new Vector3(-46.0f, -34.0f, 0.0f);
                _sunLight.LightColor = new Color(1.0f, 0.94f, 0.84f);
                _sunLight.LightEnergy = 2.30f;
                _sunLight.LightVolumetricFogEnergy = 1.40f;

                _env.BackgroundEnergyMultiplier = 1.0f;
                _env.AmbientLightColor = new Color(0.62f, 0.70f, 0.82f);
                _env.AmbientLightEnergy = 0.52f;
                _env.TonemapExposure = 1.02f;
                _env.TonemapAgxWhite = 4.6f;
                _env.TonemapAgxContrast = 1.24f;
                _env.GlowIntensity = 0.30f;
                _env.GlowBloom = 0.10f;

                _env.VolumetricFogEnabled = true;
                _env.VolumetricFogDensity = 0.0028f;
                _env.VolumetricFogAlbedo = new Color(0.95f, 0.94f, 0.88f);
                _env.VolumetricFogEmission = new Color(0.08f, 0.09f, 0.10f);
                _env.VolumetricFogEmissionEnergy = 0.05f;
                _env.VolumetricFogAnisotropy = 0.65f;
                _env.VolumetricFogLength = 34.0f;
                _env.VolumetricFogAmbientInject = 0.12f;

                SetLanternAndWindowEnergy(0.42f, 0.30f, 0.75f, 0.35f);
                _playerSpriteMat?.SetShaderParameter("light_energy_scale", 0.90f);
                _playerSpriteMat?.SetShaderParameter("diffuse_soft_knee", 0.56f);
                _playerSpriteMat?.SetShaderParameter("diffuse_max_clamp", 0.92f);
                break;

            case DioramaTimePreset.GoldenAfternoon:
                // [2] Octopath Traveler 0 / Elliot Golden Afternoon — diagonal amber sun, crisp SSAO & razor-clean volumetric god-rays!
                _skyMat.SkyTopColor = new Color(0.22f, 0.35f, 0.58f);
                _skyMat.SkyHorizonColor = new Color(0.92f, 0.67f, 0.42f);
                _skyMat.GroundBottomColor = new Color(0.15f, 0.13f, 0.10f);
                _skyMat.GroundHorizonColor = new Color(0.46f, 0.36f, 0.25f);

                // Diagonal afternoon sun slicing cleanly through eaves & trees (Phase 1 Visual Fix #2: halved haze veil, crisp god-rays!)
                _sunLight.RotationDegrees = new Vector3(-23.0f, -46.0f, 0.0f);
                _sunLight.LightColor = new Color(1.0f, 0.84f, 0.58f);
                _sunLight.LightEnergy = 2.60f;
                _sunLight.LightVolumetricFogEnergy = 11.5f;

                _env.BackgroundEnergyMultiplier = 0.96f;
                _env.AmbientLightColor = new Color(0.52f, 0.56f, 0.72f);
                _env.AmbientLightEnergy = 0.42f;
                _env.TonemapExposure = 1.04f;
                _env.TonemapAgxWhite = 4.6f;
                _env.TonemapAgxContrast = 1.26f;
                _env.GlowIntensity = 0.38f;
                _env.GlowBloom = 0.13f;

                // Crystal-clear atmosphere with forward-scattered golden diagonal sunbeams (ZERO muddy brown veil!)
                _env.VolumetricFogEnabled = true;
                _env.VolumetricFogDensity = 0.0042f;
                _env.VolumetricFogAlbedo = new Color(1.0f, 0.90f, 0.70f);
                _env.VolumetricFogEmission = new Color(0.10f, 0.07f, 0.03f);
                _env.VolumetricFogEmissionEnergy = 0.005f;
                _env.VolumetricFogAnisotropy = 0.89f;
                _env.VolumetricFogLength = 46.0f;
                _env.VolumetricFogAmbientInject = 0.02f;

                SetLanternAndWindowEnergy(1.55f, 0.85f, 1.95f, 0.70f);
                _playerSpriteMat?.SetShaderParameter("light_energy_scale", 0.92f);
                _playerSpriteMat?.SetShaderParameter("diffuse_soft_knee", 0.58f);
                _playerSpriteMat?.SetShaderParameter("diffuse_max_clamp", 0.94f);
                break;

            case DioramaTimePreset.LanternNight:
                // [3] Deep Indigo Lantern Night Chiaroscuro — glowing amber lanterns, leaded windows, water shimmer & crisp _normal.png relief!
                _skyMat.SkyTopColor = new Color(0.02f, 0.05f, 0.14f);
                _skyMat.SkyHorizonColor = new Color(0.07f, 0.13f, 0.27f);
                _skyMat.GroundBottomColor = new Color(0.02f, 0.03f, 0.08f);
                _skyMat.GroundHorizonColor = new Color(0.05f, 0.09f, 0.18f);

                _sunLight.RotationDegrees = new Vector3(-40.0f, 38.0f, 0.0f);
                _sunLight.LightColor = new Color(0.48f, 0.66f, 0.96f);
                _sunLight.LightEnergy = 0.56f;
                _sunLight.LightVolumetricFogEnergy = 1.4f;

                _env.BackgroundEnergyMultiplier = 0.42f;
                _env.AmbientLightColor = new Color(0.18f, 0.26f, 0.46f);
                _env.AmbientLightEnergy = 0.34f;
                _env.TonemapExposure = 1.08f;
                _env.TonemapAgxWhite = 4.4f;
                _env.TonemapAgxContrast = 1.28f;
                _env.GlowIntensity = 0.56f;
                _env.GlowBloom = 0.22f;

                _env.VolumetricFogEnabled = true;
                _env.VolumetricFogDensity = 0.0065f;
                _env.VolumetricFogAlbedo = new Color(0.24f, 0.38f, 0.62f);
                _env.VolumetricFogEmission = new Color(0.03f, 0.06f, 0.12f);
                _env.VolumetricFogEmissionEnergy = 0.04f;
                _env.VolumetricFogAnisotropy = 0.66f;
                _env.VolumetricFogLength = 40.0f;
                _env.VolumetricFogAmbientInject = 0.08f;

                SetLanternAndWindowEnergy(4.40f, 2.45f, 3.85f, 2.15f);
                _playerSpriteMat?.SetShaderParameter("light_energy_scale", 1.15f);
                _playerSpriteMat?.SetShaderParameter("diffuse_soft_knee", 0.78f);
                _playerSpriteMat?.SetShaderParameter("diffuse_max_clamp", 1.18f);
                break;
        }
        UpdateHudText();
    }

    public void ApplyTimePresetByIndex(int idx)
    {
        ApplyTimePreset((DioramaTimePreset)Mathf.Clamp(idx, 0, 2));
    }

    /// <summary>
    /// Displays all 9 unaltered user characters staged naturally across the village plaza,
    /// arched stone bridge, and upper stone stairs for D4_roster_9_lineup_in_diorama.png.
    /// </summary>
    public void SetNineCharacterLineupVisible(bool visible)
    {
        foreach (Node3D actor in _lineupActors)
        {
            if (IsInstanceValid(actor)) actor.QueueFree();
        }
        _lineupActors.Clear();

        _player.Visible = !visible;
        if (!visible || _roster.Count == 0) return;

        // 9 unobstructed hero staging spots across cobble plaza, arched stone bridge & upper stone terrace!
        (Vector3 pos, bool faceRight)[] spots =
        {
            (new Vector3(-1.05f, 0.02f,  0.35f), true),   // [0] holy_knight — center-left plaza hero
            (new Vector3( 0.05f, 0.02f,  0.15f), false),  // [1] priest — center plaza
            (new Vector3( 1.15f, 0.02f,  0.42f), false),  // [2] archer — center-right plaza
            (new Vector3(-2.05f, 0.02f,  0.88f), true),   // [3] fire_wizard — west plaza cleanly clear of well & signpost!
            (new Vector3( 2.15f, 0.02f,  0.88f), false),  // [4] flame_rogue — east plaza cleanly clear of stall!
            (new Vector3(-0.72f, 0.48f,  4.05f), true),   // [5] axe_warrior — standing proudly on arched stone bridge!
            (new Vector3( 0.72f, 0.45f,  4.50f), false),  // [6] fox_enchanter — on arched stone bridge right!
            (new Vector3(-0.85f, 1.27f, -2.28f), true),   // [7] lunar_striker — upper terrace front lip, 100% IN FRONT of Guild porch pillars!
            (new Vector3( 0.85f, 1.27f, -2.28f), false),  // [8] shadow_witch — upper terrace front lip, 100% IN FRONT of Guild porch pillars!
        };

        for (int i = 0; i < Mathf.Min(_roster.Count, spots.Length); i++)
        {
            RosterV2Character ch = _roster[i];
            (Vector3 pos, bool faceRight) = spots[i];

            var holder = new Node3D { Name = $"Lineup_{ch.Id}", Position = pos };
            Sprite3D spr = CreateRosterSprite3D(ch, faceRight);
            holder.AddChild(spr);

            MeshInstance3D blob = CreateContactShadowDisc();
            blob.Position = new Vector3(0.0f, 0.02f, 0.0f);
            holder.AddChild(blob);

            AddChild(holder);
            _lineupActors.Add(holder);
        }

        // Frame all 9 characters across bridge, cobble plaza, stairs, rooftops, 3D trees, cliffs & sky!
        _camFocusCurrent = new Vector3(0.0f, 1.82f, 0.05f);
        UpdateTelephotoCameraImmediate(_camFocusCurrent);
    }

    public Vector3 GetPlayerWorldPosition()
    {
        return _player != null ? _player.GlobalPosition : Vector3.Zero;
    }

    public void SnapCameraToPlayer()
    {
        if (_player == null) return;
        _camFocusCurrent = new Vector3(
            Mathf.Clamp(_player.GlobalPosition.X * 0.50f, -2.8f, 2.8f),
            _player.GlobalPosition.Y + 1.88f,
            Mathf.Clamp(_player.GlobalPosition.Z * 0.45f - 0.85f, -2.5f, 2.5f));
        UpdateTelephotoCameraImmediate(_camFocusCurrent);
    }

    // =========================================================================
    // INTERNAL SCENE CONSTRUCTION (100% EXTERNAL GLB + EXTERNAL .TRES)
    // =========================================================================
    private void PreloadExternalMaterials()
    {
        string[] matNames =
        {
            "mat_diorama_cobble", "mat_diorama_dirt", "mat_diorama_grass",
            "mat_diorama_stone_wall", "mat_diorama_cliff_rock", "mat_diorama_plaster",
            "mat_diorama_timber", "mat_diorama_roof_terracotta", "mat_diorama_roof_slate",
            "mat_diorama_foliage_deep", "mat_diorama_foliage_warm",
            "mat_diorama_leaf_card_deep", "mat_diorama_leaf_card_warm", "mat_diorama_leaf_card_gold",
            "mat_diorama_bark",
            "mat_diorama_iron", "mat_diorama_window_glow", "mat_diorama_fabric_awning",
            "mat_diorama_flowers", "mat_diorama_water_bed", "mat_diorama_plaza_ground",
            "mat_diorama_water",
        };
        foreach (string name in matNames)
        {
            string path = $"{MaterialsDir}/{name}.tres";
            if (ResourceLoader.Exists(path))
            {
                Material? mat = ResourceLoader.Load<Material>(path);
                if (mat != null)
                {
                    if (name == "mat_diorama_window_glow" && mat is StandardMaterial3D sm)
                    {
                        _windowGlowMat = (StandardMaterial3D)sm.Duplicate();
                        _matCache[name] = _windowGlowMat;
                    }
                    else
                    {
                        _matCache[name] = mat;
                    }
                }
            }
        }
    }

    private void LoadRosterManifest()
    {
        if (!FileAccess.FileExists(RosterManifestPath)) return;
        string raw = FileAccess.GetFileAsString(RosterManifestPath);
        RosterV2Manifest? man = JsonSerializer.Deserialize<RosterV2Manifest>(raw, JsonOpts);
        if (man != null && man.Characters.Count > 0)
        {
            _roster.AddRange(man.Characters);
        }
    }

    private void BuildEnvironmentAndLighting()
    {
        _skyMat = new ProceduralSkyMaterial
        {
            SkyCurve = 0.22f,
            GroundCurve = 0.08f,
            SunAngleMax = 28.0f,
            SunCurve = 0.14f,
        };
        var sky = new Sky { SkyMaterial = _skyMat };

        _env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = sky,
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightSkyContribution = 0.35f,
            TonemapMode = Godot.Environment.ToneMapper.Agx,
            TonemapExposure = 1.04f,
            TonemapAgxWhite = 4.4f,
            TonemapAgxContrast = 1.28f,
            SsaoEnabled = true,
            SsaoRadius = 1.15f,
            SsaoIntensity = 2.15f,
            SsaoPower = 1.55f,
            SsaoDetail = 0.65f,
            SsilEnabled = true,
            SsilRadius = 3.2f,
            SsilIntensity = 0.72f,
            SsilSharpness = 0.90f,
            GlowEnabled = true,
            GlowNormalized = true,
            GlowIntensity = 0.44f,
            GlowBloom = 0.16f,
            GlowHdrThreshold = 1.08f,
            GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive,
            VolumetricFogEnabled = true,
        };

        _worldEnv = new WorldEnvironment { Name = "WorldEnvironment", Environment = _env };
        AddChild(_worldEnv);

        _sunLight = new DirectionalLight3D
        {
            Name = "DirectionalSunLight",
            ShadowEnabled = true,
            ShadowBias = 0.03f,
            ShadowNormalBias = 1.45f,
            ShadowBlur = 1.15f,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
            DirectionalShadowMaxDistance = 42.0f,
            DirectionalShadowBlendSplits = true,
        };
        AddChild(_sunLight);
    }

    private void BuildDioramaArchitectureAndNature()
    {
        _dioramaRoot = new Node3D { Name = "DioramaWorld" };
        AddChild(_dioramaRoot);

        // 1. Continuous 3-tier sculpted ground terrain (force-bound external 4-layer pixel shader, layer 4 for clean planar water!)
        Node3D? terrain = SpawnGlb("terrain_diorama_base.glb", Vector3.Zero, 0.0f, 1.0f, addTrimeshCollision: true, renderLayerMask: 4, forceMaterial: "mat_diorama_plaza_ground");
        if (terrain != null) terrain.Name = "TerrainDioramaBase";

        // 2. Sculpted stone retaining wall + central 7-step staircase + curved S-channel canal curbs
        //    (Use dedicated invisible smooth ramp collider for the 7 vertical steps so CharacterBody3D glides up to y=+1.25m!)
        SpawnGlb("terrace_retaining_stairs.glb", Vector3.Zero, 0.0f, 1.0f, addTrimeshCollision: false);
        BuildSmoothStairAndRetainingColliders();

        // 3. Hero walkable arched stone bridge spanning the S-curve canal at z=+4.35
        SpawnGlb("bridge_arched_stone.glb", new Vector3(0.0f, 0.0f, 4.35f), 0.0f, 1.0f, addTrimeshCollision: true);

        // 4. Translucent S-curve stream water + real-time planar reflector (at exact y = -0.52m!)
        Node3D? waterNode = SpawnGlb("stream_water_ribbon.glb", new Vector3(0.0f, -0.52f, 0.0f), 0.0f, 1.0f, addTrimeshCollision: false, renderLayerMask: 2, forceMaterial: "mat_diorama_water");
        MeshInstance3D? waterMesh = FindFirstMeshInstance(waterNode);
        if (waterMesh != null)
        {
            waterMesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            var reflector = new WaterPlanarReflector
            {
                Name = "StreamPlanarReflector",
                WaterSurfaceMesh = waterMesh,
                ShapeMode = 0,
                FlowVelocity = new Vector2(1.25f, 0.0f),
                StreamCenterX = 0.0f,
                StreamHalfWidth = 1.48f,
                StreamMeanderAmp = 0.85f,
                StreamMeanderFreq = 0.34f,
                ReflectionStrength = 0.28f,
            };
            _dioramaRoot.AddChild(reflector);
        }

        // 5. Three Hero Sculpted Medieval Timber-Framed Buildings framing the plaza & upper terrace!
        SpawnGlb("building_tavern_left.glb", new Vector3(-6.15f, 0.0f, -0.15f), 20.0f, 1.0f, addTrimeshCollision: true);
        SpawnGlb("building_guild_center.glb", new Vector3(-0.30f, 1.25f, -5.55f), 2.0f, 1.0f, addTrimeshCollision: true);
        SpawnGlb("building_bakery_right.glb", new Vector3(6.25f, 0.0f, 0.15f), -18.0f, 1.0f, addTrimeshCollision: true);
        // Cozy upper-right cottage annex completing the upper terrace skyline!
        SpawnGlb("building_bakery_right.glb", new Vector3(5.65f, 1.25f, -5.35f), -26.0f, 0.88f, addTrimeshCollision: true);

        // Warm cozy window bounce accents hugging the Tavern, Guild Hall, and Bakery facades
        AddWindowBounceLight(new Vector3(-4.15f, 1.85f, 1.25f), new Color(1.0f, 0.72f, 0.36f), 5.2f);
        AddWindowBounceLight(new Vector3(-0.30f, 2.85f, -3.35f), new Color(1.0f, 0.74f, 0.38f), 6.2f);
        AddWindowBounceLight(new Vector3(4.35f, 1.65f, 1.45f), new Color(1.0f, 0.72f, 0.36f), 5.0f);

        // 6. Layered Sculpted Mountain Cliff Backdrop & Flanking Crags (zero primitive boxes!)
        SpawnGlb("cliff_backdrop_cluster.glb", new Vector3(-6.4f, 1.45f, -8.5f), 12.0f, 1.25f);
        SpawnGlb("cliff_backdrop_cluster.glb", new Vector3(-0.2f, 1.65f, -9.6f), -6.0f, 1.38f);
        SpawnGlb("cliff_backdrop_cluster.glb", new Vector3(6.4f, 1.40f, -8.4f), -16.0f, 1.25f);
        SpawnGlb("cliff_backdrop_cluster.glb", new Vector3(-9.4f, 0.35f, -4.3f), 74.0f, 1.05f);
        SpawnGlb("cliff_backdrop_cluster.glb", new Vector3(9.4f, 0.35f, -3.9f), -70.0f, 1.05f);

        // 7. 12 Multi-Tier Sculpted 3D Broadleaf & Autumn-Gold Trees (ZERO flat cards, ZERO cones/spheres!)
        (string glb, Vector3 pos, float yaw, float scl)[] trees =
        {
            ("tree_broadleaf_sculpted.glb", new Vector3(-4.55f, 1.25f, -4.85f),  18.0f, 1.06f),
            ("tree_autumn_sculpted.glb",    new Vector3( 3.15f, 1.25f, -5.65f), -32.0f, 1.02f),
            ("tree_broadleaf_sculpted.glb", new Vector3(-7.75f, 1.10f, -3.45f),  64.0f, 1.12f),
            ("tree_broadleaf_sculpted.glb", new Vector3( 8.20f, 0.90f, -2.55f), -52.0f, 1.08f),
            ("tree_autumn_sculpted.glb",    new Vector3(-3.20f, 3.05f, -8.25f),  40.0f, 1.10f),
            ("tree_broadleaf_sculpted.glb", new Vector3( 2.45f, 3.15f, -8.55f), -18.0f, 1.16f),
            ("tree_broadleaf_sculpted.glb", new Vector3( 0.45f, 3.45f, -9.20f),  85.0f, 1.05f),
            ("tree_broadleaf_sculpted.glb", new Vector3(-7.85f, 0.00f,  3.55f),  25.0f, 0.96f),
            ("tree_autumn_sculpted.glb",    new Vector3( 8.05f, 0.00f,  3.35f), -44.0f, 0.94f),
            ("tree_broadleaf_sculpted.glb", new Vector3(-7.40f, 0.00f,  6.55f), 110.0f, 0.88f),
            ("tree_broadleaf_sculpted.glb", new Vector3( 7.55f, 0.00f,  6.20f), -95.0f, 0.88f),
            ("tree_autumn_sculpted.glb",    new Vector3(-6.20f, 2.75f, -7.80f),  12.0f, 0.95f),
        };
        foreach (var t in trees)
        {
            SpawnGlb(t.glb, t.pos, t.yaw, t.scl);
        }

        // 8. High-Density Village Plaza & Terrace Props (well, market stall, cart, barrels/crates, benches, planters, signpost!)
        SpawnGlb("prop_stone_well.glb", new Vector3(-3.15f, 0.0f, 0.45f), 16.0f, 1.0f, addTrimeshCollision: true);
        SpawnGlb("prop_market_stall.glb", new Vector3(3.55f, 0.0f, 0.72f), -24.0f, 1.0f, addTrimeshCollision: true);
        SpawnGlb("prop_wooden_cart.glb", new Vector3(2.85f, 0.0f, -1.18f), 156.0f, 1.0f, addTrimeshCollision: true);
        SpawnGlb("prop_barrel_crate_cluster.glb", new Vector3(4.85f, 0.0f, -1.42f), -18.0f, 1.0f);
        SpawnGlb("prop_barrel_crate_cluster.glb", new Vector3(-4.55f, 0.0f, -1.48f), 26.0f, 0.95f);
        SpawnGlb("prop_barrel_crate_cluster.glb", new Vector3(-3.95f, 1.25f, -3.85f), 14.0f, 0.92f);

        SpawnGlb("prop_wooden_bench.glb", new Vector3(-2.65f, 0.0f, -1.48f), 8.0f, 1.0f);
        SpawnGlb("prop_wooden_bench.glb", new Vector3(2.55f, 1.25f, -3.55f), -12.0f, 1.0f);
        SpawnGlb("prop_village_signpost.glb", new Vector3(-3.75f, 0.0f, 2.15f), 18.0f, 1.0f);

        // Flower planters flanking stairs, tavern, market & foreground corners
        SpawnGlb("prop_flower_planter.glb", new Vector3(-1.95f, 0.0f, -1.55f), 0.0f, 0.92f);
        SpawnGlb("prop_flower_planter.glb", new Vector3(1.95f, 0.0f, -1.55f), 0.0f, 0.92f);
        SpawnGlb("prop_flower_planter.glb", new Vector3(-1.75f, 1.25f, -3.35f), 6.0f, 0.95f);
        SpawnGlb("prop_flower_planter.glb", new Vector3(1.75f, 1.25f, -3.35f), -6.0f, 0.95f);
        SpawnGlb("prop_flower_planter.glb", new Vector3(-4.35f, 0.0f, 1.75f), 22.0f, 0.95f);

        // 9. Four Wrought-Iron Street Lanterns with Warm Amber OmniLight3D Pools!
        SpawnStreetLantern(new Vector3(-1.78f, 0.0f, 2.55f), 0.0f);      // West bridgehead (arm extends +X)
        SpawnStreetLantern(new Vector3(2.35f, 0.0f, 1.95f), 180.0f);     // East plaza/market (arm extends -X)
        SpawnStreetLantern(new Vector3(-2.15f, 1.25f, -2.65f), 0.0f);    // Upper stairs west
        SpawnStreetLantern(new Vector3(3.35f, 1.25f, -2.75f), 180.0f);   // Upper terrace east

        // 10. Foreground Side-Corner Framing ONLY (keeps central foreground 100% clear of DoF obstruction!)
        SpawnGlb("prop_stone_low_wall.glb", new Vector3(-5.55f, 0.0f, 7.15f), 12.0f, 1.0f);
        SpawnGlb("prop_stone_low_wall.glb", new Vector3(5.55f, 0.0f, 6.95f), -14.0f, 1.0f);
        SpawnGlb("prop_flower_planter.glb", new Vector3(-4.05f, 0.0f, 7.05f), 12.0f, 0.95f);
        SpawnGlb("prop_flower_planter.glb", new Vector3(4.05f, 0.0f, 6.85f), -14.0f, 0.95f);

        // 11. Sculpted Riverside Mossy Boulders & Bushes framing the S-curve canal and building foundations
        (Vector3 pos, float yaw, float scl)[] rocks =
        {
            (new Vector3(-3.85f, -0.42f, 5.10f),  24.0f, 0.62f),
            (new Vector3(-2.15f, -0.40f, 5.35f), -42.0f, 0.50f),
            (new Vector3( 2.45f, -0.42f, 4.85f),  55.0f, 0.56f),
            (new Vector3( 4.65f, -0.42f, 4.15f), -18.0f, 0.64f),
            (new Vector3(-5.35f, -0.22f, 2.45f),  72.0f, 0.58f),
            (new Vector3( 5.45f, -0.24f, 2.25f), -64.0f, 0.60f),
        };
        foreach (var r in rocks) SpawnGlb("cliff_rock_outcrop.glb", r.pos, r.yaw, r.scl);

        (Vector3 pos, float yaw, float scl)[] bushes =
        {
            (new Vector3(-5.15f, 0.00f,  5.95f),  15.0f, 0.80f),
            (new Vector3( 5.25f, 0.00f,  5.65f), -22.0f, 0.78f),
            (new Vector3(-3.55f, 0.00f,  2.55f),  48.0f, 0.68f),
            (new Vector3( 4.55f, 0.00f,  2.35f), -35.0f, 0.72f),
            (new Vector3(-5.30f, 1.25f, -3.15f),  30.0f, 0.82f),
            (new Vector3( 4.55f, 1.25f, -3.25f), -45.0f, 0.78f),
            (new Vector3(-2.95f, 1.25f, -4.45f),  80.0f, 0.76f),
            (new Vector3( 2.35f, 1.25f, -4.65f), -70.0f, 0.74f),
        };
        foreach (var b in bushes) SpawnGlb("bush_cluster_sculpted.glb", b.pos, b.yaw, b.scl);
    }

    private void BuildSmoothStairAndRetainingColliders()
    {
        var body = new StaticBody3D { Name = "SmoothStairsAndWallsCollider" };
        // Smooth 32-degree ramp hugging the exact top noses of the 7 stone stairs (Godot Z: -1.10 -> -3.10, Y: 0.0 -> +1.25)
        float rampLen = Mathf.Sqrt(2.0f * 2.0f + 1.25f * 1.25f); // 2.358m
        float rampDeg = Mathf.RadToDeg(Mathf.Atan2(1.25f, 2.0f)); // 32.0 deg
        body.AddChild(new CollisionShape3D
        {
            Name = "StairWalkRamp",
            Shape = new BoxShape3D { Size = new Vector3(2.58f, 0.16f, rampLen + 0.18f) },
            Position = new Vector3(0.0f, 0.58f, -2.10f),
            RotationDegrees = new Vector3(rampDeg, 0.0f, 0.0f),
        });
        // Left & right stair cheek-walls and retaining walls flanking the staircase
        foreach (float side in new[] { -1.0f, 1.0f })
        {
            body.AddChild(new CollisionShape3D
            {
                Name = side < 0 ? "RetainingWallLeft" : "RetainingWallRight",
                Shape = new BoxShape3D { Size = new Vector3(8.8f, 1.9f, 0.90f) },
                Position = new Vector3(side * 5.85f, 0.95f, -2.45f),
            });
            body.AddChild(new CollisionShape3D
            {
                Name = side < 0 ? "StairCheekLeft" : "StairCheekRight",
                Shape = new BoxShape3D { Size = new Vector3(0.46f, 1.6f, 2.10f) },
                Position = new Vector3(side * 1.48f, 0.80f, -2.15f),
            });
        }
        _dioramaRoot.AddChild(body);
    }

    private void SpawnStreetLantern(Vector3 pos, float yawDeg)
    {
        Node3D? inst = SpawnGlb("prop_street_lantern.glb", pos, yawDeg, 1.0f);
        if (inst == null) return;
        float rad = Mathf.DegToRad(yawDeg);
        Vector3 localArm = new Vector3(0.54f, 2.04f, 0.0f).Rotated(Vector3.Up, rad);
        var light = new OmniLight3D
        {
            Name = $"LanternLight_{_lanternLights.Count}",
            Position = pos + localArm,
            LightColor = new Color(1.0f, 0.74f, 0.36f),
            LightEnergy = 1.65f,
            OmniRange = 6.6f,
            OmniAttenuation = 1.35f,
            ShadowEnabled = false,
        };
        _dioramaRoot.AddChild(light);
        _lanternLights.Add(light);
    }

    private void AddWindowBounceLight(Vector3 pos, Color col, float range)
    {
        var light = new OmniLight3D
        {
            Name = $"WindowAccent_{_windowAccentLights.Count}",
            Position = pos,
            LightColor = col,
            LightEnergy = 0.95f,
            OmniRange = range,
            OmniAttenuation = 1.45f,
            ShadowEnabled = false,
        };
        _dioramaRoot.AddChild(light);
        _windowAccentLights.Add(light);
    }

    private void SetLanternAndWindowEnergy(float lanternEnergy, float windowLightEnergy, float windowEmission, float playerLanternEnergy)
    {
        float lScale = _lanternEnabled ? 1.0f : 0.0f;
        foreach (OmniLight3D l in _lanternLights) l.LightEnergy = lanternEnergy * lScale;
        foreach (OmniLight3D w in _windowAccentLights) w.LightEnergy = windowLightEnergy;
        if (_windowGlowMat != null) _windowGlowMat.EmissionEnergyMultiplier = windowEmission;
        if (_playerLantern != null) _playerLantern.LightEnergy = playerLanternEnergy * lScale;
    }

    private void BuildAtmosphericParticles()
    {
        // 1. Subtle golden floating sunbeam dust motes (minimal count = 26 so view stays crystal-clean!)
        Texture2D? moteTex = LoadTex("res://assets/vfx/env/pixel_mote.png");
        if (moteTex != null)
        {
            var moteMat = new StandardMaterial3D
            {
                AlbedoTexture = moteTex,
                AlbedoColor = new Color(1.0f, 0.90f, 0.62f, 0.52f),
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            };
            var proc = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(7.5f, 2.2f, 5.5f),
                Gravity = new Vector3(0.06f, 0.04f, 0.0f),
                InitialVelocityMin = 0.04f,
                InitialVelocityMax = 0.14f,
                ScaleMin = 0.45f,
                ScaleMax = 0.90f,
                Color = new Color(1.0f, 0.92f, 0.68f, 0.48f),
            };
            var motes = new GpuParticles3D
            {
                Name = "SubtleSunbeamMotes",
                Position = new Vector3(0.0f, 2.2f, 0.0f),
                Amount = 26,
                Lifetime = 5.5,
                Preprocess = 3.0,
                ProcessMaterial = proc,
                DrawPass1 = new QuadMesh { Size = new Vector2(0.08f, 0.08f), Material = moteMat },
            };
            _dioramaRoot.AddChild(motes);
        }

        // 2. Whisper-thin translucent chimney smoke wisps (ONLY on distant upper Guild Hall & Tavern chimneys!)
        Texture2D? smokeTex = LoadTex("res://assets/vfx/env/pixel_smoke.png");
        if (smokeTex != null)
        {
            SpawnChimneySmokeWisp(new Vector3(-2.12f, 7.45f, -6.32f), smokeTex, "GuildChimneyWisp");
            SpawnChimneySmokeWisp(new Vector3(-4.88f, 6.22f, -0.58f), smokeTex, "TavernChimneyWisp");
        }
    }

    private void SpawnChimneySmokeWisp(Vector3 pos, Texture2D tex, string nodeName)
    {
        var grad = new Gradient();
        grad.SetColor(0, new Color(0.88f, 0.86f, 0.84f, 0.24f));
        grad.SetColor(1, new Color(0.88f, 0.86f, 0.84f, 0.0f));
        var gradTex = new GradientTexture1D { Gradient = grad };

        var smokeMat = new StandardMaterial3D
        {
            AlbedoTexture = tex,
            VertexColorUseAsAlbedo = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
        };
        var proc = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 0.06f,
            Direction = new Vector3(0.32f, 1.0f, -0.10f).Normalized(),
            Spread = 12.0f,
            Gravity = new Vector3(0.14f, 0.06f, 0.0f),
            InitialVelocityMin = 0.35f,
            InitialVelocityMax = 0.55f,
            ScaleMin = 0.40f,
            ScaleMax = 0.95f,
            ColorRamp = gradTex,
        };
        var p = new GpuParticles3D
        {
            Name = nodeName,
            Position = pos,
            Amount = 7,
            Lifetime = 2.6,
            Preprocess = 2.0,
            ProcessMaterial = proc,
            DrawPass1 = new QuadMesh { Size = new Vector2(0.28f, 0.28f), Material = smokeMat },
        };
        _dioramaRoot.AddChild(p);
    }

    private void BuildPlayerAndCamera()
    {
        _player = new CharacterBody3D
        {
            Name = "DioramaPlayer",
            Position = new Vector3(0.0f, 0.05f, 0.45f),
            FloorMaxAngle = Mathf.DegToRad(48.0f),
            FloorSnapLength = 0.35f,
        };
        var col = new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.24f, Height = 1.05f },
            Position = new Vector3(0.0f, 0.54f, 0.0f),
        };
        _player.AddChild(col);

        _playerSpriteMat = new ShaderMaterial { Shader = _spriteShader };
        _playerSpriteMat.SetShaderParameter("normal_strength", 1.55f);
        _playerSpriteMat.SetShaderParameter("outline_luma_threshold", 0.14f);
        _playerSpriteMat.SetShaderParameter("outline_darkness_scale", 0.78f);
        _playerSpriteMat.SetShaderParameter("outline_light_damp", 0.32f);

        _playerSprite = new Sprite3D
        {
            Name = "CharacterSprite",
            PixelSize = SpritePixelSize,
            Offset = new Vector2(0.0f, SpriteFootOffsetPx),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            Shaded = true,
            DoubleSided = true,
            AlphaCut = SpriteBase3D.AlphaCutMode.OpaquePrepass,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
            MaterialOverride = _playerSpriteMat,
        };
        _player.AddChild(_playerSprite);

        // Personal warm side lantern gently illuminating character normal-map relief at night!
        _playerLantern = new OmniLight3D
        {
            Name = "PlayerLantern",
            Position = new Vector3(-0.65f, 1.05f, 0.72f),
            LightColor = new Color(1.0f, 0.76f, 0.40f),
            LightEnergy = 0.75f,
            OmniRange = 4.6f,
            OmniAttenuation = 1.35f,
            ShadowEnabled = false,
        };
        _player.AddChild(_playerLantern);

        _contactShadow = CreateContactShadowDisc();
        _contactShadow.TopLevel = true;
        _player.AddChild(_contactShadow);
        AddChild(_player);

        // Telephoto Miniature Camera + Practical Auto DoF
        _camAttrs = new CameraAttributesPractical
        {
            DofBlurNearEnabled = true,
            DofBlurNearDistance = 12.0f,
            DofBlurNearTransition = 3.2f,
            DofBlurFarEnabled = true,
            DofBlurFarDistance = 24.0f,
            DofBlurFarTransition = 6.5f,
            DofBlurAmount = 0.08f,
        };
        _camera = new Camera3D
        {
            Name = "TelephotoDioramaCamera",
            Fov = CurrentFov,
            Near = 0.25f,
            Far = 120.0f,
            CullMask = 7, // Layers 1 (world) | 2 (water) | 4 (terrain)
            Attributes = _camAttrs,
            Current = true,
        };
        AddChild(_camera);
    }

    private Sprite3D CreateRosterSprite3D(RosterV2Character ch, bool faceRight)
    {
        Texture2D? baseTex = LoadTex(ch.BasePath);
        Texture2D? normTex = LoadTex(ch.NormalPath);
        bool flip = ch.DefaultFacingRight ? !faceRight : faceRight;

        var mat = new ShaderMaterial { Shader = _spriteShader };
        if (baseTex != null) mat.SetShaderParameter("albedo_tex", baseTex);
        if (normTex != null)
        {
            mat.SetShaderParameter("normal_tex", normTex);
            mat.SetShaderParameter("use_normal_map", true);
        }
        mat.SetShaderParameter("normal_strength", 1.55f);
        mat.SetShaderParameter("flip_h", flip);
        mat.SetShaderParameter("light_energy_scale", 0.92f);
        mat.SetShaderParameter("diffuse_soft_knee", 0.58f);
        mat.SetShaderParameter("diffuse_max_clamp", 0.94f);

        return new Sprite3D
        {
            Texture = baseTex,
            PixelSize = SpritePixelSize,
            Offset = new Vector2(0.0f, SpriteFootOffsetPx),
            FlipH = flip,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            Shaded = true,
            DoubleSided = true,
            AlphaCut = SpriteBase3D.AlphaCutMode.OpaquePrepass,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
            MaterialOverride = mat,
        };
    }

    private MeshInstance3D CreateContactShadowDisc()
    {
        // Subtle grounded contact shadow oval under chibi boots
        var img = Image.CreateEmpty(32, 32, false, Image.Format.Rgba8);
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                float nx = (x - 15.5f) / 14.5f;
                float ny = (y - 15.5f) / 14.5f;
                float d = Mathf.Sqrt(nx * nx + ny * ny);
                float a = Mathf.Clamp((1.0f - d) * 0.65f, 0.0f, 0.44f);
                img.SetPixel(x, y, new Color(0.03f, 0.03f, 0.05f, a));
            }
        }
        var tex = ImageTexture.CreateFromImage(img);
        var mat = new StandardMaterial3D
        {
            AlbedoTexture = tex,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            RenderPriority = 1,
        };
        return new MeshInstance3D
        {
            Name = "ContactBlobShadow",
            Mesh = new QuadMesh { Size = new Vector2(0.76f, 0.48f), Orientation = PlaneMesh.OrientationEnum.Y },
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    private void UpdateContactShadowRaycast()
    {
        if (_player == null || _contactShadow == null) return;
        PhysicsDirectSpaceState3D? space = GetWorld3D()?.DirectSpaceState;
        Vector3 origin = _player.GlobalPosition + new Vector3(0.0f, 0.45f, 0.0f);
        Vector3 end = _player.GlobalPosition + new Vector3(0.0f, -1.80f, 0.0f);
        if (space != null)
        {
            var q = PhysicsRayQueryParameters3D.Create(origin, end);
            q.Exclude = new Godot.Collections.Array<Rid> { _player.GetRid() };
            Godot.Collections.Dictionary hit = space.IntersectRay(q);
            if (hit.Count > 0 && hit.ContainsKey("position"))
            {
                Vector3 hp = (Vector3)hit["position"];
                _contactShadow.GlobalPosition = hp + new Vector3(0.0f, 0.025f, 0.0f);
                return;
            }
        }
        _contactShadow.GlobalPosition = _player.GlobalPosition + new Vector3(0.0f, 0.025f, 0.0f);
    }

    private void UpdateTelephotoCameraAndAutoDof(float dt)
    {
        if (_camera == null || _player == null) return;
        if (_lineupActors.Count == 0)
        {
            Vector3 desiredFocus = new Vector3(
                Mathf.Clamp(_player.GlobalPosition.X * 0.50f, -2.8f, 2.8f),
                _player.GlobalPosition.Y + 1.88f,
                Mathf.Clamp(_player.GlobalPosition.Z * 0.45f - 0.85f, -2.5f, 2.5f));
            _camFocusCurrent = _camFocusCurrent.Lerp(desiredFocus, 1.0f - Mathf.Exp(-5.5f * dt));
        }
        UpdateTelephotoCameraImmediate(_camFocusCurrent);
    }

    private void UpdateTelephotoCameraImmediate(Vector3 focus)
    {
        // Classic Octopath Traveler 0 / Elliot telephoto miniature angle:
        // Pitch -23 deg, Distance 25.4m, FOV 24 deg -> reveals S-curve stream + bridge + cobble plaza + Guild Hall roof crest + 3D trees + rocky cliffs + sky god-rays!
        float pitchRad = Mathf.DegToRad(23.0f);
        float dist = 25.4f;
        Vector3 camOffset = new Vector3(0.0f, Mathf.Sin(pitchRad) * dist, Mathf.Cos(pitchRad) * dist);
        _camera.GlobalPosition = focus + camOffset;
        _camera.LookAt(focus, Vector3.Up);

        // Auto DoF anchored to player feet:
        // - Far blur softly kisses distant rocky cliffs & backdrop trees behind Guild Hall (+6.5m)
        // - Near blur stays >= 9.5m ahead of player (ZERO foreground haze or bokeh dots on stream or bridge!)
        float targetDist = _camera.GlobalPosition.DistanceTo(_lineupActors.Count == 0 ? _player.GlobalPosition : focus);
        _camAttrs.DofBlurNearDistance = Mathf.Max(2.0f, targetDist - 9.5f);
        _camAttrs.DofBlurNearTransition = 2.5f;
        _camAttrs.DofBlurFarDistance = targetDist + 6.5f;
        _camAttrs.DofBlurFarTransition = 7.5f;
        _camAttrs.DofBlurAmount = 0.075f;
    }

    private void BuildMinimalHud()
    {
        var canvas = new CanvasLayer { Name = "MinimalHudLayer", Layer = 5 };
        AddChild(canvas);

        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.07f, 0.11f, 0.72f),
            BorderColor = new Color(0.74f, 0.62f, 0.36f, 0.55f),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6,
            ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 5, ContentMarginBottom = 5,
        };

        _hudPanel = new PanelContainer
        {
            Position = new Vector2(12, 10),
        };
        _hudPanel.AddThemeStyleboxOverride("panel", style);

        var font = new SystemFont { FontNames = new[] { "Malgun Gothic", "Noto Sans KR", "Sans-Serif" }, FontWeight = 600 };
        _hudLabel = new Label();
        _hudLabel.AddThemeFontOverride("font", font);
        _hudLabel.AddThemeFontSizeOverride("font_size", 13);
        _hudLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.92f, 0.84f));
        _hudPanel.AddChild(_hudLabel);
        canvas.AddChild(_hudPanel);
    }

    private void UpdateHudText()
    {
        if (_hudLabel == null || !HudVisible) return;
        string presetName = CurrentTimePreset switch
        {
            DioramaTimePreset.Daylight => "맑은 오후",
            DioramaTimePreset.GoldenAfternoon => "옥토패스 황혼",
            DioramaTimePreset.LanternNight => "등불 심야",
            _ => "황혼",
        };
        string charInfo = _roster.Count > 0
            ? $"[{CurrentRosterIndex + 1}/9] {_roster[CurrentRosterIndex].DisplayName}"
            : "캐릭터 없음";
        double fps = Engine.GetFramesPerSecond();
        _hudLabel.Text = $"Fronteris HD-2D 디오라마 | {charInfo} | {presetName} | FOV {CurrentFov:F0}° AgX SSAO+SSIL | {fps:F0} FPS | [1~3]시간 [F1~F3]FOV [Tab/[/]]9인 [H]HUD";
    }

    private Node3D? SpawnGlb(
        string glbName,
        Vector3 pos,
        float yawDeg,
        float scale,
        bool addTrimeshCollision = false,
        uint renderLayerMask = 1,
        string? forceMaterial = null)
    {
        string path = $"{ModelsDir}/{glbName}";
        if (!ResourceLoader.Exists(path))
        {
            GD.PushWarning($"[Hd2dDioramaController] Missing GLB: {path}");
            return null;
        }

        PackedScene? packed = ResourceLoader.Load<PackedScene>(path);
        if (packed == null) return null;

        Node inst = packed.Instantiate();
        if (inst is not Node3D n3)
        {
            inst.QueueFree();
            return null;
        }

        n3.Position = pos;
        n3.RotationDegrees = new Vector3(0.0f, yawDeg, 0.0f);
        n3.Scale = Vector3.One * scale;
        _dioramaRoot.AddChild(n3);

        BindExternalMaterialsRecursive(n3, addTrimeshCollision, renderLayerMask, forceMaterial);
        GlbInstancesLoaded++;
        return n3;
    }

    private void BindExternalMaterialsRecursive(Node node, bool addTrimeshCollision, uint renderLayerMask, string? forceMaterial)
    {
        if (node is MeshInstance3D mi && mi.Mesh != null)
        {
            mi.Layers = renderLayerMask;
            mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;

            int surfCount = mi.Mesh.GetSurfaceCount();
            for (int s = 0; s < surfCount; s++)
            {
                Material? resolved = null;
                if (!string.IsNullOrEmpty(forceMaterial) && _matCache.TryGetValue(forceMaterial, out Material? forced))
                {
                    resolved = forced;
                }
                else
                {
                    Material? srcMat = mi.Mesh.SurfaceGetMaterial(s);
                    string slotName = srcMat?.ResourceName ?? string.Empty;
                    // Strip Blender numeric duplicate suffix (e.g. ".001") if any
                    int dotIdx = slotName.IndexOf('.');
                    if (dotIdx > 0) slotName = slotName[..dotIdx];
                    if (_matCache.TryGetValue(slotName, out Material? extMat))
                    {
                        resolved = extMat;
                    }
                }
                if (resolved != null)
                {
                    mi.SetSurfaceOverrideMaterial(s, resolved);
                }
            }

            if (addTrimeshCollision)
            {
                mi.CreateTrimeshCollision();
            }
        }

        foreach (Node ch in node.GetChildren())
        {
            BindExternalMaterialsRecursive(ch, addTrimeshCollision, renderLayerMask, forceMaterial);
        }
    }

    private static MeshInstance3D? FindFirstMeshInstance(Node? root)
    {
        if (root == null) return null;
        if (root is MeshInstance3D mi) return mi;
        foreach (Node ch in root.GetChildren())
        {
            MeshInstance3D? found = FindFirstMeshInstance(ch);
            if (found != null) return found;
        }
        return null;
    }

    private static Texture2D? LoadTex(string resPath)
    {
        if (string.IsNullOrWhiteSpace(resPath)) return null;
        if (ResourceLoader.Exists(resPath))
        {
            return ResourceLoader.Load<Texture2D>(resPath);
        }
        if (FileAccess.FileExists(resPath))
        {
            var img = new Image();
            if (img.Load(ProjectSettings.GlobalizePath(resPath)) == Error.Ok && !img.IsEmpty())
            {
                return ImageTexture.CreateFromImage(img);
            }
        }
        return null;
    }
}
