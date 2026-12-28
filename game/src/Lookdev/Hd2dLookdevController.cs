#nullable enable
using Godot;
using System.Collections.Generic;

namespace Fronteris.Lookdev;

public partial class Hd2dLookdevController : Node3D
{
    public enum LightingPreset
    {
        GoldenHour = 0,
        TwilightLanternNight = 1,
    }

    [ExportGroup("Scene References")]
    [Export] public Hd2dPlayerController? Player { get; set; }
    [Export] public Hd2dCameraRig? CameraRig { get; set; }
    [Export] public WorldEnvironment? WorldEnv { get; set; }
    [Export] public DirectionalLight3D? SunLight { get; set; }
    [Export] public Node3D? StreetLanternsRoot { get; set; }
    [Export] public Label? HudLabel { get; set; }

    public LightingPreset CurrentPreset { get; private set; } = LightingPreset.GoldenHour;

    private Environment? _runtimeEnv;
    private ProceduralSkyMaterial? _runtimeSkyMat;
    private readonly List<OmniLight3D> _streetLanterns = new();
    private readonly List<float> _baseStreetLanternEnergies = new();

    public override void _Ready()
    {
        if (WorldEnv?.Environment != null)
        {
            _runtimeEnv = (Environment)WorldEnv.Environment.Duplicate();
            if (_runtimeEnv.Sky != null)
            {
                var dupSky = (Sky)_runtimeEnv.Sky.Duplicate();
                if (dupSky.SkyMaterial is ProceduralSkyMaterial psm)
                {
                    _runtimeSkyMat = (ProceduralSkyMaterial)psm.Duplicate();
                    dupSky.SkyMaterial = _runtimeSkyMat;
                }
                _runtimeEnv.Sky = dupSky;
            }
            WorldEnv.Environment = _runtimeEnv;
        }

        if (StreetLanternsRoot != null)
        {
            CollectOmniLights(StreetLanternsRoot);
        }

        ApplyLightingPreset(LightingPreset.GoldenHour);
        UpdateHudText();
    }

