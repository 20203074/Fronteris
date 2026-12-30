#nullable enable
using System;
using System.Collections.Generic;
using Fronteris.Classes;
using Fronteris.Lookdev;
using Fronteris.Skills;
using Fronteris.UI;
using Godot;

namespace Fronteris.World;

/// <summary>
/// Persistent vertical-slice host controller for game/scenes/world/world_root.tscn.
/// - Preserves Player class, SkillBuildState, L lantern, 1~5 lookdev presets, and WorldProgressState across map loads
/// - Executes the 6-stage fade transition flow (0.35s fade out -> unload/load & restore -> SpawnPoint + Camera/AutoDoF snap -> 0.35s fade in + 2.0s region banner)
/// - Drives minimal diegetic World HUD (NO linear quest objective panel!) and [M] WorldMapOverlay
/// </summary>
public partial class WorldTransitionManager : Node3D
{
    [ExportGroup("Core Scene References")]
    [Export] public Node3D? MapContainer { get; set; }
    [Export] public Hd2dPlayerController? Player { get; set; }
    [Export] public Hd2dCameraRig? CameraRig { get; set; }
    [Export] public Hd2dSkillCaster? SkillCaster { get; set; }
    [Export] public WorldEnvironment? WorldEnv { get; set; }
    [Export] public DirectionalLight3D? SunLight { get; set; }
    [Export] public SkillTreeOverlay? SkillOverlay { get; set; }
    [Export] public ColorRect? TransitionFadeRect { get; set; }

    [ExportGroup("Initial Map")]
    [Export] public string InitialRegionId { get; set; } = WorldGraphData.RegionTutorial;
    [Export] public string InitialSpawnName { get; set; } = "Default";
    [Export] public float FadeDuration { get; set; } = 0.35f;

    public WorldGraphData Graph { get; private set; } = null!;
    public WorldProgressState Progress { get; private set; } = null!;
    public WorldMapOverlay? MapOverlay { get; private set; }
    public Node3D? ActiveMapRoot { get; private set; }
    public bool IsTransitioning { get; private set; }
    public int MapTransitionEpoch { get; private set; }
    public Hd2dLookdevController.LightingPreset CurrentPreset { get; private set; } = Hd2dLookdevController.LightingPreset.GoldenHour;
    public int ActiveClassIndex { get; private set; }

    public SkillTreeData? SkillTree { get; private set; }
    public SkillBuildState? SkillState { get; private set; }
    public SkillTreeEvaluator? SkillEvaluator { get; private set; }
    public CompiledSkillLoadout? CurrentLoadout { get; private set; }

    private Godot.Environment? _runtimeEnv;
    private ProceduralSkyMaterial? _runtimeSkyMat;
    private readonly List<OmniLight3D> _mapLights = new();
    private readonly List<float> _baseMapLightEnergies = new();

    private Font? _uiFont;
    private Label? _topStatusLabel;
    private Label? _regionBannerLabel;
    private PanelContainer? _regionBannerPanel;
    private Label? _promptLabel;
    private PanelContainer? _promptPanel;
    private Label? _toastLabel;
    private PanelContainer? _toastPanel;
    private Label? _skillBarLabel;
    private Button?[] _classButtons = Array.Empty<Button?>();

    private IWorldInteractable? _nearestInteractable;
    private float _toastRemaining;
    private Tween? _bannerTween;

    public override void _Ready()
    {
        Graph = WorldGraphData.CreateDefault();
        Progress = new WorldProgressState();

        _uiFont = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 600,
        };

        SetupRuntimeEnvironment();
        InitializeSkillSystem();
        BuildWorldHudAndMapOverlay();
        SelectCharacterClass(0, flash: false);
        ApplyLightingPreset(Hd2dLookdevController.LightingPreset.GoldenHour);

        if (TransitionFadeRect != null)
        {
            TransitionFadeRect.Color = new Color(0.0f, 0.0f, 0.0f, 0.0f);
            TransitionFadeRect.MouseFilter = Control.MouseFilterEnum.Ignore;
        }

