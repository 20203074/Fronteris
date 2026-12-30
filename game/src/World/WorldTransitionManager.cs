#nullable enable
using System;
using System.Collections.Generic;
using Fronteris.Classes;
using Fronteris.Lookdev;
using Fronteris.Skills;
using Fronteris.UI;
using Fronteris.Vfx;
using Godot;

namespace Fronteris.World;

public enum FrontierTimePreset
{
    Daylight = 0,        // [1] 맑은 오후
    GoldenAfternoon = 1, // [2] 옥토패스 황혼 (기본 — 맑은 대각선 빛줄기!)
    LanternNight = 2,    // [3] 등불 심야
}

/// <summary>
/// Persistent Concentric 3-Ring Vertical-Slice Host Controller (game/scenes/world/world_root.tscn).
/// - Zero forced tutorial maps or text walls: spawns directly at Ring 0 World Tree Capital (CHAPTER 01)
/// - Unified Octopath/Elliot Forward+ stack: Telephoto FOV 24 deg, AgX, SSAO + SSIL, crystal-clear dusk god-rays
/// - Drives live 3D rideable transports (Stagecoach / Cliff Cable Car), Waystone installation + 1.2s Uncharted Fog clearing,
///   diegetic Merchant Shop & Blacksmith Forge overlay, Concentric [M] World Map, and [K] Skill Tree overlay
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
    [Export] public string InitialRegionId { get; set; } = WorldGraphData.RegionCapital;
    [Export] public string InitialSpawnName { get; set; } = "Default";
    [Export] public float FadeDuration { get; set; } = 0.35f;

    public WorldGraphData Graph { get; private set; } = null!;
    public WorldProgressState Progress { get; private set; } = null!;
    public PartyNetworkManager? NetworkManager { get; private set; }
    public ENetPartySessionTransport? ENetTransport { get; private set; }
    public IPartySessionTransport SessionTransport { get; private set; } = new OfflineHostSessionTransport();
    public bool IsGuestSession => NetworkManager?.IsNetworkClient == true;
    public WorldMapOverlay? MapOverlay { get; private set; }
    public CapitalFacilityOverlay? FacilityOverlay { get; private set; }
    public GuildQuestOverlay? QuestOverlay { get; private set; }
    public QuestTrackerHud? QuestTracker { get; private set; }
    public PartyHudWidget? PartyHud { get; private set; }
    public BossHudBar? BossBar { get; private set; }
    public HostSessionOverlay? HostOverlay { get; private set; }
    public Node3D? ActiveMapRoot { get; private set; }
    public string SaveSlotName { get; set; } = "slot1";
    public bool AutoSaveEnabled { get; set; } = true;
    public bool IsTransitioning { get; private set; }
    public int MapTransitionEpoch { get; private set; }
    public FrontierTimePreset CurrentTimePreset { get; private set; } = FrontierTimePreset.GoldenAfternoon;
    public Hd2dLookdevController.LightingPreset CurrentPreset =>
        CurrentTimePreset == FrontierTimePreset.LanternNight
            ? Hd2dLookdevController.LightingPreset.TwilightLanternNight
            : Hd2dLookdevController.LightingPreset.GoldenHour;
    public int ActiveClassIndex { get; private set; }
    public bool HudVisible { get; private set; } = true;

    public SkillTreeData? SkillTree { get; private set; }
    public SkillBuildState? SkillState { get; private set; }
    public SkillTreeEvaluator? SkillEvaluator { get; private set; }
    public CompiledSkillLoadout? CurrentLoadout { get; private set; }

    private Godot.Environment? _runtimeEnv;
    private ProceduralSkyMaterial? _runtimeSkyMat;
    private readonly List<OmniLight3D> _mapLights = new();
    private readonly List<float> _baseMapLightEnergies = new();

    private Font? _uiFont;
    private CanvasLayer? _hudLayer;
    private Label? _topStatusLabel;
    private Label? _regionBannerLabel;
    private PanelContainer? _regionBannerPanel;
    private Label? _promptLabel;
    private PanelContainer? _promptPanel;
    private Label? _toastLabel;
    private PanelContainer? _toastPanel;
    private Label? _promotionLabel;
    private PanelContainer? _promotionPanel;
    private float _promotionRemaining;
    private Label? _skillBarLabel;
    private Button?[] _classButtons = Array.Empty<Button?>();

    private IWorldInteractable? _nearestInteractable;
    private float _toastRemaining;
    private Tween? _bannerTween;
    private Tween? _fogTween;
    private float _unchartedFogFactor; // 1.0 = thick uncharted canyon mist, 0.0 = crystal clear!

    // Active ride-aboard tracking (Stagecoach / Cliff Cable Car)
    private Node3D? _activeRideVehicle;
    private Vector3 _activeRideSeatOffset;
    private bool _activeRideHidePlayer;

    public override void _Ready()
    {
        Graph = WorldGraphData.CreateConcentricFrontier();
        Progress = new WorldProgressState();
        Progress.RankPromoted += OnAdventurerRankPromoted;

        // Attach live ENetMultiplayerPeer coordinator at fixed NodePath /root/WorldRoot/PartyNetworkManager
        NetworkManager = new PartyNetworkManager { Name = "PartyNetworkManager" };
        AddChild(NetworkManager);
        NetworkManager.Initialize(this);
        ENetTransport = new ENetPartySessionTransport(NetworkManager);
        SessionTransport = ENetTransport;
        SessionTransport.StartHostSession(Progress);
        NetworkManager.SessionStateChanged += OnPartySessionStateChanged;

        if (SkillCaster != null)
        {
            SkillCaster.LocalSkillCastBroadcast += evt => NetworkManager?.BroadcastLocalSkillCast(evt);
            SkillCaster.InterceptNetworkDamage = HandleInterceptNetworkDamage;
        }

        _uiFont = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 600,
        };

        SetupRuntimeEnvironment();
        ConfigureTelephotoCamera();
        InitializeSkillSystem();
        BuildWorldHudAndOverlays();
        SelectCharacterClass(0, flash: false);
        ApplyTimePreset(FrontierTimePreset.GoldenAfternoon);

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

        _runtimeEnv.TonemapMode = Godot.Environment.ToneMapper.Agx;
        _runtimeEnv.TonemapAgxWhite = 4.6f;
        _runtimeEnv.TonemapAgxContrast = 1.26f;
        _runtimeEnv.SsaoEnabled = true;
        _runtimeEnv.SsaoRadius = 1.15f;
        _runtimeEnv.SsaoIntensity = 2.05f;
        _runtimeEnv.SsaoPower = 1.50f;
        _runtimeEnv.SsilEnabled = true;
        _runtimeEnv.SsilRadius = 3.2f;
        _runtimeEnv.SsilIntensity = 0.68f;
        _runtimeEnv.GlowEnabled = true;
        _runtimeEnv.GlowNormalized = true;
        _runtimeEnv.GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive;
        _runtimeEnv.VolumetricFogEnabled = true;

        WorldEnv.Environment = _runtimeEnv;

        if (SunLight != null)
        {
            SunLight.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits;
            SunLight.DirectionalShadowMaxDistance = 78.0f;
            SunLight.DirectionalShadowBlendSplits = true;
            SunLight.ShadowBias = 0.03f;
            SunLight.ShadowNormalBias = 1.45f;
        }
    }

    private void ConfigureTelephotoCamera()
    {
        if (CameraRig == null) return;
        // Octopath Traveler 0 / Elliot Telephoto Miniature Camera (FOV 24 deg, Pitch -24 deg, Zero foreground bokeh!)
        CameraRig.FieldOfView = 24.0f;
        CameraRig.PitchDegrees = -24.0f;
        CameraRig.FollowOffset = new Vector3(0.0f, 10.6f, 22.0f);
        CameraRig.ZFollowRatio = 0.92f;
        CameraRig.YFollowRatio = 0.72f;
        CameraRig.NearFocusMargin = 10.5f;
        CameraRig.FarFocusMargin = 9.0f;
        CameraRig.NearBlurTransition = 3.0f;
        CameraRig.FarBlurTransition = 8.5f;
        CameraRig.DofBlurAmount = 0.068f;
        if (CameraRig.Camera != null)
        {
            CameraRig.Camera.Fov = 24.0f;
            CameraRig.Camera.CullMask = 7; // Layers 1 (world) | 2 (water) | 4 (terrain)
            CameraRig.Camera.RotationDegrees = new Vector3(-24.0f, 0.0f, 0.0f);
            CameraRig.Camera.Far = 160.0f;
        }
    }

    private void InitializeSkillSystem()
    {
        SkillTree = StarterSkillTreeFactory.CreateStarterTree();
        SkillState = new SkillBuildState(SkillTree);
        SkillEvaluator = new SkillTreeEvaluator(SkillTree, SkillState);

        SkillState.SwitchPreset(0);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.AtkWhirlwindId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.MobDashId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.DefAegisId);

        SkillState.SwitchPreset(1);
        for (int i = 0; i < 3; i++) SkillEvaluator.TryAllocate(StarterSkillTreeFactory.AtkWhirlwindId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.AtkEvoCrescentId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.MobDashId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.MobHasteId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.MobMultiProjId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.MobMultiProjId);
        SkillEvaluator.TryAllocate(StarterSkillTreeFactory.DefAegisId);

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
            SkillOverlay.OverlayVisibilityChanged += open =>
            {
                if (open) Progress.AcknowledgeSkillGrowthBadge();
                OnAnyOverlayVisibilityChanged(open);
            };
        }

        RecompileSkills();
    }

    private void RecompileSkills()
    {
        if (SkillTree == null || SkillState == null) return;
        CurrentLoadout = SkillCompiler.Compile(SkillTree, SkillState);
        SyncEquipmentAttackPower();
        SkillCaster?.SetLoadout(CurrentLoadout);
        UpdateHudTexts();
    }

    private void SyncEquipmentAttackPower()
    {
        if (SkillCaster != null)
        {
            SkillCaster.BaseAttackPower = 100.0f + Progress.EquippedAttackBonus;
        }
    }

    private void OnAnyOverlayVisibilityChanged(bool _)
    {
        bool locked = IsTransitioning
            || (SkillOverlay?.IsOpen == true)
            || (MapOverlay?.IsOpen == true)
            || (FacilityOverlay?.IsOpen == true)
            || (QuestOverlay?.IsOpen == true)
            || (HostOverlay?.IsOpen == true);
        if (Player != null) Player.InputLocked = locked;
        if (SkillCaster != null) SkillCaster.InputLocked = locked;
    }

    private void BuildWorldHudAndOverlays()
    {
        _hudLayer = new CanvasLayer { Name = "WorldHudLayer", Layer = 5 };
        AddChild(_hudLayer);

        // 1) Compact top-left status pill (ZERO linear quest checklist or tutorial instructions!)
        var topPanel = new PanelContainer { OffsetLeft = 14.0f, OffsetTop = 12.0f };
        topPanel.AddThemeStyleboxOverride("panel", MakeHudStyle(new Color(0.06f, 0.07f, 0.12f, 0.78f), new Color(0.86f, 0.72f, 0.44f, 0.48f)));
        _hudLayer.AddChild(topPanel);

        _topStatusLabel = new Label();
        _topStatusLabel.AddThemeFontOverride("font", _uiFont);
        _topStatusLabel.AddThemeFontSizeOverride("font_size", 12);
        _topStatusLabel.AddThemeColorOverride("font_color", new Color(0.96f, 0.94f, 0.88f, 1.0f));
        topPanel.AddChild(_topStatusLabel);

        // 2) Top-right compact 5-class mini switcher
        var classBar = new PanelContainer();
        classBar.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        classBar.OffsetLeft = -438.0f;
        classBar.OffsetTop = 12.0f;
        classBar.OffsetRight = -14.0f;
        classBar.OffsetBottom = 48.0f;
        classBar.AddThemeStyleboxOverride("panel", MakeHudStyle(new Color(0.06f, 0.07f, 0.12f, 0.78f), new Color(0.86f, 0.72f, 0.44f, 0.48f)));
        _hudLayer.AddChild(classBar);

        var chb = new HBoxContainer();
        chb.AddThemeConstantOverride("separation", 4);
        classBar.AddChild(chb);
        _classButtons = new Button?[CharacterClassCatalog.All.Count];
        string[] keyTags = { "6", "7", "8", "9", "0" };
        for (int i = 0; i < CharacterClassCatalog.All.Count; i++)
        {
            int idx = i;
            CharacterClassData cls = CharacterClassCatalog.GetByIndex(i);
            var b = new Button { Text = $"[{keyTags[i]}] {cls.DisplayName}", FocusMode = Control.FocusModeEnum.None };
            b.AddThemeFontOverride("font", _uiFont);
            b.AddThemeFontSizeOverride("font_size", 11);
            b.Pressed += () => SelectCharacterClass(idx);
            chb.AddChild(b);
            _classButtons[i] = b;
        }

        // 3) Top-center 2.0s fade region banner
        _regionBannerPanel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _regionBannerPanel.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _regionBannerPanel.OffsetLeft = -210.0f;
        _regionBannerPanel.OffsetTop = 60.0f;
        _regionBannerPanel.OffsetRight = 210.0f;
        _regionBannerPanel.OffsetBottom = 108.0f;
        _regionBannerPanel.AddThemeStyleboxOverride("panel", MakeHudStyle(new Color(0.05f, 0.06f, 0.11f, 0.86f), new Color(0.92f, 0.76f, 0.44f, 0.78f)));
        _hudLayer.AddChild(_regionBannerPanel);

        _regionBannerLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _regionBannerLabel.AddThemeFontOverride("font", _uiFont);
        _regionBannerLabel.AddThemeFontSizeOverride("font_size", 20);
        _regionBannerLabel.AddThemeColorOverride("font_color", new Color(0.98f, 0.92f, 0.72f, 1.0f));
        _regionBannerPanel.AddChild(_regionBannerLabel);

        // 4) Bottom-center [F] proximity 1-line contextual prompt (ONLY when close to an interactable!)
        _promptPanel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _promptPanel.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        _promptPanel.OffsetLeft = -230.0f;
        _promptPanel.OffsetTop = -102.0f;
        _promptPanel.OffsetRight = 230.0f;
        _promptPanel.OffsetBottom = -66.0f;
        _promptPanel.AddThemeStyleboxOverride("panel", MakeHudStyle(new Color(0.07f, 0.09f, 0.14f, 0.90f), new Color(0.94f, 0.80f, 0.44f, 0.82f)));
        _hudLayer.AddChild(_promptPanel);

        _promptLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _promptLabel.AddThemeFontOverride("font", _uiFont);
        _promptLabel.AddThemeFontSizeOverride("font_size", 14);
        _promptLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.94f, 0.74f, 1.0f));
        _promptPanel.AddChild(_promptLabel);

        // 5) Compact top-right status toast (wide & wrapped so long byproduct drops never clip!)
        _toastPanel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _toastPanel.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        _toastPanel.OffsetLeft = -560.0f;
        _toastPanel.OffsetTop = 148.0f;
        _toastPanel.OffsetRight = -14.0f;
        _toastPanel.OffsetBottom = 186.0f;
        _toastPanel.AddThemeStyleboxOverride("panel", MakeHudStyle(new Color(0.06f, 0.11f, 0.14f, 0.92f), new Color(0.50f, 0.88f, 0.96f, 0.80f)));
        _hudLayer.AddChild(_toastPanel);

        _toastLabel = new Label { HorizontalAlignment = HorizontalAlignment.Right, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _toastLabel.AddThemeFontOverride("font", _uiFont);
        _toastLabel.AddThemeFontSizeOverride("font_size", 13);
        _toastLabel.AddThemeColorOverride("font_color", new Color(0.90f, 0.98f, 1.0f, 1.0f));
        _toastPanel.AddChild(_toastLabel);

        // 5B) Top-right golden Adventurer Rank Promotion Banner (fires on E- -> E -> E+ -> D- ...!)
        _promotionPanel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _promotionPanel.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        _promotionPanel.OffsetLeft = -560.0f;
        _promotionPanel.OffsetTop = 58.0f;
        _promotionPanel.OffsetRight = -14.0f;
        _promotionPanel.OffsetBottom = 112.0f;
        _promotionPanel.AddThemeStyleboxOverride("panel", MakeHudStyle(new Color(0.14f, 0.10f, 0.04f, 0.94f), new Color(1.0f, 0.84f, 0.36f, 0.96f)));
        _hudLayer.AddChild(_promotionPanel);

        _promotionLabel = new Label { HorizontalAlignment = HorizontalAlignment.Right, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _promotionLabel.AddThemeFontOverride("font", _uiFont);
        _promotionLabel.AddThemeFontSizeOverride("font_size", 13);
        _promotionLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.94f, 0.64f, 1.0f));
        _promotionPanel.AddChild(_promotionLabel);

        // 6) Compact bottom action bar
        var barPanel = new PanelContainer();
        barPanel.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        barPanel.OffsetLeft = -450.0f;
        barPanel.OffsetTop = -48.0f;
        barPanel.OffsetRight = 450.0f;
        barPanel.OffsetBottom = -12.0f;
        barPanel.AddThemeStyleboxOverride("panel", MakeHudStyle(new Color(0.06f, 0.07f, 0.12f, 0.82f), new Color(0.84f, 0.70f, 0.42f, 0.55f)));
        _hudLayer.AddChild(barPanel);

        _skillBarLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _skillBarLabel.AddThemeFontOverride("font", _uiFont);
        _skillBarLabel.AddThemeFontSizeOverride("font_size", 12);
        _skillBarLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.92f, 0.84f, 1.0f));
        barPanel.AddChild(_skillBarLabel);

        // 6B) Right-middle compact Quest Tracker HUD ([T] toggle, synced with [H]!)
        QuestTracker = new QuestTrackerHud { Name = "QuestTrackerHud" };
        _hudLayer.AddChild(QuestTracker);
        QuestTracker.Initialize(Progress);

        // 6B-2) Left-middle lightweight Party Mini HUD (auto-hidden during 1P offline, visible when 2+ connected!)
        PartyHud = new PartyHudWidget { Name = "PartyHudWidget" };
        _hudLayer.AddChild(PartyHud);

        // 6C) Top-center Regional World Boss HP & Break Bar
        BossBar = new BossHudBar { Name = "BossHudBar" };
        _hudLayer.AddChild(BossBar);

        // 7) [M] Concentric 3-Ring World Map Overlay
        var mapLayer = new CanvasLayer { Name = "WorldMapLayer", Layer = 12 };
        AddChild(mapLayer);
        MapOverlay = new WorldMapOverlay { Name = "WorldMapOverlay" };
        mapLayer.AddChild(MapOverlay);
        MapOverlay.Initialize(Graph, Progress);
        MapOverlay.OverlayVisibilityChanged += OnAnyOverlayVisibilityChanged;
        MapOverlay.WaystoneFastTravelRequested += OnMapWaystoneFastTravelRequested;

        // 8) Capital Merchant Shop / Blacksmith Forge Overlay
        var facLayer = new CanvasLayer { Name = "CapitalFacilityLayer", Layer = 13 };
        AddChild(facLayer);
        FacilityOverlay = new CapitalFacilityOverlay { Name = "CapitalFacilityOverlay" };
        facLayer.AddChild(FacilityOverlay);
        FacilityOverlay.Initialize(Progress);
        FacilityOverlay.OverlayVisibilityChanged += OnAnyOverlayVisibilityChanged;
        FacilityOverlay.EquipmentStatsChanged += () =>
        {
            SyncEquipmentAttackPower();
            AutoSaveHostWorld("equipment_craft");
            UpdateHudTexts();
        };

        // 9) Adventurer's Guild Request Board & Direct NPC Short Story Quest Overlay
        var questLayer = new CanvasLayer { Name = "GuildQuestLayer", Layer = 14 };
        AddChild(questLayer);
        QuestOverlay = new GuildQuestOverlay { Name = "GuildQuestOverlay" };
        questLayer.AddChild(QuestOverlay);
        QuestOverlay.Initialize(Progress);
        QuestOverlay.OverlayVisibilityChanged += OnAnyOverlayVisibilityChanged;
        QuestOverlay.QuestCompleted += _ =>
        {
            AutoSaveHostWorld("quest_complete");
            UpdateHudTexts();
        };
        QuestOverlay.OpenHostSessionRequested += OpenHostSessionOverlay;
        QuestOverlay.OpenBlacksmithRequested += () => OpenFacilityOverlay(CapitalFacilityKind.BlacksmithForge);

        // 10) [P] Personal Host World & Live ENet Party Session Panel
        var hostLayer = new CanvasLayer { Name = "HostSessionLayer", Layer = 15 };
        AddChild(hostLayer);
        HostOverlay = new HostSessionOverlay { Name = "HostSessionOverlay" };
        hostLayer.AddChild(HostOverlay);
        HostOverlay.Initialize(Progress, SessionTransport, ENetTransport, NetworkManager);
        HostOverlay.OverlayVisibilityChanged += OnAnyOverlayVisibilityChanged;
        HostOverlay.ManualSaveRequested += () => SaveHostWorldManual();
        HostOverlay.ManualLoadRequested += () => ReloadHostWorldFromDisk();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        if (_toastRemaining > 0.0f)
        {
            _toastRemaining -= dt;
            if (_toastRemaining <= 0.0f && _toastPanel != null) _toastPanel.Visible = false;
        }
        if (_promotionRemaining > 0.0f)
        {
            _promotionRemaining -= dt;
            if (_promotionRemaining <= 0.0f && _promotionPanel != null) _promotionPanel.Visible = false;
        }

        // Sync player + camera with moving Stagecoach or Cliff Cable Car during ride animations!
        if (_activeRideVehicle != null && IsInstanceValid(_activeRideVehicle) && Player != null)
        {
            Player.GlobalPosition = _activeRideVehicle.GlobalPosition + _activeRideSeatOffset;
            Player.Visible = !_activeRideHidePlayer;
        }

        UpdateNearestInteractable();
        UpdateActiveBossHud();
        UpdateHudTexts();
    }

    private void UpdateActiveBossHud()
    {
        if (BossBar == null) return;
        WorldBossUnit? engaged = GetEngagedBoss();
        BossBar.UpdateFromBoss(engaged);
    }

    public WorldBossUnit? GetEngagedBoss()
    {
        if (Player == null) return null;
        WorldBossUnit? best = null;
        float bestDist = float.MaxValue;
        foreach (Node node in GetTree().GetNodesInGroup(WorldBossUnit.BossGroup))
        {
            if (node is not WorldBossUnit boss || !IsInstanceValid(boss) || boss.IsDefeated || !boss.IsEngaged) continue;
            float d = Player.GlobalPosition.DistanceTo(boss.GlobalPosition);
            if (d < bestDist)
            {
                bestDist = d;
                best = boss;
            }
        }
        return best;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo) return;
        if (IsTransitioning) return;

        if (key.Keycode == Key.Escape)
        {
            if (HostOverlay?.IsOpen == true) { HostOverlay.SetOpen(false); GetViewport().SetInputAsHandled(); return; }
            if (QuestOverlay?.IsOpen == true) { QuestOverlay.SetOpen(false); GetViewport().SetInputAsHandled(); return; }
            if (FacilityOverlay?.IsOpen == true) { FacilityOverlay.SetOpen(false); GetViewport().SetInputAsHandled(); return; }
            if (MapOverlay?.IsOpen == true) { MapOverlay.SetOpen(false); GetViewport().SetInputAsHandled(); return; }
        }

        // Never hijack hotkeys while typing nickname / invite code / IP inside [P] Host Session panel!
        if (HostOverlay?.IsOpen == true && HostOverlay.IsTextInputFocused) return;

        if (key.Keycode == Key.P)
        {
            CloseOtherOverlays(exceptHost: true);
            HostOverlay?.ToggleOpen();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (key.Keycode == Key.F5)
        {
            SaveHostWorldManual();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (key.Keycode == Key.F9)
        {
            ReloadHostWorldFromDisk();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (key.Keycode == Key.M)
        {
            CloseOtherOverlays(exceptMap: true);
            MapOverlay?.ToggleOpen();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (key.Keycode == Key.K)
        {
            CloseOtherOverlays(exceptSkill: true);
            SkillOverlay?.ToggleOpen();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (key.Keycode == Key.T)
        {
            QuestTracker?.ToggleTracker();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (SkillOverlay?.IsOpen == true || MapOverlay?.IsOpen == true || FacilityOverlay?.IsOpen == true
            || QuestOverlay?.IsOpen == true || HostOverlay?.IsOpen == true) return;

        if (key.Keycode == Key.F)
        {
            TryInteractNearest();
            GetViewport().SetInputAsHandled();
            return;
        }

        switch (key.Keycode)
        {
            case Key.Key1: ApplyTimePreset(FrontierTimePreset.Daylight); GetViewport().SetInputAsHandled(); break;
            case Key.Key2: ApplyTimePreset(FrontierTimePreset.GoldenAfternoon); GetViewport().SetInputAsHandled(); break;
            case Key.Key3: ApplyTimePreset(FrontierTimePreset.LanternNight); GetViewport().SetInputAsHandled(); break;
            case Key.Key4:
                if (_runtimeEnv != null) _runtimeEnv.VolumetricFogEnabled = !_runtimeEnv.VolumetricFogEnabled;
                GetViewport().SetInputAsHandled();
                break;
            case Key.Key5:
                ApplyTimePreset(CurrentTimePreset == FrontierTimePreset.LanternNight
                    ? FrontierTimePreset.GoldenAfternoon
                    : FrontierTimePreset.LanternNight);
                GetViewport().SetInputAsHandled();
                break;
            case Key.H:
                SetHudVisible(!HudVisible);
                GetViewport().SetInputAsHandled();
                break;
            case Key.L:
                Player?.ToggleLantern();
                GetViewport().SetInputAsHandled();
                break;
            case Key.Tab: SelectCharacterClass(ActiveClassIndex + 1); GetViewport().SetInputAsHandled(); break;
            case Key.Key6: SelectCharacterClass(0); GetViewport().SetInputAsHandled(); break;
            case Key.Key7: SelectCharacterClass(1); GetViewport().SetInputAsHandled(); break;
            case Key.Key8: SelectCharacterClass(2); GetViewport().SetInputAsHandled(); break;
            case Key.Key9: SelectCharacterClass(3); GetViewport().SetInputAsHandled(); break;
            case Key.Key0: SelectCharacterClass(4); GetViewport().SetInputAsHandled(); break;
        }
    }

    // =========================================================================
    // PUBLIC API (Interactive Controls, Facilities, Transports, Waystones & Automated Recorder)
    // =========================================================================
    public void SetHudVisible(bool visible)
    {
        HudVisible = visible;
        if (_hudLayer != null) _hudLayer.Visible = visible;
        NetworkManager?.SetHudVisible(visible);
    }

    private void CloseOtherOverlays(bool exceptMap = false, bool exceptSkill = false, bool exceptFacility = false, bool exceptQuest = false, bool exceptHost = false)
    {
        if (!exceptMap && MapOverlay?.IsOpen == true) MapOverlay.SetOpen(false);
        if (!exceptSkill && SkillOverlay?.IsOpen == true) SkillOverlay.SetOpen(false);
        if (!exceptFacility && FacilityOverlay?.IsOpen == true) FacilityOverlay.SetOpen(false);
        if (!exceptQuest && QuestOverlay?.IsOpen == true) QuestOverlay.SetOpen(false);
        if (!exceptHost && HostOverlay?.IsOpen == true) HostOverlay.SetOpen(false);
    }

    public void OpenFacilityOverlay(CapitalFacilityKind kind)
    {
        CloseOtherOverlays(exceptFacility: true);
        FacilityOverlay?.Open(kind);
    }

    public void OpenGuildBoardOverlay()
    {
        CloseOtherOverlays(exceptQuest: true);
        QuestOverlay?.OpenGuildBoard();
    }

    public void OpenNpcQuestOverlay(string npcId)
    {
        CloseOtherOverlays(exceptQuest: true);
        QuestOverlay?.OpenNpcQuest(npcId);
    }

    public void OpenHostSessionOverlay()
    {
        CloseOtherOverlays(exceptHost: true);
        HostOverlay?.SetOpen(true);
    }

    public void OpenWorldMapForWaystoneTravel()
    {
        CloseOtherOverlays(exceptMap: true);
        MapOverlay?.SetOpen(true);
    }

    public bool AutoSaveHostWorld(string reason = "auto")
    {
        // Strict Guest Save Isolation: NEVER overwrite guest's local host_world_slot1.json while joined to another host!
        if (!AutoSaveEnabled || IsGuestSession) return false;
        string path = HostWorldSaveService.GetDefaultSlotOsPath(SaveSlotName);
        bool ok = HostWorldSaveService.SaveAtomicToPath(path, Progress, out _);
        if (ok) HostOverlay?.RefreshView();
        return ok;
    }

    public bool SaveHostWorldManual()
    {
        if (IsGuestSession)
        {
            string notice = "게스트 참가 중에는 호스트 월드에 기록됩니다 (본인 로컬 세이브 보호됨).";
            HostOverlay?.SetFeedback(notice);
            ShowToast(notice, 3.0f);
            return false;
        }
        string path = HostWorldSaveService.GetDefaultSlotOsPath(SaveSlotName);
        if (HostWorldSaveService.SaveAtomicToPath(path, Progress, out string err))
        {
            HostOverlay?.SetFeedback($"호스트 월드 저장 완료 ({DateTime.Now:HH:mm:ss})");
            ShowToast("호스트 월드 상태가 안전하게 저장되었습니다. [F5]", 2.8f);
            return true;
        }
        HostOverlay?.SetFeedback(err);
        ShowToast(err, 3.0f);
        return false;
    }

    public bool ReloadHostWorldFromDisk()
    {
        if (IsGuestSession)
        {
            string notice = "게스트 참가 중에는 로컬 세이브를 불러올 수 없습니다. 파티 나가기 후 이용해 주세요.";
            HostOverlay?.SetFeedback(notice);
            ShowToast(notice, 3.0f);
            return false;
        }
        string path = HostWorldSaveService.GetDefaultSlotOsPath(SaveSlotName);
        if (!HostWorldSaveService.TryLoadFromPath(path, Progress, out string err))
        {
            HostOverlay?.SetFeedback(err);
            ShowToast(err, 3.0f);
            return false;
        }

        SessionTransport.StartHostSession(Progress);
        SyncEquipmentAttackPower();
        string targetRegion = string.IsNullOrWhiteSpace(Progress.CurrentRegionId)
            ? WorldGraphData.RegionCapital
            : Progress.CurrentRegionId;
        LoadRegionImmediate(targetRegion, "Default", showBanner: false);
        QuestTracker?.Refresh();
        MapOverlay?.RefreshView();
        FacilityOverlay?.RefreshRows();
        HostOverlay?.SetFeedback($"저장된 호스트 월드 복원 완료 ({Progress.HostInviteCode})");
        ShowToast("저장된 호스트 월드를 불러왔습니다. [F9]", 3.0f);
        return true;
    }

    public void RefreshSceneNetworkMode()
    {
        if (ActiveMapRoot != null && IsInstanceValid(ActiveMapRoot))
        {
            RestoreAllRestorables(ActiveMapRoot);
        }
        _fogTween?.Kill();
        _unchartedFogFactor = Progress.IsRegionInUnchartedFog(Progress.CurrentRegionId, Graph) ? 1.0f : 0.0f;
        ApplyEnvironmentAndUnchartedFog();
        MapOverlay?.RefreshView();
        OnPartySessionStateChanged();
    }

    private void OnPartySessionStateChanged()
    {
        if (PartyHud != null && NetworkManager != null)
        {
            PartyHud.UpdatePartyState(
                SessionTransport.IsNetworkActive,
                SessionTransport.MaxPartySize,
                SessionTransport.WaystoneScope,
                SessionTransport.GetActiveMembers(Progress),
                Progress.CurrentRegionId);
        }
        HostOverlay?.RefreshView();
        UpdateHudTexts();
    }

    private bool HandleInterceptNetworkDamage(IDamageableTarget target, int damage, Vector3 fromPos, Color accentColor, bool isStagger)
    {
        if (!IsGuestSession || NetworkManager == null) return false;
        if (target is WorldBossUnit boss)
        {
            NetworkManager.SendGuestDamageRequest(isBoss: true, boss.BossId, damage, fromPos, accentColor, isStagger);
            return true;
        }
        if (target is FieldMonsterUnit mob)
        {
            NetworkManager.SendGuestDamageRequest(isBoss: false, mob.Name.ToString(), damage, fromPos, accentColor, isStagger);
            return true;
        }
        return false;
    }

    public void ApplyTimePresetByIndex(int idx)
    {
        ApplyTimePreset((FrontierTimePreset)Mathf.Clamp(idx, 0, 2));
    }

    public void ApplyLightingPreset(Hd2dLookdevController.LightingPreset preset)
    {
        ApplyTimePreset(preset == Hd2dLookdevController.LightingPreset.TwilightLanternNight
            ? FrontierTimePreset.LanternNight
            : FrontierTimePreset.GoldenAfternoon);
    }

    public void ApplyTimePreset(FrontierTimePreset preset)
    {
        CurrentTimePreset = preset;
        ApplyEnvironmentAndUnchartedFog();
    }

    public void ClearUnchartedFogSmooth(float durationSec = 1.2f)
    {
        _fogTween?.Kill();
        _fogTween = CreateTween();
        _fogTween.TweenMethod(
            Callable.From<float>(f =>
            {
                _unchartedFogFactor = f;
                ApplyEnvironmentAndUnchartedFog();
            }),
            _unchartedFogFactor,
            0.0f,
            Mathf.Max(0.1f, durationSec))
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
    }

    private void ApplyEnvironmentAndUnchartedFog()
    {
        if (_runtimeEnv == null || SunLight == null || _runtimeSkyMat == null) return;

        float uf = Mathf.Clamp(_unchartedFogFactor, 0.0f, 1.0f);
        float lightMul = 1.0f;

        switch (CurrentTimePreset)
        {
            case FrontierTimePreset.Daylight:
                _runtimeSkyMat.SkyTopColor = new Color(0.24f, 0.46f, 0.74f);
                _runtimeSkyMat.SkyHorizonColor = new Color(0.70f, 0.79f, 0.86f);
                _runtimeSkyMat.GroundBottomColor = new Color(0.16f, 0.17f, 0.14f);
                _runtimeSkyMat.GroundHorizonColor = new Color(0.46f, 0.49f, 0.44f);

                SunLight.RotationDegrees = new Vector3(-44.0f, -34.0f, 0.0f);
                SunLight.LightColor = new Color(1.0f, 0.95f, 0.86f);
                SunLight.LightEnergy = Mathf.Lerp(2.25f, 1.15f, uf);
                SunLight.LightVolumetricFogEnergy = Mathf.Lerp(2.4f, 3.6f, uf);

                _runtimeEnv.BackgroundEnergyMultiplier = Mathf.Lerp(1.0f, 0.62f, uf);
                _runtimeEnv.AmbientLightSource = Godot.Environment.AmbientSource.Color;
                _runtimeEnv.AmbientLightColor = new Color(0.60f, 0.68f, 0.82f).Lerp(new Color(0.32f, 0.40f, 0.50f), uf);
                _runtimeEnv.AmbientLightEnergy = Mathf.Lerp(0.50f, 0.42f, uf);
                _runtimeEnv.TonemapExposure = 1.02f;
                _runtimeEnv.GlowIntensity = 0.30f;
                _runtimeEnv.GlowBloom = 0.10f;

                _runtimeEnv.VolumetricFogDensity = Mathf.Lerp(0.0020f, 0.042f, uf);
                _runtimeEnv.VolumetricFogAlbedo = new Color(0.95f, 0.94f, 0.90f).Lerp(new Color(0.48f, 0.58f, 0.68f), uf);
                _runtimeEnv.VolumetricFogEmission = new Color(0.06f, 0.08f, 0.10f).Lerp(new Color(0.10f, 0.16f, 0.24f), uf);
                _runtimeEnv.VolumetricFogEmissionEnergy = Mathf.Lerp(0.004f, 0.24f, uf);
                _runtimeEnv.VolumetricFogAnisotropy = Mathf.Lerp(0.70f, 0.35f, uf);
                _runtimeEnv.VolumetricFogLength = Mathf.Lerp(54.0f, 34.0f, uf);
                _runtimeEnv.VolumetricFogAmbientInject = Mathf.Lerp(0.02f, 0.38f, uf);
                lightMul = 0.42f;
                break;

            case FrontierTimePreset.GoldenAfternoon:
                // Phase 1 Visual Fix #2: Crystal-clear Octopath dusk with halved haze veil & razor-clean diagonal golden god-rays!
                _runtimeSkyMat.SkyTopColor = new Color(0.22f, 0.36f, 0.60f).Lerp(new Color(0.12f, 0.19f, 0.30f), uf);
                _runtimeSkyMat.SkyHorizonColor = new Color(0.92f, 0.68f, 0.42f).Lerp(new Color(0.36f, 0.44f, 0.54f), uf);
                _runtimeSkyMat.GroundBottomColor = new Color(0.15f, 0.13f, 0.10f);
                _runtimeSkyMat.GroundHorizonColor = new Color(0.44f, 0.35f, 0.24f);

                SunLight.RotationDegrees = new Vector3(-24.0f, -46.0f, 0.0f);
                SunLight.LightColor = new Color(1.0f, 0.84f, 0.58f).Lerp(new Color(0.68f, 0.78f, 0.90f), uf);
                SunLight.LightEnergy = Mathf.Lerp(2.50f, 1.05f, uf);
                SunLight.LightVolumetricFogEnergy = Mathf.Lerp(11.5f, 3.8f, uf);

                _runtimeEnv.BackgroundEnergyMultiplier = Mathf.Lerp(0.96f, 0.52f, uf);
                _runtimeEnv.AmbientLightSource = Godot.Environment.AmbientSource.Color;
                _runtimeEnv.AmbientLightColor = new Color(0.52f, 0.56f, 0.72f).Lerp(new Color(0.26f, 0.36f, 0.48f), uf);
                _runtimeEnv.AmbientLightEnergy = Mathf.Lerp(0.44f, 0.38f, uf);
                _runtimeEnv.TonemapExposure = 1.04f;
                _runtimeEnv.GlowIntensity = 0.40f;
                _runtimeEnv.GlowBloom = 0.13f;

                _runtimeEnv.VolumetricFogDensity = Mathf.Lerp(0.0040f, 0.048f, uf);
                _runtimeEnv.VolumetricFogAlbedo = new Color(1.0f, 0.90f, 0.70f).Lerp(new Color(0.44f, 0.56f, 0.68f), uf);
                _runtimeEnv.VolumetricFogEmission = new Color(0.08f, 0.06f, 0.03f).Lerp(new Color(0.10f, 0.18f, 0.26f), uf);
                _runtimeEnv.VolumetricFogEmissionEnergy = Mathf.Lerp(0.005f, 0.28f, uf);
                _runtimeEnv.VolumetricFogAnisotropy = Mathf.Lerp(0.89f, 0.32f, uf);
                _runtimeEnv.VolumetricFogLength = Mathf.Lerp(56.0f, 34.0f, uf);
                _runtimeEnv.VolumetricFogAmbientInject = Mathf.Lerp(0.02f, 0.40f, uf);
                lightMul = 0.95f;
                break;

            case FrontierTimePreset.LanternNight:
                _runtimeSkyMat.SkyTopColor = new Color(0.015f, 0.035f, 0.11f);
                _runtimeSkyMat.SkyHorizonColor = new Color(0.05f, 0.10f, 0.22f);
                _runtimeSkyMat.GroundBottomColor = new Color(0.015f, 0.025f, 0.06f);
                _runtimeSkyMat.GroundHorizonColor = new Color(0.04f, 0.07f, 0.14f);

                SunLight.RotationDegrees = new Vector3(-40.0f, 36.0f, 0.0f);
                SunLight.LightColor = new Color(0.44f, 0.64f, 0.96f);
                SunLight.LightEnergy = 0.46f;
                SunLight.LightVolumetricFogEnergy = 1.6f;

                _runtimeEnv.BackgroundEnergyMultiplier = 0.36f;
                _runtimeEnv.AmbientLightSource = Godot.Environment.AmbientSource.Color;
                _runtimeEnv.AmbientLightColor = new Color(0.15f, 0.23f, 0.44f);
                _runtimeEnv.AmbientLightEnergy = 0.30f;
                _runtimeEnv.TonemapExposure = 1.06f;
                _runtimeEnv.GlowIntensity = 0.58f;
                _runtimeEnv.GlowBloom = 0.22f;

                _runtimeEnv.VolumetricFogDensity = Mathf.Lerp(0.0055f, 0.046f, uf);
                _runtimeEnv.VolumetricFogAlbedo = new Color(0.22f, 0.36f, 0.60f);
                _runtimeEnv.VolumetricFogEmission = new Color(0.03f, 0.06f, 0.12f);
                _runtimeEnv.VolumetricFogEmissionEnergy = Mathf.Lerp(0.03f, 0.22f, uf);
                _runtimeEnv.VolumetricFogAnisotropy = 0.65f;
                _runtimeEnv.VolumetricFogLength = 46.0f;
                _runtimeEnv.VolumetricFogAmbientInject = 0.06f;
                lightMul = 1.95f;
                break;
        }

        // Standard exponential depth fog ONLY when inside Uncharted Canyon before Waystone installation!
        _runtimeEnv.FogEnabled = uf > 0.02f;
        _runtimeEnv.FogLightColor = new Color(0.42f, 0.54f, 0.66f);
        _runtimeEnv.FogLightEnergy = 0.62f;
        _runtimeEnv.FogDensity = 0.032f * uf;

        for (int i = 0; i < _mapLights.Count; i++)
        {
            if (IsInstanceValid(_mapLights[i]))
            {
                _mapLights[i].LightEnergy = _baseMapLightEnergies[i] * lightMul;
            }
        }
        Player?.SetLanternPresetMultiplier(CurrentTimePreset == FrontierTimePreset.LanternNight ? 1.55f : 0.72f);
    }

    private void OnMapWaystoneFastTravelRequested(string targetRegionId)
    {
        if (Graph.TryGetRegion(targetRegionId, out WorldRegionDef? reg) && reg != null)
        {
            RequestWaystoneTeleport(targetRegionId, "FromWaystone", reg.DisplayName);
        }
    }

    public void RequestWaystoneTeleport(string targetRegionId, string targetSpawnName, string label)
    {
        if (IsTransitioning) return;
        if (!Graph.TryGetRegion(targetRegionId, out WorldRegionDef? region) || region == null || !region.IsPlayable) return;

        CancelAllPendingPopupsAndToasts();
        IsTransitioning = true;
        if (Player != null) Player.InputLocked = true;
        if (SkillCaster != null) SkillCaster.InputLocked = true;
        if (_promptPanel != null) _promptPanel.Visible = false;

        // Blue Waystone rune ring burst around player before swift teleport fade!
        if (Player != null)
        {
            PixelfxLibrary.SpawnOneShot(this, "combat", "holy_judgment_pillar", Player.GlobalPosition + new Vector3(0.0f, 1.35f, 0.0f), pixelSize: 0.024f, billboard: true);
        }

        Tween tw = CreateTween();
        tw.TweenInterval(0.32f);
        if (TransitionFadeRect != null)
        {
            TransitionFadeRect.Color = new Color(0.08f, 0.24f, 0.36f, 0.0f);
            tw.TweenProperty(TransitionFadeRect, "color:a", 1.0f, 0.30f);
        }
        tw.TweenCallback(Callable.From(() => LoadRegionImmediate(targetRegionId, targetSpawnName, showBanner: false)));
        if (TransitionFadeRect != null)
        {
            tw.TweenProperty(TransitionFadeRect, "color:a", 0.0f, 0.32f);
        }
        tw.TweenCallback(Callable.From(() =>
        {
            if (TransitionFadeRect != null) TransitionFadeRect.Color = new Color(0.0f, 0.0f, 0.0f, 0.0f);
            IsTransitioning = false;
            OnAnyOverlayVisibilityChanged(false);
            ShowRegionBanner(region.DisplayName);
        }));
    }

    /// <summary>
    /// Full 3D Rideable Transport Sequence (Stagecoach through Stone Arch Gate / Cliff Cable Car across Canyon)!
    /// </summary>
    public void RequestTransportTransition(MapTransportStation station)
    {
        if (IsTransitioning) return;
        if (!Graph.TryGetRegion(station.TargetRegionId, out WorldRegionDef? dstRegion) || dstRegion == null || !dstRegion.IsPlayable)
        {
            ShowToast(station.FutureRouteNotice, 2.8f);
            return;
        }

        CancelAllPendingPopupsAndToasts();
        IsTransitioning = true;
        if (Player != null) Player.InputLocked = true;
        if (SkillCaster != null) SkillCaster.InputLocked = true;
        if (_promptPanel != null) _promptPanel.Visible = false;

        MapTransportMode mode = station.TransportMode;
        string dstId = station.TargetRegionId;
        string dstSpawn = station.TargetSpawnName;

        _activeRideVehicle = station.VehicleRoot;
        _activeRideHidePlayer = mode == MapTransportMode.Stagecoach; // Inside coach vs standing visibly in open Cable Car gondola!
        if (mode == MapTransportMode.CableCar)
        {
            // Phase 1 Fix #1: Elevated open canyon vista camera so NO building roof ever blocks the Cliff Cable Car!
            CameraRig?.SetRideCameraOverride(new Vector3(5.6f, 6.8f, 11.4f), -22.5f, 22.0f);
        }
        Tween depTw = station.StartDepartureAnimation(Player, out _activeRideSeatOffset);

        depTw.TweenCallback(Callable.From(() =>
        {
            if (TransitionFadeRect != null) TransitionFadeRect.Color = new Color(0.0f, 0.0f, 0.0f, 0.0f);
        }));
        if (TransitionFadeRect != null)
        {
            depTw.TweenProperty(TransitionFadeRect, "color:a", 1.0f, FadeDuration);
        }
        depTw.TweenCallback(Callable.From(() =>
        {
            _activeRideVehicle = null;
            _activeRideHidePlayer = false;
            if (Player != null) Player.Visible = true;
            LoadRegionImmediate(dstId, dstSpawn, showBanner: false);

            // Play smooth arrival animation on matching destination transport station!
            MapTransportStation? arrivalStation = FindStationByMode(ActiveMapRoot, mode);
            if (arrivalStation != null && arrivalStation.VehicleRoot != null)
            {
                Vector3 incoming = mode == MapTransportMode.Stagecoach
                    ? new Vector3(-7.0f, 0.0f, 0.0f)
                    : new Vector3(0.0f, 0.0f, 7.0f);
                _activeRideVehicle = arrivalStation.VehicleRoot;
                _activeRideHidePlayer = mode == MapTransportMode.Stagecoach;
                _activeRideSeatOffset = mode == MapTransportMode.CableCar
                    ? new Vector3(0.0f, 0.18f, 0.0f)
                    : new Vector3(0.0f, 0.95f, 0.0f);
                Tween arrTw = arrivalStation.StartArrivalAnimation(incoming, 0.95f);
                if (TransitionFadeRect != null)
                {
                    arrTw.Parallel().TweenProperty(TransitionFadeRect, "color:a", 0.0f, FadeDuration);
                }
                arrTw.TweenCallback(Callable.From(() => FinishArrival(dstId, dstSpawn)));
            }
            else
            {
                Tween fadeIn = CreateTween();
                if (TransitionFadeRect != null) fadeIn.TweenProperty(TransitionFadeRect, "color:a", 0.0f, FadeDuration);
                fadeIn.TweenCallback(Callable.From(() => FinishArrival(dstId, dstSpawn)));
            }
        }));
    }

    private void FinishArrival(string regionId, string spawnName)
    {
        _activeRideVehicle = null;
        _activeRideHidePlayer = false;
        CameraRig?.ClearRideCameraOverride();
        if (Player != null)
        {
            Player.Visible = true;
            if (ActiveMapRoot != null)
            {
                Player.GlobalPosition = FindSpawnPosition(ActiveMapRoot, spawnName);
                Player.ResetForMapTransition();
            }
        }
        CameraRig?.SnapToTarget();
        IsTransitioning = false;
        OnAnyOverlayVisibilityChanged(false);
        AutoSaveHostWorld("map_transition");
        if (Graph.TryGetRegion(regionId, out WorldRegionDef? reg) && reg != null)
        {
            ShowRegionBanner(reg.DisplayName);
        }
    }

    private static MapTransportStation? FindStationByMode(Node? root, MapTransportMode mode)
    {
        if (root == null) return null;
        if (root is MapTransportStation st && st.TransportMode == mode) return st;
        foreach (Node ch in root.GetChildren())
        {
            MapTransportStation? found = FindStationByMode(ch, mode);
            if (found != null) return found;
        }
        return null;
    }

    public void RequestTransition(string targetRegionId, string targetSpawnName)
    {
        if (IsTransitioning) return;
        if (!Graph.TryGetRegion(targetRegionId, out WorldRegionDef? region) || region == null || !region.IsPlayable)
        {
            ShowToast("아직 개척되지 않은 지역입니다.");
            return;
        }

        CancelAllPendingPopupsAndToasts();
        IsTransitioning = true;
        if (Player != null) Player.InputLocked = true;
        if (SkillCaster != null) SkillCaster.InputLocked = true;
        if (_promptPanel != null) _promptPanel.Visible = false;

        Tween tw = CreateTween();
        if (TransitionFadeRect != null) tw.TweenProperty(TransitionFadeRect, "color:a", 1.0f, FadeDuration);
        tw.TweenCallback(Callable.From(() => LoadRegionImmediate(targetRegionId, targetSpawnName, showBanner: false)));
        if (TransitionFadeRect != null) tw.TweenProperty(TransitionFadeRect, "color:a", 0.0f, FadeDuration);
        tw.TweenCallback(Callable.From(() =>
        {
            ClearToast();
            IsTransitioning = false;
            OnAnyOverlayVisibilityChanged(false);
            ShowRegionBanner(region.DisplayName);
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
        RestoreAllRestorables(inst);

        _mapLights.Clear();
        _baseMapLightEnergies.Clear();
        CollectMapLights(inst);

        // Apply thick uncharted fog ONLY when entering Ring 2 before installing its Waystone!
        _fogTween?.Kill();
        _unchartedFogFactor = Progress.IsRegionInUnchartedFog(region.Id, Graph) ? 1.0f : 0.0f;
        ApplyEnvironmentAndUnchartedFog();

        Vector3 spawnPos = FindSpawnPosition(inst, spawnName);
        if (Player != null)
        {
            Player.GlobalPosition = spawnPos;
            Player.ResetForMapTransition();
        }
        CameraRig?.SnapToTarget();

        NetworkManager?.NotifyLocalRegionChanged(region.Id);
        OnPartySessionStateChanged();

        if (showBanner) ShowRegionBanner(region.DisplayName);
    }

    public int GetWoodCount() => Progress.Wood;
    public int GetStoneCount() => Progress.Stone;
    public int GetSlimeGelCount() => Progress.SlimeGel;
    public int GetHideCount() => Progress.Hide;
    public int GetHornShardCount() => Progress.HornShard;
    public int GetGoldCount() => Progress.Gold;
    public string GetAdventurerRankCode() => Progress.CurrentRankCode;
    public int GetAdventurerRankIndex() => Progress.CurrentRankIndex;
    public int GetContribution() => Progress.Contribution;
    public int GetShopDiscountPercent() => Progress.ShopDiscountPercent;
    public int GetQuestGoldBonusPercent() => Progress.QuestGoldBonusPercent;
    public void GrantResourceForDemo(string resourceId, int amount) => Progress.AddResource(resourceId, amount);
    public bool CraftRecipeForDemo(string recipeId)
    {
        bool ok = Progress.TryCraftRecipe(recipeId, out _);
        if (ok) SyncEquipmentAttackPower();
        return ok;
    }
    public bool AcceptQuestForDemo(string questId) => Progress.TryAcceptQuest(questId, out _);
    public bool CompleteQuestForDemo(string questId) => Progress.TryCompleteQuest(questId, out _);
    public bool DeliverOrCompleteQuestForDemo(string questId) => Progress.TryCompleteQuest(questId, out _, out _);
    public void SetHostWaystoneScopeForDemo(int scopeInt)
    {
        SessionTransport.SetWaystoneScope(Progress, (WaystoneUnlockScope)scopeInt);
        HostOverlay?.RefreshView();
    }

    // Live ENet 2P E2E / Showcase Automation Helpers (delegates directly to live ENetPartySessionTransport!)
    public bool StartENetHostForDemo(int gamePort = LanRoomBeacon.DefaultGamePort, int discoveryPort = LanRoomBeacon.DefaultDiscoveryPort, string inviteCode = "")
    {
        if (!string.IsNullOrWhiteSpace(inviteCode))
        {
            Progress.SetHostSessionMetadata(Progress.WorldName, Progress.HostPlayerName, inviteCode, Progress.SessionDefaultWaystoneScope);
        }
        return ENetTransport?.OpenENetHostRoom(Progress, gamePort, discoveryPort) ?? false;
    }

    public void JoinENetByCodeForDemo(string inviteCode, string playerName, string directIpPort = "", int discoveryPort = LanRoomBeacon.DefaultDiscoveryPort)
    {
        ENetTransport?.JoinENetRoom(inviteCode, playerName, directIpPort, discoveryPort);
    }

    public void LeaveENetSessionForDemo() => ENetTransport?.LeaveOrCloseRoom();
    public int GetActivePartyCount() => SessionTransport.ActivePlayerCount;
    public string GetPartyRoleName() => SessionTransport.Role.ToString();
    public bool IsPartyHandshakeComplete() => NetworkManager?.IsHandshakeComplete ?? false;
    public int GetVisibleRemoteAvatarCount() => NetworkManager?.GetVisibleRemoteAvatarCount() ?? 0;
    public Vector3 GetFirstRemoteAvatarPosition() => NetworkManager?.GetFirstVisibleRemoteAvatar()?.GlobalPosition ?? Vector3.Zero;
    public string GetFirstRemoteAvatarAnim() => NetworkManager?.GetFirstVisibleRemoteAvatar()?.CurrentAnimName ?? string.Empty;
    public bool GetFirstRemoteAvatarFacingRight() => NetworkManager?.GetFirstVisibleRemoteAvatar()?.IsFacingRight ?? false;
    public int GetRemoteSkillVfxCount() => NetworkManager?.SkillCastEventsReceived ?? 0;
    public int GetBossSnapshotsReceived() => NetworkManager?.BossSnapshotsReceived ?? 0;
    public int GetWaystoneRejectCount() => NetworkManager?.WaystoneRejectionsReceived ?? 0;
    public string GetLastWaystoneRejectMessage() => NetworkManager?.LastWaystoneRejectionMessage ?? string.Empty;
    public int GetBossGoldenTuskCount() => Progress.BossGoldenTusk;
    public int GetBossDefeatCountForDemo(string bossId) => Progress.GetBossDefeatCount(bossId);
    public bool IsWaystoneUnlockedForDemo(string waystoneId) => Progress.IsWaystoneUnlocked(waystoneId);
    public string GetHostInviteCodeForDemo() => Progress.HostInviteCode;
    public void SetHostPlayerNameForDemo(string name)
    {
        Progress.SetHostSessionMetadata(Progress.WorldName, name, Progress.HostInviteCode, Progress.SessionDefaultWaystoneScope);
    }

    private void OnAdventurerRankPromoted(RankPromotionResult res)
    {
        if (!res.Promoted) return;
        string detail = res.NewlyUnlockedSummaries.Count > 0
            ? res.NewlyUnlockedSummaries[^1]
            : $"상점 -{res.NewShopDiscountPercent}% · 의뢰 골드 +{res.NewQuestGoldBonusPercent}%";
        if (_promotionLabel != null && _promotionPanel != null)
        {
            _promotionLabel.Text = $"★ 모험가 등급 상승! [{res.OldRankCode}] → [{res.NewRankCode}] ({res.NewTitle})\n{detail}";
            _promotionPanel.Visible = true;
            _promotionRemaining = 4.6f;
        }
        if (Player != null && IsInstanceValid(Player))
        {
            PixelfxLibrary.SpawnOneShot(this, "combat", "holy_sunburst", Player.GlobalPosition + new Vector3(0.0f, 1.35f, 0.0f), pixelSize: 0.026f, billboard: true);
        }
        UpdateHudTexts();
    }
    public bool IsToastVisible() => _toastPanel?.Visible == true;
    public int GetBuiltStructureCount() => Progress.BuiltStructures.Count;
    public int GetLitCampfireCount() => Progress.LitCampfires.Count;
    public int GetDiscoveredLandmarkCount() => Progress.DiscoveredLandmarks.Count;
    public int GetUnlockedRouteCount() => Progress.UnlockedRoutes.Count;
    public string GetCurrentRegionId() => Progress.CurrentRegionId;
    public string GetActiveClassId() => CharacterClassCatalog.GetByIndex(ActiveClassIndex).Id;
    public bool HasRelicId(string relicId) => Progress.HasRelic(relicId);
    public bool IsRegionInUnchartedFog(string regionId) => Progress.IsRegionInUnchartedFog(regionId, Graph);

    public void ClearToast()
    {
        _toastRemaining = 0.0f;
        if (_toastPanel != null) _toastPanel.Visible = false;
        if (_toastLabel != null) _toastLabel.Text = string.Empty;
    }

    public void CancelAllPendingPopupsAndToasts()
    {
        MapTransitionEpoch++;
        ClearToast();
        _bannerTween?.Kill();
        if (_regionBannerPanel != null) _regionBannerPanel.Visible = false;
        if (SkillCaster?.VfxRoot != null && IsInstanceValid(SkillCaster.VfxRoot))
        {
            foreach (Node child in SkillCaster.VfxRoot.GetChildren())
            {
                if (child is Label3D) child.QueueFree();
            }
        }
    }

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
        NetworkManager?.NotifyLocalClassChanged(cls.Id);
    }

    private void RestoreAllRestorables(Node root)
    {
        if (root is IWorldStateRestorable restorable) restorable.BindAndRestore(this, Progress);
        foreach (Node child in root.GetChildren()) RestoreAllRestorables(child);
    }

    private void CollectMapLights(Node root)
    {
        if (root is OmniLight3D light)
        {
            _mapLights.Add(light);
            _baseMapLightEnergies.Add(light.LightEnergy);
        }
        foreach (Node child in root.GetChildren()) CollectMapLights(child);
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
        if (Player == null || IsTransitioning || SkillOverlay?.IsOpen == true || MapOverlay?.IsOpen == true
            || FacilityOverlay?.IsOpen == true || QuestOverlay?.IsOpen == true || HostOverlay?.IsOpen == true)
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

    public void ShowRegionBanner(string regionName)
    {
        if (_regionBannerPanel == null || _regionBannerLabel == null) return;
        _bannerTween?.Kill();
        _regionBannerLabel.Text = $"—  {regionName}  —";
        _regionBannerPanel.Visible = true;
        _regionBannerPanel.Modulate = new Color(1.0f, 1.0f, 1.0f, 0.0f);

        _bannerTween = CreateTween();
        _bannerTween.TweenProperty(_regionBannerPanel, "modulate:a", 1.0f, 0.22f);
        _bannerTween.TweenInterval(1.55f);
        _bannerTween.TweenProperty(_regionBannerPanel, "modulate:a", 0.0f, 0.35f);
        _bannerTween.TweenCallback(Callable.From(() => _regionBannerPanel.Visible = false));
    }

    public void ShowToast(string message, float duration = 2.4f)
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
            WorldRegionDef? reg = Graph.TryGetRegion(Progress.CurrentRegionId, out WorldRegionDef? r) ? r : null;
            string regName = reg?.DisplayName ?? Progress.CurrentRegionId;
            string ringTag = reg != null ? $"Ring {reg.RingIndex}" : "";
            string clsName = Player?.CurrentClass.DisplayName ?? "성기사";
            string timeTag = CurrentTimePreset switch
            {
                FrontierTimePreset.Daylight => "맑은 오후",
                FrontierTimePreset.GoldenAfternoon => "옥토패스 황혼",
                FrontierTimePreset.LanternNight => "등불 심야",
                _ => "황혼",
            };
            string equipTag = Progress.EquippedAttackBonus > 0 || Progress.EquippedDefenseBonus > 0
                ? $" · ATK+{Progress.EquippedAttackBonus} DEF+{Progress.EquippedDefenseBonus}"
                : "";
            string contribTag = Progress.NextRankContribution.HasValue
                ? $"{Progress.Contribution}/{Progress.NextRankContribution.Value}"
                : $"{Progress.Contribution} MAX";

            _topStatusLabel.Text =
                $"{regName} ({ringTag}) | 모험가 등급 [{Progress.CurrentRankCode}] (기여도 {contribTag}) | {Progress.Gold}G{equipTag}\n" +
                $"{clsName} | 부산물: 젤 {Progress.SlimeGel} · 가죽 {Progress.Hide} · 뿔 {Progress.HornShard} | [1~3]{timeTag} [L]등불 [H]HUD";
        }

        if (_skillBarLabel != null)
        {
            CharacterClassData activeCls = CharacterClassCatalog.GetByIndex(ActiveClassIndex);
            CompiledSkillSpec? specQ = CurrentLoadout?.ActiveQ;
            bool evolvedQ = specQ != null && (specQ.BehaviorFlags & (SkillBehaviorFlags.CrimsonVortex | SkillBehaviorFlags.CrescentProjectile)) != 0;
            string kBadge = Progress.HasUnseenSkillGrowthBadge ? "[K] 스킬 ★NEW" : "[K] 스킬";
            _skillBarLabel.Text =
                $"[J] {activeCls.HudBasicName}  [Q] {(evolvedQ ? specQ!.DisplayName : activeCls.HudSkillQName)}  [E] {activeCls.HudSkillEName}  [R] {activeCls.HudSkillRName}  |  [F] 상호작용  {kBadge}  [M] 지도  [P] 파티·저장  [T] 의뢰";
        }
    }

    private static StyleBoxFlat MakeHudStyle(Color bg, Color border)
    {
        return new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomRight = 6, CornerRadiusBottomLeft = 6,
            ContentMarginLeft = 10, ContentMarginTop = 5, ContentMarginRight = 10, ContentMarginBottom = 5,
        };
    }
}