    public override void _Process(double delta)
    {
        UpdateHudText();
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
                CameraRig?.ToggleDof();
                GetViewport().SetInputAsHandled();
                break;

            case Key.Key2:
                if (_runtimeEnv != null)
                {
                    _runtimeEnv.GlowEnabled = !_runtimeEnv.GlowEnabled;
                }
                GetViewport().SetInputAsHandled();
                break;

            case Key.Key3:
                if (_runtimeEnv != null)
                {
                    _runtimeEnv.SsaoEnabled = !_runtimeEnv.SsaoEnabled;
                }
                GetViewport().SetInputAsHandled();
                break;

            case Key.Key4:
                if (_runtimeEnv != null)
                {
                    _runtimeEnv.VolumetricFogEnabled = !_runtimeEnv.VolumetricFogEnabled;
                }
                GetViewport().SetInputAsHandled();
                break;

            case Key.Key5:
                LightingPreset next = CurrentPreset == LightingPreset.GoldenHour
                    ? LightingPreset.TwilightLanternNight
                    : LightingPreset.GoldenHour;
                ApplyLightingPreset(next);
                GetViewport().SetInputAsHandled();
                break;

            case Key.L:
                Player?.ToggleLantern();
                GetViewport().SetInputAsHandled();
                break;
        }
    }

    public void ApplyLightingPreset(LightingPreset preset)
    {
        CurrentPreset = preset;

        if (preset == LightingPreset.GoldenHour)
        {
            if (SunLight != null)
            {
                SunLight.LightColor = new Color(1.0f, 0.84f, 0.60f, 1.0f);
                SunLight.LightEnergy = 2.05f;
                SunLight.RotationDegrees = new Vector3(-33.0f, -38.0f, 0.0f);
            }

            if (_runtimeSkyMat != null)
            {
                _runtimeSkyMat.SkyTopColor = new Color(0.18f, 0.22f, 0.38f, 1.0f);
                _runtimeSkyMat.SkyHorizonColor = new Color(0.68f, 0.44f, 0.36f, 1.0f);
                _runtimeSkyMat.GroundBottomColor = new Color(0.10f, 0.10f, 0.18f, 1.0f);
                _runtimeSkyMat.GroundHorizonColor = new Color(0.28f, 0.24f, 0.34f, 1.0f);
            }

            if (_runtimeEnv != null)
            {
                _runtimeEnv.AmbientLightSource = Environment.AmbientSource.Sky;
                _runtimeEnv.AmbientLightColor = new Color(0.26f, 0.28f, 0.46f, 1.0f);
                _runtimeEnv.AmbientLightSkyContribution = 0.55f;
                _runtimeEnv.AmbientLightEnergy = 0.72f;
                _runtimeEnv.TonemapExposure = 1.0f;

                _runtimeEnv.GlowIntensity = 0.52f;
                _runtimeEnv.GlowStrength = 0.88f;
                _runtimeEnv.GlowBloom = 0.14f;
                _runtimeEnv.GlowHdrThreshold = 1.05f;

                _runtimeEnv.VolumetricFogDensity = 0.015f;
                _runtimeEnv.VolumetricFogAlbedo = new Color(0.76f, 0.65f, 0.72f, 1.0f);
                _runtimeEnv.VolumetricFogEmission = new Color(0.22f, 0.16f, 0.26f, 1.0f);
                _runtimeEnv.VolumetricFogEmissionEnergy = 0.14f;
                _runtimeEnv.VolumetricFogAnisotropy = 0.48f;
                _runtimeEnv.VolumetricFogLength = 42.0f;
            }

            SetStreetLanternMultiplier(1.0f);
            Player?.SetLanternPresetMultiplier(1.0f);
        }
        else // TwilightLanternNight
        {
            if (SunLight != null)
            {
                SunLight.LightColor = new Color(0.42f, 0.54f, 0.88f, 1.0f);
                SunLight.LightEnergy = 0.48f;
                SunLight.RotationDegrees = new Vector3(-46.0f, 30.0f, 0.0f);
            }

            if (_runtimeSkyMat != null)
            {
                _runtimeSkyMat.SkyTopColor = new Color(0.05f, 0.07f, 0.17f, 1.0f);
                _runtimeSkyMat.SkyHorizonColor = new Color(0.16f, 0.15f, 0.29f, 1.0f);
                _runtimeSkyMat.GroundBottomColor = new Color(0.04f, 0.05f, 0.11f, 1.0f);
                _runtimeSkyMat.GroundHorizonColor = new Color(0.10f, 0.11f, 0.21f, 1.0f);
            }

            if (_runtimeEnv != null)
            {
                _runtimeEnv.AmbientLightSource = Environment.AmbientSource.Sky;
                _runtimeEnv.AmbientLightColor = new Color(0.15f, 0.18f, 0.34f, 1.0f);
                _runtimeEnv.AmbientLightSkyContribution = 0.45f;
                _runtimeEnv.AmbientLightEnergy = 0.55f;
                _runtimeEnv.TonemapExposure = 1.08f;

                _runtimeEnv.GlowIntensity = 0.68f;
                _runtimeEnv.GlowStrength = 1.02f;
                _runtimeEnv.GlowBloom = 0.20f;
                _runtimeEnv.GlowHdrThreshold = 0.92f;

                _runtimeEnv.VolumetricFogDensity = 0.028f;
                _runtimeEnv.VolumetricFogAlbedo = new Color(0.40f, 0.46f, 0.68f, 1.0f);
                _runtimeEnv.VolumetricFogEmission = new Color(0.06f, 0.08f, 0.16f, 1.0f);
                _runtimeEnv.VolumetricFogEmissionEnergy = 0.18f;
                _runtimeEnv.VolumetricFogAnisotropy = 0.58f;
                _runtimeEnv.VolumetricFogLength = 38.0f;
            }

            SetStreetLanternMultiplier(1.65f);
            Player?.SetLanternPresetMultiplier(1.55f);
        }
    }

    private void CollectOmniLights(Node root)
    {
        if (root is OmniLight3D omni)
        {
            _streetLanterns.Add(omni);
            _baseStreetLanternEnergies.Add(omni.LightEnergy);
        }
        foreach (Node child in root.GetChildren())
        {
            CollectOmniLights(child);
        }
    }

    private void SetStreetLanternMultiplier(float mult)
    {
        for (int i = 0; i < _streetLanterns.Count; i++)
        {
            _streetLanterns[i].LightEnergy = _baseStreetLanternEnergies[i] * mult;
        }
    }

    private void UpdateHudText()
    {
        if (HudLabel == null)
        {
            return;
        }

        double fps = Engine.GetFramesPerSecond();
        float depth = CameraRig?.CurrentFocusDepth ?? 0.0f;
        float nearDist = CameraRig?.CurrentNearDistance ?? 0.0f;
        float farDist = CameraRig?.CurrentFarDistance ?? 0.0f;
        Vector3 pPos = Player?.GlobalPosition ?? Vector3.Zero;

        string presetName = CurrentPreset == LightingPreset.GoldenHour
            ? "Golden Hour (황혼)"
            : "Twilight Lantern Night (등불 밤)";

        string dofState = (CameraRig?.DofEnabled ?? false) ? "ON" : "OFF";
        string glowState = (_runtimeEnv?.GlowEnabled ?? false) ? "ON" : "OFF";
        string ssaoState = (_runtimeEnv?.SsaoEnabled ?? false) ? "ON" : "OFF";
        string fogState = (_runtimeEnv?.VolumetricFogEnabled ?? false) ? "ON" : "OFF";
        string lanternState = (Player?.LanternEnabled ?? false) ? "ON" : "OFF";

        HudLabel.Text =
            $"Fronteris HD-2D Lookdev | FPS: {fps:F0} | 시간대: {presetName}\n" +
            $"자동 초점 거리 (Depth): {depth:F2}m (선명 구간 {nearDist:F1}m ~ {farDist:F1}m) | 위치: ({pPos.X:F1}, {pPos.Y:F1}, {pPos.Z:F1})\n" +
            $"[1] DoF: {dofState}   [2] Glow: {glowState}   [3] SSAO: {ssaoState}   [4] Fog: {fogState}   [5] 프리셋 전환   [L] 등불: {lanternState}\n" +
            $"조작: WASD / 방향키 이동  |  Shift 달리기  |  Space 점프";
    }
}