        LoadRegionImmediate(InitialRegionId, InitialSpawnName, showBanner: true);
    }

    private void SetupRuntimeEnvironment()
    {
        if (WorldEnv?.Environment == null) return;
        _runtimeEnv = (Godot.Environment)WorldEnv.Environment.Duplicate();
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

    private void InitializeSkillSystem()
    {
        SkillTree = StarterSkillTreeFactory.CreateStarterTree();
        SkillState = new SkillBuildState(SkillTree);
        SkillEvaluator = new SkillTreeEvaluator(SkillTree, SkillState);

        // Preset 1 (default): Base Q/E/R unlocked
        SkillState.SwitchPreset(0);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.AtkWhirlwindId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.MobDashId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.DefAegisId);

        // Preset 2: Eclipse Crescent + Multi-Proj
        SkillState.SwitchPreset(1);
        for (int i = 0; i < 3; i++) SkillEvaluator.TryAllocate(StarterSkillTreeFactory.AtkWhirlwindId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.AtkEvoCrescentId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.MobDashId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.MobHasteId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.MobMultiProjId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.MobMultiProjId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.DefAegisId);

        // Preset 3: Crimson Vortex + Cyclone Dash + Counter Slash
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
            SkillOverlay.BuildChanged += RecompileSkills;
            SkillOverlay.OverlayVisibilityChanged += OnAnyOverlayVisibilityChanged;
        }

        RecompileSkills();
    }

    private void RecompileSkills()
    {
        if (SkillTree == null || SkillState == null) return;
        CurrentLoadout = SkillCompiler.Compile(SkillTree, SkillState);
        SkillCaster?.SetLoadout(CurrentLoadout);
        UpdateHudTexts();
    }

    private void OnAnyOverlayVisibilityChanged(bool _)
    {
        bool locked = IsTransitioning || (SkillOverlay?.IsOpen == true) || (MapOverlay?.IsOpen == true);
        if (Player != null) Player.InputLocked = locked;
        if (SkillCaster != null) SkillCaster.InputLocked = locked;
    }

    private void BuildWorldHudAndMapOverlay()
    {
        var hudLayer = new CanvasLayer { Name = "WorldHudLayer", Layer = 5 };
        AddChild(hudLayer);

        // 1) Compact top-left resource & render status pill (ZERO linear quest checklist!)
        var topPanel = new PanelContainer();
        topPanel.OffsetLeft = 14.0f;
        topPanel.OffsetTop = 12.0f;
        topPanel.AddThemeStyleboxOverride("panel", MakeHudStyle(new Color(0.06f, 0.07f, 0.12f, 0.80f), new Color(0.86f, 0.72f, 0.44f, 0.45f)));
        hudLayer.AddChild(topPanel);

        _topStatusLabel = new Label();
        _topStatusLabel.AddThemeFontOverride("font", _uiFont);
        _topStatusLabel.AddThemeFontSizeOverride("font_size", 13);
        _topStatusLabel.AddThemeColorOverride("font_color", new Color(0.96f, 0.94f, 0.88f, 1.0f));
        topPanel.AddChild(_topStatusLabel);

        // 2) Top-right compact 5-class mini switcher
        var classBar = new PanelContainer();
        classBar.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        classBar.OffsetLeft = -435.0f;
        classBar.OffsetTop = 12.0f;
        classBar.OffsetRight = -14.0f;
        classBar.OffsetBottom = 50.0f;
        classBar.AddThemeStyleboxOverride("panel", MakeHudStyle(new Color(0.06f, 0.07f, 0.12f, 0.78f), new Color(0.86f, 0.72f, 0.44f, 0.45f)));
        hudLayer.AddChild(classBar);

        var chb = new HBoxContainer();
        chb.AddThemeConstantOverride("separation", 4);
        classBar.AddChild(chb);
        _classButtons = new Button?[CharacterClassCatalog.All.Count];
        string[] keyTags = { "6", "7", "8", "9", "0" };
        for (int i = 0; i < CharacterClassCatalog.All.Count; i++)
        {
            int idx = i;
            CharacterClassData cls = CharacterClassCatalog.GetByIndex(i);
            var b = new Button
            {
                Text = $"[{keyTags[i]}] {cls.DisplayName}",
                FocusMode = Control.FocusModeEnum.None,
            };
            b.AddThemeFontOverride("font", _uiFont);
            b.AddThemeFontSizeOverride("font_size", 11);
            b.Pressed += () => SelectCharacterClass(idx);
            chb.AddChild(b);
            _classButtons[i] = b;
        }

        // 3) Top-center 2.0s fade region banner
        _regionBannerPanel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _regionBannerPanel.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _regionBannerPanel.OffsetLeft = -190.0f;
        _regionBannerPanel.OffsetTop = 64.0f;
        _regionBannerPanel.OffsetRight = 190.0f;
        _regionBannerPanel.OffsetBottom = 114.0f;
        _regionBannerPanel.AddThemeStyleboxOverride("panel", MakeHudStyle(new Color(0.05f, 0.06f, 0.11f, 0.86f), new Color(0.92f, 0.76f, 0.44f, 0.75f)));
        hudLayer.AddChild(_regionBannerPanel);

        _regionBannerLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _regionBannerLabel.AddThemeFontOverride("font", _uiFont);
        _regionBannerLabel.AddThemeFontSizeOverride("font_size", 20);
        _regionBannerLabel.AddThemeColorOverride("font_color", new Color(0.98f, 0.92f, 0.72f, 1.0f));
        _regionBannerPanel.AddChild(_regionBannerLabel);

        // 4) Bottom-center [F] proximity prompt
        _promptPanel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _promptPanel.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        _promptPanel.OffsetLeft = -210.0f;
        _promptPanel.OffsetTop = -110.0f;
        _promptPanel.OffsetRight = 210.0f;
        _promptPanel.OffsetBottom = -74.0f;
        _promptPanel.AddThemeStyleboxOverride("panel", MakeHudStyle(new Color(0.08f, 0.09f, 0.15f, 0.90f), new Color(0.94f, 0.80f, 0.44f, 0.82f)));
        hudLayer.AddChild(_promptPanel);

        _promptLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _promptLabel.AddThemeFontOverride("font", _uiFont);
        _promptLabel.AddThemeFontSizeOverride("font_size", 14);
        _promptLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.94f, 0.74f, 1.0f));
        _promptPanel.AddChild(_promptLabel);

        // 5) Compact top-right status toast (strictly separated from bottom HUD -> ZERO 3-stack overlap!)
        _toastPanel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _toastPanel.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        _toastPanel.OffsetLeft = -435.0f;
        _toastPanel.OffsetTop = 58.0f;
        _toastPanel.OffsetRight = -14.0f;
        _toastPanel.OffsetBottom = 92.0f;
        _toastPanel.AddThemeStyleboxOverride("panel", MakeHudStyle(new Color(0.06f, 0.11f, 0.14f, 0.90f), new Color(0.54f, 0.92f, 0.76f, 0.80f)));
        hudLayer.AddChild(_toastPanel);

        _toastLabel = new Label { HorizontalAlignment = HorizontalAlignment.Right };
        _toastLabel.AddThemeFontOverride("font", _uiFont);
        _toastLabel.AddThemeFontSizeOverride("font_size", 13);
        _toastLabel.AddThemeColorOverride("font_color", new Color(0.88f, 1.0f, 0.92f, 1.0f));
        _toastPanel.AddChild(_toastLabel);

        // 6) Compact bottom action bar
        var barPanel = new PanelContainer();
        barPanel.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        barPanel.OffsetLeft = -330.0f;
        barPanel.OffsetTop = -52.0f;
        barPanel.OffsetRight = 330.0f;
        barPanel.OffsetBottom = -14.0f;
        barPanel.AddThemeStyleboxOverride("panel", MakeHudStyle(new Color(0.06f, 0.07f, 0.12f, 0.84f), new Color(0.84f, 0.70f, 0.42f, 0.55f)));
        hudLayer.AddChild(barPanel);

        _skillBarLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _skillBarLabel.AddThemeFontOverride("font", _uiFont);
        _skillBarLabel.AddThemeFontSizeOverride("font_size", 13);
        _skillBarLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.92f, 0.84f, 1.0f));
        barPanel.AddChild(_skillBarLabel);

        // 7) [M] Exploration Atlas Overlay layer
        var mapLayer = new CanvasLayer { Name = "WorldMapLayer", Layer = 12 };
        AddChild(mapLayer);
        MapOverlay = new WorldMapOverlay { Name = "WorldMapOverlay" };
        mapLayer.AddChild(MapOverlay);
        MapOverlay.Initialize(Graph, Progress);
        MapOverlay.OverlayVisibilityChanged += OnAnyOverlayVisibilityChanged;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        if (_toastRemaining > 0.0f)
        {
            _toastRemaining -= dt;
            if (_toastRemaining <= 0.0f && _toastPanel != null)
            {
                _toastPanel.Visible = false;
            }
        }

        UpdateNearestInteractable();
        CheckOrganicLandmarks();
        UpdateHudTexts();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo) return;
        if (IsTransitioning) return;

        // [M] Toggle Exploration Atlas (mutually exclusive with [K] Skill Tree)
        if (key.Keycode == Key.M)
        {
            if (SkillOverlay?.IsOpen == true) SkillOverlay.SetOpen(false);
            MapOverlay?.ToggleOpen();
            GetViewport().SetInputAsHandled();
            return;
        }

        // [K] Toggle Skill Tree (mutually exclusive with [M] Exploration Atlas)
        if (key.Keycode == Key.K)
        {
            if (MapOverlay?.IsOpen == true) MapOverlay.SetOpen(false);
            SkillOverlay?.ToggleOpen();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (key.Keycode == Key.Escape)
        {
            if (MapOverlay?.IsOpen == true)
            {
                MapOverlay.SetOpen(false);
                GetViewport().SetInputAsHandled();
                return;
            }
        }

        if (SkillOverlay?.IsOpen == true || MapOverlay?.IsOpen == true) return;

        // [F] Interact with nearest world interactable
        if (key.Keycode == Key.F)
        {
            TryInteractNearest();
            GetViewport().SetInputAsHandled();
            return;
        }

        // Preserve 100% of Lookdev hotkeys: 1~5, L, Tab, 6~0
        switch (key.Keycode)
        {
            case Key.Key1:
                CameraRig?.ToggleDof();
                GetViewport().SetInputAsHandled();
                break;
            case Key.Key2:
                if (_runtimeEnv != null) _runtimeEnv.SsaoEnabled = !_runtimeEnv.SsaoEnabled;
                GetViewport().SetInputAsHandled();
                break;
            case Key.Key3:
                if (_runtimeEnv != null) _runtimeEnv.GlowEnabled = !_runtimeEnv.GlowEnabled;
                GetViewport().SetInputAsHandled();
                break;
            case Key.Key4:
                if (_runtimeEnv != null) _runtimeEnv.VolumetricFogEnabled = !_runtimeEnv.VolumetricFogEnabled;
                GetViewport().SetInputAsHandled();
                break;
            case Key.Key5:
                ApplyLightingPreset(CurrentPreset == Hd2dLookdevController.LightingPreset.GoldenHour
                    ? Hd2dLookdevController.LightingPreset.TwilightLanternNight
                    : Hd2dLookdevController.LightingPreset.GoldenHour);
                GetViewport().SetInputAsHandled();
                break;
            case Key.L:
                Player?.ToggleLantern();
                GetViewport().SetInputAsHandled();
                break;
            case Key.Tab:
                SelectCharacterClass(ActiveClassIndex + 1);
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

    public int GetWoodCount() => Progress.Wood;
    public int GetStoneCount() => Progress.Stone;
    public int GetSlimeGelCount() => Progress.SlimeGel;
    public int GetHideCount() => Progress.Hide;
    public bool IsToastVisible() => _toastPanel?.Visible == true;
    public void ClearToast()
    {
        _toastRemaining = 0.0f;
        if (_toastPanel != null) _toastPanel.Visible = false;
        if (_toastLabel != null) _toastLabel.Text = string.Empty;
    }

    /// <summary>
    /// Increments the transition epoch and cancels every active toast and floating popup
    /// so previous-map delayed toasts/popups (e.g. '석재 +2 채집') can NEVER appear after arrival!
    /// </summary>
    public void CancelAllPendingPopupsAndToasts()
    {
        MapTransitionEpoch++;
        ClearToast();
        if (SkillCaster?.VfxRoot != null && IsInstanceValid(SkillCaster.VfxRoot))
        {
            foreach (Node child in SkillCaster.VfxRoot.GetChildren())
            {
                if (child is Label3D)
                {
                    child.QueueFree();
                }
            }
        }
    }
    public int GetBuiltStructureCount() => Progress.BuiltStructures.Count;
    public int GetLitCampfireCount() => Progress.LitCampfires.Count;
    public int GetDiscoveredLandmarkCount() => Progress.DiscoveredLandmarks.Count;
    public int GetUnlockedRouteCount() => Progress.UnlockedRoutes.Count;
    public string GetCurrentRegionId() => Progress.CurrentRegionId;
    public string GetActiveClassId() => CharacterClassCatalog.GetByIndex(ActiveClassIndex).Id;
    public bool HasRelicId(string relicId) => Progress.HasRelic(relicId);
    public void ToggleBookmarkRegion(string regionId)
    {
        Progress.ToggleBookmark(regionId);
        MapOverlay?.RefreshView();
    }

    public bool TryInteractNearest()
    {
        UpdateNearestInteractable();
        if (_nearestInteractable == null) return false;
        _nearestInteractable.Interact(this);
        return true;
    }

    public void SelectCharacterClass(int index, bool flash = true)
    {
        int count = CharacterClassCatalog.All.Count;
        ActiveClassIndex = ((index % count) + count) % count;
        CharacterClassData cls = CharacterClassCatalog.GetByIndex(ActiveClassIndex);
        Player?.ApplyCharacterClass(cls, flash);
        SkillOverlay?.SetActiveCharacterClass(cls.DisplayName, cls.Subtitle, cls.AccentColor);
        for (int i = 0; i < _classButtons.Length; i++)
        {
            Button? b = _classButtons[i];
            if (b == null) continue;
            CharacterClassData c = CharacterClassCatalog.GetByIndex(i);
            b.Modulate = i == ActiveClassIndex ? c.AccentColor.Lightened(0.28f) : new Color(0.76f, 0.78f, 0.86f, 0.82f);
        }
        UpdateHudTexts();
    }

    public void ApplyLightingPreset(Hd2dLookdevController.LightingPreset preset)
    {
        CurrentPreset = preset;
        bool isNight = preset == Hd2dLookdevController.LightingPreset.TwilightLanternNight;

        if (SunLight != null)
        {
            SunLight.LightColor = isNight ? new Color(0.28f, 0.42f, 0.88f, 1.0f) : new Color(1.0f, 0.82f, 0.58f, 1.0f);
            SunLight.LightEnergy = isNight ? 0.09f : 1.85f;
            SunLight.RotationDegrees = isNight ? new Vector3(-48.0f, -24.0f, 0.0f) : new Vector3(-34.0f, -38.0f, 0.0f);
        }

        if (_runtimeSkyMat != null)
        {
            _runtimeSkyMat.SkyTopColor = isNight ? new Color(0.008f, 0.015f, 0.055f, 1.0f) : new Color(0.18f, 0.24f, 0.40f, 1.0f);
            _runtimeSkyMat.SkyHorizonColor = isNight ? new Color(0.025f, 0.035f, 0.11f, 1.0f) : new Color(0.72f, 0.46f, 0.36f, 1.0f);
            _runtimeSkyMat.GroundBottomColor = isNight ? new Color(0.006f, 0.01f, 0.03f, 1.0f) : new Color(0.10f, 0.10f, 0.18f, 1.0f);
            _runtimeSkyMat.GroundHorizonColor = isNight ? new Color(0.018f, 0.025f, 0.065f, 1.0f) : new Color(0.28f, 0.24f, 0.34f, 1.0f);
        }

        if (_runtimeEnv != null)
        {
            _runtimeEnv.BackgroundEnergyMultiplier = isNight ? 0.14f : 1.0f;
            _runtimeEnv.AmbientLightSource = isNight ? Godot.Environment.AmbientSource.Color : Godot.Environment.AmbientSource.Sky;
            _runtimeEnv.AmbientLightColor = isNight ? new Color(0.028f, 0.045f, 0.12f, 1.0f) : new Color(0.26f, 0.28f, 0.44f, 1.0f);
            _runtimeEnv.AmbientLightSkyContribution = isNight ? 0.06f : 0.55f;
            _runtimeEnv.AmbientLightEnergy = isNight ? 0.12f : 0.72f;
            _runtimeEnv.TonemapExposure = isNight ? 0.84f : 1.0f;

            _runtimeEnv.GlowIntensity = isNight ? 0.86f : 0.48f;
            _runtimeEnv.GlowStrength = isNight ? 1.12f : 0.86f;
            _runtimeEnv.GlowBloom = isNight ? 0.26f : 0.13f;
            _runtimeEnv.GlowHdrThreshold = isNight ? 0.72f : 1.05f;

            _runtimeEnv.VolumetricFogDensity = isNight ? 0.016f : 0.010f;
            _runtimeEnv.VolumetricFogAlbedo = isNight ? new Color(0.07f, 0.10f, 0.22f, 1.0f) : new Color(0.76f, 0.65f, 0.72f, 1.0f);
            _runtimeEnv.VolumetricFogEmission = isNight ? new Color(0.005f, 0.01f, 0.035f, 1.0f) : new Color(0.22f, 0.16f, 0.26f, 1.0f);
            _runtimeEnv.VolumetricFogEmissionEnergy = isNight ? 0.05f : 0.12f;
        }

        float lightMul = isNight ? 1.25f : 0.68f;
        for (int i = 0; i < _mapLights.Count; i++)
        {
            if (IsInstanceValid(_mapLights[i]))
            {
                _mapLights[i].LightEnergy = _baseMapLightEnergies[i] * lightMul;
            }
        }

        Player?.SetLanternPresetMultiplier(isNight ? 0.92f : 0.75f);
    }

    public void RequestTransition(string targetRegionId, string targetSpawnName)
    {
        if (IsTransitioning) return;
        if (!Graph.TryGetRegion(targetRegionId, out WorldRegionDef? region) || region == null || !region.IsPlayable)
        {
            ShowToast("아직 개척되지 않은 지역입니다.");
            return;
        }

        // Immediately cancel all previous-map toasts & pending popups so nothing lingers across transitions!
        CancelAllPendingPopupsAndToasts();

        IsTransitioning = true;
        if (Player != null) Player.InputLocked = true;
        if (SkillCaster != null) SkillCaster.InputLocked = true;
        if (_promptPanel != null) _promptPanel.Visible = false;

        // 6-stage fade transition:
        // Stage 3: Lock input & black fade out (0.35s)
        Tween tw = CreateTween();
        if (TransitionFadeRect != null)
        {
            tw.TweenProperty(TransitionFadeRect, "color:a", 1.0f, FadeDuration);
        }
        // Stage 4 & 5: Unload old map, load new map, restore WorldProgressState, place at SpawnPoint, instant Camera/AutoDoF snap
        tw.TweenCallback(Callable.From(() => LoadRegionImmediate(targetRegionId, targetSpawnName, showBanner: false)));
        // Stage 6: Fade in (0.35s), resume input, display 2.0s region banner
        if (TransitionFadeRect != null)
        {
            tw.TweenProperty(TransitionFadeRect, "color:a", 0.0f, FadeDuration);
        }
        tw.TweenCallback(Callable.From(() =>
        {
            ClearToast();
            IsTransitioning = false;
            OnAnyOverlayVisibilityChanged(false);
            if (Graph.TryGetRegion(targetRegionId, out WorldRegionDef? loadedReg) && loadedReg != null)
            {
                ShowRegionBanner(loadedReg.DisplayName);
            }
        }));
    }

    public void LoadRegionImmediate(string regionId, string spawnName, bool showBanner)
    {
        CancelAllPendingPopupsAndToasts();
        if (MapContainer == null) return;
        if (!Graph.TryGetRegion(regionId, out WorldRegionDef? region) || region == null || string.IsNullOrEmpty(region.ScenePath))
        {
            GD.PushError($"[WorldTransitionManager] Unknown or unplayable region '{regionId}'.");
            return;
        }

        if (ActiveMapRoot != null && IsInstanceValid(ActiveMapRoot))
        {
            MapContainer.RemoveChild(ActiveMapRoot);
            ActiveMapRoot.QueueFree();
            ActiveMapRoot = null;
        }

        PackedScene? packed = ResourceLoader.Load<PackedScene>(region.ScenePath);
        if (packed == null)
        {
            GD.PushError($"[WorldTransitionManager] Failed to load map scene '{region.ScenePath}'.");
            return;
        }

        Node inst = packed.Instantiate();
        ActiveMapRoot = inst as Node3D;
        MapContainer.AddChild(inst);

        Progress.MarkRegionVisited(region.Id);

        // Restore persistent world state across every entity in the freshly loaded map
        RestoreAllRestorables(inst);

        // Collect map OmniLights for Golden Hour / Night preset scaling
        _mapLights.Clear();
        _baseMapLightEnergies.Clear();
        CollectMapLights(inst);
        ApplyLightingPreset(CurrentPreset);

        // Stage 5: Move Player to named SpawnPoint + instant CameraRig & Auto DoF snap
        Vector3 spawnPos = FindSpawnPosition(inst, spawnName);
        if (Player != null)
        {
            Player.GlobalPosition = spawnPos;
            Player.ResetForMapTransition();
        }
        CameraRig?.SnapToTarget();

        if (showBanner)
        {
            ShowRegionBanner(region.DisplayName);
        }
    }

    private void RestoreAllRestorables(Node root)
    {
        if (root is IWorldStateRestorable restorable)
        {
            restorable.BindAndRestore(this, Progress);
        }
        foreach (Node child in root.GetChildren())
        {
            RestoreAllRestorables(child);
        }
    }

    private void CollectMapLights(Node root)
    {
        if (root is OmniLight3D light)
        {
            _mapLights.Add(light);
            _baseMapLightEnergies.Add(light.LightEnergy);
        }
        foreach (Node child in root.GetChildren())
        {
            CollectMapLights(child);
        }
    }

    private static Vector3 FindSpawnPosition(Node mapRoot, string spawnName)
    {
        Node? spawns = mapRoot.GetNodeOrNull("SpawnPoints");
        if (spawns != null)
        {
            Node3D? exact = spawns.GetNodeOrNull<Node3D>(spawnName);
            if (exact != null) return exact.GlobalPosition;
            Node3D? fallback = spawns.GetNodeOrNull<Node3D>("Default");
            if (fallback != null) return fallback.GlobalPosition;
            foreach (Node child in spawns.GetChildren())
            {
                if (child is Node3D n3) return n3.GlobalPosition;
            }
        }
        return new Vector3(0.0f, 0.1f, 0.0f);
    }

    private void UpdateNearestInteractable()
    {
        _nearestInteractable = null;
        if (Player == null || IsTransitioning || SkillOverlay?.IsOpen == true || MapOverlay?.IsOpen == true)
        {
            if (_promptPanel != null) _promptPanel.Visible = false;
            return;
        }

        Vector3 pPos = Player.GlobalPosition;
        float bestDist = float.MaxValue;
        foreach (Node node in GetTree().GetNodesInGroup("world_interactables"))
        {
            if (node is not IWorldInteractable inter) continue;
            if (!inter.CanInteract(Progress)) continue;
            Vector3 iPos = inter.GetInteractWorldPosition();
            float dist = new Vector2(iPos.X - pPos.X, iPos.Z - pPos.Z).Length();
            if (dist <= inter.GetInteractRadius() && dist < bestDist)
            {
                bestDist = dist;
                _nearestInteractable = inter;
            }
        }

        if (_promptPanel != null && _promptLabel != null)
        {
            if (_nearestInteractable != null)
            {
                _promptLabel.Text = _nearestInteractable.GetPromptText(Progress);
                _promptPanel.Visible = true;
            }
            else
            {
                _promptPanel.Visible = false;
            }
        }
    }

    private void CheckOrganicLandmarks()
    {
        if (Player == null) return;
        if (string.Equals(Progress.CurrentRegionId, WorldGraphData.RegionPlains, StringComparison.OrdinalIgnoreCase))
        {
            // Discovering the peaceful southern-east lakeside organically on approach
            Vector3 p = Player.GlobalPosition;
            if (!Progress.DiscoveredLandmarks.Contains("plains_lake") && p.X >= 5.5f && p.Z >= 4.2f)
            {
                Progress.DiscoverLandmark("plains_lake");
                ShowToast("명소 발견: 들판 호숫가");
            }
        }
    }

    public void ShowRegionBanner(string regionName)
    {
        if (_regionBannerPanel == null || _regionBannerLabel == null) return;
        _bannerTween?.Kill();
        _regionBannerLabel.Text = $"—  {regionName}  —";
        _regionBannerPanel.Visible = true;
        _regionBannerPanel.Modulate = new Color(1.0f, 1.0f, 1.0f, 0.0f);

        _bannerTween = CreateTween();
        _bannerTween.TweenProperty(_regionBannerPanel, "modulate:a", 1.0f, 0.22f);
        _bannerTween.TweenInterval(1.58f);
        _bannerTween.TweenProperty(_regionBannerPanel, "modulate:a", 0.0f, 0.35f);
        _bannerTween.TweenCallback(Callable.From(() => _regionBannerPanel.Visible = false));
    }

    public void ShowToast(string message, float duration = 2.0f)
    {
        if (IsTransitioning || _toastPanel == null || _toastLabel == null) return;
        _toastLabel.Text = message;
        _toastPanel.Visible = true;
        _toastRemaining = duration;
    }

    private void UpdateHudTexts()
    {
        if (_topStatusLabel != null)
        {
            string regName = Graph.TryGetRegion(Progress.CurrentRegionId, out WorldRegionDef? reg) && reg != null
                ? reg.DisplayName
                : Progress.CurrentRegionId;
            string relicStr = Progress.HasRelic(WorldGraphData.RelicForestSeal) ? "숲의 인장 ✓" : "인장 없음";
            string lootStr = "";
            if (Progress.SlimeGel > 0) lootStr += $"  ·  젤 {Progress.SlimeGel}";
            if (Progress.Hide > 0) lootStr += $"  ·  가죽 {Progress.Hide}";
            string clsName = Player?.CurrentClass.DisplayName ?? "성기사";
            string mode = Player?.RenderModeName ?? "FullSheetAnims";
            string normStr = Player?.HasActiveNormalMap == true ? "Nrm:ON" : "Nrm:OFF";
            string presetStr = CurrentPreset == Hd2dLookdevController.LightingPreset.GoldenHour ? "GoldenHour" : "Night";
            string dofStr = CameraRig?.DofEnabled == true ? "ON" : "OFF";

            _topStatusLabel.Text =
                $"{regName}  |  목재 {Progress.Wood}  ·  석재 {Progress.Stone}{lootStr}  ·  {relicStr}\n" +
                $"{clsName} ({mode} {normStr})  |  [5]{presetStr} [1]DoF:{dofStr} [L]등불";
        }

        if (_skillBarLabel != null)
        {
            CharacterClassData activeCls = CharacterClassCatalog.GetByIndex(ActiveClassIndex);
            CompiledSkillSpec? specQ = CurrentLoadout?.ActiveQ;
            bool evolvedQ = specQ != null && (specQ.BehaviorFlags & (SkillBehaviorFlags.CrimsonVortex | SkillBehaviorFlags.CrescentProjectile)) != 0;
            string jName = activeCls.HudBasicName;
            string qName = evolvedQ ? specQ!.DisplayName : activeCls.HudSkillQName;
            string eName = activeCls.HudSkillEName;
            string rName = activeCls.HudSkillRName;
            _skillBarLabel.Text = $"[J] {jName}   [Q] {qName}   [E] {eName}   [R] {rName}   |   [F] 상호작용   [K] 스킬   [M] 지도";
        }
    }

    private static StyleBoxFlat MakeHudStyle(Color bg, Color border)
    {
        return new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomRight = 6,
            CornerRadiusBottomLeft = 6,
            ContentMarginLeft = 12,
            ContentMarginTop = 6,
            ContentMarginRight = 12,
            ContentMarginBottom = 6,
        };
    }
}
