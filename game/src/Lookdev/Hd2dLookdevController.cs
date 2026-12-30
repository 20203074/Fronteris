#nullable enable
using Godot;
using System.Collections.Generic;
using Fronteris.Classes;
using Fronteris.Skills;
using Fronteris.UI;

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

    [ExportGroup("Skill System References")]
    [Export] public Hd2dSkillCaster? SkillCaster { get; set; }
    [Export] public SkillTreeOverlay? SkillOverlay { get; set; }
    [Export] public Label? SlotBasicLabel { get; set; }
    [Export] public Label? SlotQLabel { get; set; }
    [Export] public Label? SlotELabel { get; set; }
    [Export] public Label? SlotRLabel { get; set; }
    [Export] public Button? OpenTreeButton { get; set; }

    [ExportGroup("Class Switcher Buttons")]
    [Export] public Button? ClassPaladinButton { get; set; }
    [Export] public Button? ClassPriestButton { get; set; }
    [Export] public Button? ClassArcherButton { get; set; }
    [Export] public Button? ClassFireButton { get; set; }
    [Export] public Button? ClassRogueButton { get; set; }

    public LightingPreset CurrentPreset { get; private set; } = LightingPreset.GoldenHour;
    public int ActiveClassIndex { get; private set; }
    public CharacterClassData ActiveClass => CharacterClassCatalog.GetByIndex(ActiveClassIndex);

    public SkillTreeData? SkillTree { get; private set; }
    public SkillBuildState? SkillState { get; private set; }
    public SkillTreeEvaluator? SkillEvaluator { get; private set; }
    public CompiledSkillLoadout? CurrentLoadout { get; private set; }

    private Environment? _runtimeEnv;
    private ProceduralSkyMaterial? _runtimeSkyMat;
    private readonly List<OmniLight3D> _streetLanterns = new();
    private readonly List<float> _baseStreetLanternEnergies = new();
    private Button?[] _classButtons = System.Array.Empty<Button?>();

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

        WireClassButtons();
        InitializeSkillSystem();
        SelectCharacterClass(0, flash: false);
        ApplyLightingPreset(LightingPreset.GoldenHour);
        UpdateHudText();
        UpdateSkillBarHud();
    }

    private void WireClassButtons()
    {
        _classButtons = new[]
        {
            ClassPaladinButton,
            ClassPriestButton,
            ClassArcherButton,
            ClassFireButton,
            ClassRogueButton,
        };

        for (int i = 0; i < _classButtons.Length; i++)
        {
            int idx = i;
            Button? btn = _classButtons[i];
            if (btn != null)
            {
                btn.Pressed += () => SelectCharacterClass(idx);
            }
        }
    }

    public void SelectCharacterClass(int index, bool flash = true)
    {
        int count = CharacterClassCatalog.All.Count;
        ActiveClassIndex = ((index % count) + count) % count;
        CharacterClassData cls = CharacterClassCatalog.GetByIndex(ActiveClassIndex);

        Player?.ApplyCharacterClass(cls, flash);
        SkillOverlay?.SetActiveCharacterClass(cls.DisplayName, cls.Subtitle, cls.AccentColor);
        UpdateClassButtonHighlights();
        UpdateHudText();
        UpdateSkillBarHud();
    }

    public void CycleCharacterClass()
    {
        SelectCharacterClass(ActiveClassIndex + 1);
    }

    private void UpdateClassButtonHighlights()
    {
        for (int i = 0; i < _classButtons.Length; i++)
        {
            Button? btn = _classButtons[i];
            if (btn == null) continue;
            CharacterClassData cls = CharacterClassCatalog.GetByIndex(i);
            btn.Modulate = i == ActiveClassIndex
                ? cls.AccentColor.Lightened(0.28f)
                : new Color(0.76f, 0.78f, 0.86f, 0.82f);
        }
    }

    private void InitializeSkillSystem()
    {
        SkillTree = StarterSkillTreeFactory.CreateStarterTree();
        SkillState = new SkillBuildState(SkillTree);
        SkillEvaluator = new SkillTreeEvaluator(SkillTree, SkillState);

        // Preset 1 (default): Base Q/E/R unlocked (3 SP spent, 12 SP remaining)
        SkillState.SwitchPreset(0);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.AtkWhirlwindId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.MobDashId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.DefAegisId);

        // Preset 2: Evolution B (Eclipse Crescent Wave) + Multi-Projectile (3-way fan)
        SkillState.SwitchPreset(1);
        for (int i = 0; i < 3; i++) SkillEvaluator.TryAllocate(StarterSkillTreeFactory.AtkWhirlwindId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.AtkEvoCrescentId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.MobDashId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.MobHasteId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.MobMultiProjId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.MobMultiProjId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.DefAegisId);

        // Preset 3: Evolution A (Crimson Vortex 5-hit + Heal) + Cyclone Dash + Counter Slash
        SkillState.SwitchPreset(2);
        for (int i = 0; i < 3; i++) SkillEvaluator.TryAllocate(StarterSkillTreeFactory.AtkWhirlwindId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.AtkEvoCrimsonId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.MobDashId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.MobDashId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.MobHasteId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.MobHasteId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.BridgeCycloneDashId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.DefAegisId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.DefAegisId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.BridgeCounterSlashId);

        SkillState.SwitchPreset(0);

        if (SkillOverlay != null)
        {
            SkillOverlay.Initialize(SkillTree, SkillState, SkillEvaluator);
            SkillOverlay.Visible = false;
            SkillOverlay.BuildChanged += OnSkillBuildChanged;
            SkillOverlay.OverlayVisibilityChanged += OnSkillOverlayVisibilityChanged;
        }

        if (OpenTreeButton != null)
        {
            OpenTreeButton.Pressed += () => SkillOverlay?.ToggleOpen();
        }

        RecompileSkills();
    }

    private void OnSkillBuildChanged()
    {
        RecompileSkills();
    }

    private void OnSkillOverlayVisibilityChanged(bool isOpen)
    {
        if (Player != null)
        {
            Player.InputLocked = isOpen;
        }
        if (SkillCaster != null)
        {
            SkillCaster.InputLocked = isOpen;
        }
    }

    private void RecompileSkills()
    {
        if (SkillTree == null || SkillState == null)
        {
            return;
        }

        CurrentLoadout = SkillCompiler.Compile(SkillTree, SkillState);
        SkillCaster?.SetLoadout(CurrentLoadout);
        UpdateSkillBarHud();
    }

    public override void _Process(double delta)
    {
        UpdateHudText();
        UpdateSkillBarHud();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo)
        {
            return;
        }

        if (key.Keycode == Key.K)
        {
            SkillOverlay?.ToggleOpen();
            GetViewport().SetInputAsHandled();
            return;
        }

        // Ignore lookdev field hotkeys while Skill Tree overlay is open
        if (SkillOverlay?.IsOpen == true)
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

            // Live 5-class switcher: Tab cycles, 6/7/8/9/0 direct select
            case Key.Tab:
                CycleCharacterClass();
                GetViewport().SetInputAsHandled();
                break;

            case Key.Key6:
                SelectCharacterClass(0);
                GetViewport().SetInputAsHandled();
                break;

            case Key.Key7:
                SelectCharacterClass(1);
                GetViewport().SetInputAsHandled();
                break;

            case Key.Key8:
                SelectCharacterClass(2);
                GetViewport().SetInputAsHandled();
                break;

            case Key.Key9:
                SelectCharacterClass(3);
                GetViewport().SetInputAsHandled();
                break;

            case Key.Key0:
                SelectCharacterClass(4);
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
                _runtimeEnv.BackgroundEnergyMultiplier = 1.0f;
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
        else // TwilightLanternNight — true deep-navy midnight with dramatic lantern glow contrast!
        {
            if (SunLight != null)
            {
                SunLight.LightColor = new Color(0.36f, 0.50f, 0.92f, 1.0f);
                SunLight.LightEnergy = 0.15f;
                SunLight.RotationDegrees = new Vector3(-46.0f, 30.0f, 0.0f);
            }

            if (_runtimeSkyMat != null)
            {
                _runtimeSkyMat.SkyTopColor = new Color(0.015f, 0.025f, 0.075f, 1.0f);
                _runtimeSkyMat.SkyHorizonColor = new Color(0.045f, 0.055f, 0.145f, 1.0f);
                _runtimeSkyMat.GroundBottomColor = new Color(0.01f, 0.015f, 0.04f, 1.0f);
                _runtimeSkyMat.GroundHorizonColor = new Color(0.03f, 0.04f, 0.09f, 1.0f);
            }

            if (_runtimeEnv != null)
            {
                _runtimeEnv.BackgroundEnergyMultiplier = 0.18f;
                _runtimeEnv.AmbientLightSource = Environment.AmbientSource.Color;
                _runtimeEnv.AmbientLightColor = new Color(0.045f, 0.065f, 0.155f, 1.0f);
                _runtimeEnv.AmbientLightSkyContribution = 0.12f;
                _runtimeEnv.AmbientLightEnergy = 0.22f;
                _runtimeEnv.TonemapExposure = 0.94f;

                _runtimeEnv.GlowIntensity = 0.80f;
                _runtimeEnv.GlowStrength = 1.08f;
                _runtimeEnv.GlowBloom = 0.24f;
                _runtimeEnv.GlowHdrThreshold = 0.76f;

                _runtimeEnv.VolumetricFogDensity = 0.022f;
                _runtimeEnv.VolumetricFogAlbedo = new Color(0.11f, 0.15f, 0.28f, 1.0f);
                _runtimeEnv.VolumetricFogEmission = new Color(0.01f, 0.018f, 0.055f, 1.0f);
                _runtimeEnv.VolumetricFogEmissionEnergy = 0.10f;
                _runtimeEnv.VolumetricFogAnisotropy = 0.56f;
                _runtimeEnv.VolumetricFogLength = 38.0f;
            }

            SetStreetLanternMultiplier(1.90f);
            Player?.SetLanternPresetMultiplier(1.72f);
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

        string renderMode = Player?.RenderModeName ?? "PartRig";
        string normalTag = (Player?.HasActiveNormalMap ?? false) ? " + NormalMap" : string.Empty;
        string animName = Player?.CurrentAnimName ?? "idle";
        int animFrame = (Player?.CurrentAnimFrame ?? 0) + 1;
        int animTotal = Player?.CurrentAnimFrameCount ?? 1;

        HudLabel.Text =
            $"Fronteris HD-2D | 직업: {ActiveClass.FullLabel} | FPS: {fps:F0} | {presetName}\n" +
            $"렌더 모드: {renderMode}{normalTag} | 모션: {animName} [{animFrame}/{animTotal}]\n" +
            $"자동 초점 거리 (Depth): {depth:F2}m ({nearDist:F1}m ~ {farDist:F1}m) | 위치: ({pPos.X:F1}, {pPos.Y:F1}, {pPos.Z:F1})\n" +
            $"[1] DoF: {dofState}  [2] Glow: {glowState}  [3] SSAO: {ssaoState}  [4] Fog: {fogState}  [5] 프리셋  [L] 등불: {lanternState}\n" +
            $"WASD 이동 | Shift 달리기 | Space 점프 | J/클릭 기본타격 | Q/E/R 스킬 | K 스킬트리 | Tab·6~0 직업전환";
    }

    private void UpdateSkillBarHud()
    {
        if (CurrentLoadout == null)
        {
            return;
        }

        if (SlotBasicLabel != null)
        {
            float basicCd = SkillCaster?.BasicAttackCooldownRemaining ?? 0.0f;
            string style = ActiveClass.IsRangedBasicAttack ? "원거리" : "근접";
            string cdStr = basicCd > 0.03f ? $"쿨 {basicCd:F2}s" : "준비";
            SlotBasicLabel.Text = $"[J / 클릭] {ActiveClass.HudBasicName}\n{ActiveClass.DisplayName} ({style}) | {cdStr}";
            SlotBasicLabel.Modulate = basicCd > 0.03f
                ? new Color(0.74f, 0.76f, 0.84f, 0.90f)
                : ActiveClass.AccentColor.Lightened(0.45f);
        }

        UpdateSingleSlotLabel(SlotQLabel, SkillSlot.ActiveQ, CurrentLoadout.ActiveQ);
        UpdateSingleSlotLabel(SlotELabel, SkillSlot.ActiveE, CurrentLoadout.ActiveE);
        UpdateSingleSlotLabel(SlotRLabel, SkillSlot.ActiveR, CurrentLoadout.ActiveR);

        if (OpenTreeButton != null && SkillState != null)
        {
            OpenTreeButton.Text = $"[K] 스킬 트리\nSP: {SkillState.RemainingSp} (프리셋 {SkillState.ActivePresetIndex + 1})";
        }
    }

    private string ResolveClassSlotDisplayName(SkillSlot slot, CompiledSkillSpec spec)
    {
        return slot switch
        {
            SkillSlot.ActiveQ => (spec.BehaviorFlags & (SkillBehaviorFlags.CrimsonVortex | SkillBehaviorFlags.CrescentProjectile)) != 0
                ? spec.DisplayName
                : ActiveClass.HudSkillQName,
            SkillSlot.ActiveE => ActiveClass.HudSkillEName,
            SkillSlot.ActiveR => ActiveClass.HudSkillRName,
            _ => spec.DisplayName,
        };
    }

    private string ResolveClassSlotTags(SkillSlot slot, CompiledSkillSpec spec)
    {
        if (slot == SkillSlot.ActiveQ
            && (spec.BehaviorFlags & (SkillBehaviorFlags.CrimsonVortex | SkillBehaviorFlags.CrescentProjectile)) == 0
            && !string.IsNullOrEmpty(ActiveClass.HudSkillQTagOverride))
        {
            return ActiveClass.HudSkillQTagOverride;
        }
        return SkillDisplayText.FormatTagSummary(spec.EffectiveTags);
    }

    private void UpdateSingleSlotLabel(Label? label, SkillSlot slot, CompiledSkillSpec spec)
    {
        if (label == null) return;

        string keyName = SkillDisplayText.SlotName(slot);
        string displayName = ResolveClassSlotDisplayName(slot, spec);
        if (!spec.IsUnlocked)
        {
            label.Text = $"[{keyName}] {displayName}\n(미습득 — K키로 투자)";
            label.Modulate = new Color(0.62f, 0.64f, 0.72f, 0.85f);
            return;
        }

        float remCd = SkillCaster?.GetRemainingCooldown(slot) ?? 0.0f;
        string status = remCd > 0.05f ? $"쿨타임 {remCd:F1}s" : $"준비 ({spec.Cooldown:F1}s)";
        string tags = ResolveClassSlotTags(slot, spec);
        string projNote = spec.ProjectileCount > 1 ? $" · {spec.ProjectileCount}발" : string.Empty;

        label.Text = $"[{keyName}] {displayName} Lv.{spec.Level}{projNote}\n{tags} | {status}";
        label.Modulate = remCd > 0.05f
            ? new Color(0.70f, 0.72f, 0.80f, 0.90f)
            : new Color(1.0f, 0.96f, 0.86f, 1.0f);
    }
}
