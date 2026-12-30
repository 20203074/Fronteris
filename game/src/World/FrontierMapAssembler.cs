#nullable enable
using System.Collections.Generic;
using Fronteris.Lookdev;
using Fronteris.Vfx;
using Godot;

namespace Fronteris.World;

public enum FrontierMapKind
{
    Ring0Capital = 0,
    Ring1EastFrontier = 1,
    Ring2NorthUncharted = 2,
}

/// <summary>
/// 100% External-Asset Sculpted HD-2D Map Assembler for the 3 Concentric Vertical-Slice Regions:
///   - Ring 0: 00_world_tree_capital.tscn (58m x 42m, World Tree + 4 Transports + Shop/Forge/Training + South Canal)
///   - Ring 1: 01_east_frontier.tscn      (54m x 36m, Coach Post -> Windmill/Waystone Hunting Grounds -> World Boundary)
///   - Ring 2: 02_north_uncharted.tscn    (54m x 38m, Cliff Cable Car Overlook -> Wild Gorge -> Dormant Waystone Altar)
/// Zero primitive box buildings, zero cone trees, zero inline .tscn materials, zero forced tutorial walls!
/// </summary>
public partial class FrontierMapAssembler : Node3D
{
    [Export] public FrontierMapKind MapKind { get; set; } = FrontierMapKind.Ring0Capital;

    private readonly List<Node3D> _spinningWindmillSails = new();
    private float _animTime;

    public override void _Ready()
    {
        switch (MapKind)
        {
            case FrontierMapKind.Ring0Capital:
                BuildRing0Capital();
                break;
            case FrontierMapKind.Ring1EastFrontier:
                BuildRing1EastFrontier();
                break;
            case FrontierMapKind.Ring2NorthUncharted:
                BuildRing2NorthUncharted();
                break;
        }
    }

    public override void _Process(double delta)
    {
        _animTime += (float)delta;
        foreach (Node3D sail in _spinningWindmillSails)
        {
            if (IsInstanceValid(sail))
            {
                sail.RotationDegrees = new Vector3(0.0f, 0.0f, -_animTime * 22.0f);
            }
        }
    }

    // =========================================================================
    // RING 0 — 중앙 대도시 (58m x 42m, CHAPTER 01 · 위험도 0 · 여행자 흔적 100%)
    // =========================================================================
    private void BuildRing0Capital()
    {
        var envRoot = new Node3D { Name = "CapitalSculptedWorld" };
        AddChild(envRoot);

        // 1. Continuous 58x42 terrain (layer 4 for clean planar canal reflections!) + South Canal Water
        DioramaAssetHelper.SpawnGlb(envRoot, "terrain_capital_58x42.glb", Vector3.Zero, 0.0f, 1.0f,
            addTrimeshCollision: true, renderLayerMask: 4, forceMaterial: "mat_frontier_ground_capital");

        Node3D? canal = DioramaAssetHelper.SpawnGlb(envRoot, "water_capital_canal.glb", new Vector3(0.0f, -0.55f, 0.0f), 0.0f, 1.0f,
            addTrimeshCollision: false, renderLayerMask: 2, forceMaterial: "mat_diorama_water", castShadow: false);
        MeshInstance3D? canalMesh = DioramaAssetHelper.FindFirstMeshInstance(canal);
        if (canalMesh != null)
        {
            envRoot.AddChild(new WaterPlanarReflector
            {
                Name = "CapitalCanalReflector",
                WaterSurfaceMesh = canalMesh,
                ShapeMode = 0,
                FlowVelocity = new Vector2(1.05f, 0.0f),
                StreamCenterX = 0.0f,
                StreamHalfWidth = 2.15f,
                StreamMeanderAmp = 0.70f,
                StreamMeanderFreq = 0.20f,
                ReflectionStrength = 0.30f,
            });
        }

        // 2. Monumental World Tree crowning the Northern Sanctuary Terrace (+1.80m)!
        DioramaAssetHelper.SpawnGlb(envRoot, "landmark_world_tree.glb", new Vector3(0.0f, 1.80f, -11.4f), 0.0f, 1.32f, addTrimeshCollision: true);
        envRoot.AddChild(new OmniLight3D
        {
            Name = "WorldTreeSanctuaryLight",
            Position = new Vector3(0.0f, 6.2f, -9.2f),
            LightColor = new Color(1.0f, 0.86f, 0.44f),
            LightEnergy = 4.2f,
            OmniRange = 16.5f,
            OmniAttenuation = 1.2f,
            ShadowEnabled = false,
        });
        SpawnGoldenMotes(envRoot, new Vector3(0.0f, 3.8f, -4.5f), new Vector3(13.0f, 3.2f, 9.0f), amount: 34);

        // 3. Sculpted Medieval Capital Architecture framing the circular World Tree Plaza
        DioramaAssetHelper.SpawnGlb(envRoot, "building_tavern_left.glb", new Vector3(-12.6f, 0.0f, -2.6f), 18.0f, 1.08f, addTrimeshCollision: true);
        DioramaAssetHelper.SpawnGlb(envRoot, "building_bakery_right.glb", new Vector3(-11.4f, 0.0f, 5.2f), 26.0f, 1.02f, addTrimeshCollision: true);
        DioramaAssetHelper.SpawnGlb(envRoot, "building_guild_center.glb", new Vector3(12.2f, 0.0f, -4.8f), -16.0f, 1.08f, addTrimeshCollision: true);
        DioramaAssetHelper.SpawnGlb(envRoot, "building_tavern_left.glb", new Vector3(14.2f, 0.0f, 5.2f), -24.0f, 1.02f, addTrimeshCollision: true);
        DioramaAssetHelper.SpawnGlb(envRoot, "building_bakery_right.glb", new Vector3(-9.2f, 1.80f, -11.6f), 16.0f, 0.96f, addTrimeshCollision: true);
        DioramaAssetHelper.SpawnGlb(envRoot, "building_bakery_right.glb", new Vector3(13.2f, 1.80f, -11.8f), -20.0f, 0.96f, addTrimeshCollision: true);

        // Fortified East City Stone Arch Gate (clear runway ahead of the Stagecoach!)
        DioramaAssetHelper.SpawnGlb(envRoot, "landmark_stone_arch_gate.glb", new Vector3(22.6f, 0.0f, 0.5f), 0.0f, 1.05f, addTrimeshCollision: false);

        // Twin Arched Stone Bridges over the South Canal flanking the Ferryboat Pier
        DioramaAssetHelper.SpawnGlb(envRoot, "bridge_arched_stone.glb", new Vector3(-6.2f, 0.0f, 11.2f), 0.0f, 1.02f, addTrimeshCollision: true);
        DioramaAssetHelper.SpawnGlb(envRoot, "bridge_arched_stone.glb", new Vector3(6.2f, 0.0f, 11.4f), 0.0f, 1.02f, addTrimeshCollision: true);

        // 4. CHAPTER 01 Natural Diegetic Facilities (West Merchant Stall + East Blacksmith Forge + Fountains)
        DioramaAssetHelper.SpawnGlb(envRoot, "prop_merchant_stall.glb", new Vector3(-7.2f, 0.0f, -0.2f), 22.0f, 1.05f, addTrimeshCollision: true);
        envRoot.AddChild(new OmniLight3D
        {
            Name = "MerchantStallLight",
            Position = new Vector3(-6.5f, 2.2f, 0.8f),
            LightColor = new Color(1.0f, 0.80f, 0.44f),
            LightEnergy = 2.4f,
            OmniRange = 7.5f,
            ShadowEnabled = false,
        });
        AddChild(new CapitalFacilityInteractable
        {
            Name = "MerchantFacilityTrigger",
            Position = new Vector3(-6.8f, 0.0f, 1.25f),
            FacilityKind = CapitalFacilityKind.MerchantShop,
            DisplayName = "여행자 상점",
        });
        // Merchant NPC standing naturally behind the stall (visual scenery; [F] opens Merchant Shop!)
        AddChild(new WorldNpcActor
        {
            Name = "CapitalMerchantNpc",
            NpcId = "town_artisan",
            DisplayName = "여행자 상인",
            HintWhenUnbuilt = "물약과 초반 장비를 갖추고 동쪽 역마차로 떠나 보세요.",
            HintWhenBuilt = "물약과 초반 장비를 갖추고 동쪽 역마차로 떠나 보세요.",
            Position = new Vector3(-7.6f, 0.0f, 0.65f),
            InteractRadius = 1.2f,
        });

        DioramaAssetHelper.SpawnGlb(envRoot, "prop_blacksmith_forge.glb", new Vector3(6.8f, 0.0f, -0.6f), -24.0f, 1.05f, addTrimeshCollision: true);
        envRoot.AddChild(new OmniLight3D
        {
            Name = "BlacksmithForgeFireLight",
            Position = new Vector3(6.1f, 1.55f, 0.1f),
            LightColor = new Color(1.0f, 0.46f, 0.14f),
            LightEnergy = 3.8f,
            OmniRange = 8.5f,
            ShadowEnabled = false,
        });
        AddChild(new CapitalFacilityInteractable
        {
            Name = "BlacksmithFacilityTrigger",
            Position = new Vector3(6.4f, 0.0f, 1.15f),
            FacilityKind = CapitalFacilityKind.BlacksmithForge,
            DisplayName = "대장간 모루",
        });
        AddChild(new WorldNpcActor
        {
            Name = "CapitalBlacksmithNpc",
            NpcId = "town_artisan",
            DisplayName = "대도시 대장장이",
            HintWhenUnbuilt = "목재·석재와 전리품으로 새 무기를 단조해 드립니다.",
            HintWhenBuilt = "목재·석재와 전리품으로 새 무기를 단조해 드립니다.",
            Position = new Vector3(7.6f, 0.0f, 0.45f),
            InteractRadius = 1.2f,
        });

        // Plaza Stone Fountains, Stone Well, Carts, Benches, Planters, Barrels & Street Lanterns
        DioramaAssetHelper.SpawnGlb(envRoot, "prop_stone_fountain.glb", new Vector3(-4.6f, 0.0f, 5.4f), 0.0f, 0.92f, addTrimeshCollision: true);
        DioramaAssetHelper.SpawnGlb(envRoot, "prop_stone_well.glb", new Vector3(-9.6f, 0.0f, 2.2f), 15.0f, 0.96f, addTrimeshCollision: true);
        DioramaAssetHelper.SpawnGlb(envRoot, "prop_wooden_cart.glb", new Vector3(11.4f, 0.0f, 2.8f), 145.0f, 1.0f, addTrimeshCollision: true);
        DioramaAssetHelper.SpawnGlb(envRoot, "prop_barrel_crate_cluster.glb", new Vector3(9.4f, 0.0f, -2.6f), -18.0f, 1.0f);
        DioramaAssetHelper.SpawnGlb(envRoot, "prop_barrel_crate_cluster.glb", new Vector3(-9.6f, 0.0f, -4.4f), 20.0f, 1.0f);
        DioramaAssetHelper.SpawnGlb(envRoot, "prop_wooden_bench.glb", new Vector3(-3.6f, 0.0f, -4.2f), 12.0f, 1.0f);
        DioramaAssetHelper.SpawnGlb(envRoot, "prop_wooden_bench.glb", new Vector3(3.6f, 0.0f, -4.2f), -12.0f, 1.0f);

        Vector3[] planterSpots =
        {
            new(-4.2f, 0.0f, -1.8f), new(4.2f, 0.0f, -1.8f),
            new(-3.2f, 1.80f, -7.8f), new(3.2f, 1.80f, -7.8f),
            new(-2.2f, 0.0f, 8.2f), new(2.2f, 0.0f, 8.2f),
        };
        foreach (Vector3 ps in planterSpots) DioramaAssetHelper.SpawnGlb(envRoot, "prop_flower_planter.glb", ps, 0.0f, 0.95f);

        (Vector3 pos, float yaw)[] lanterns =
        {
            (new Vector3(-3.8f, 0.0f,  2.6f),   0.0f),
            (new Vector3( 3.8f, 0.0f,  2.6f), 180.0f),
            (new Vector3(-4.4f, 0.0f, -4.4f),   0.0f),
            (new Vector3( 4.4f, 0.0f, -4.4f), 180.0f),
            (new Vector3(11.8f, 0.0f, -1.2f), 180.0f),
            (new Vector3(-11.8f, 0.0f, -1.2f),  0.0f),
            (new Vector3(-4.2f, 1.80f, -8.8f),  0.0f),
            (new Vector3( 4.6f, 1.80f, -8.8f), 180.0f),
            (new Vector3( 6.8f, 2.10f, -11.4f), 180.0f),
            (new Vector3(-2.6f, 0.0f,  8.6f),   0.0f),
            (new Vector3( 2.6f, 0.0f,  8.6f), 180.0f),
        };
        foreach (var l in lanterns) SpawnLanternWithLight(envRoot, l.pos, l.yaw, 2.1f);

        // 5. Lush 3D Sculpted Trees (with layered Pixel Leaf-Cluster Cards!) & Northern Cliff Backdrop
        (string glb, Vector3 pos, float yaw, float scl)[] trees =
        {
            ("tree_broadleaf_sculpted.glb", new Vector3(-16.5f, 0.0f, -6.5f),  24.0f, 1.15f),
            ("tree_autumn_sculpted.glb",    new Vector3(-15.8f, 0.0f,  7.6f), -32.0f, 1.08f),
            ("tree_broadleaf_sculpted.glb", new Vector3( 16.8f, 0.0f, -7.2f),  48.0f, 1.14f),
            ("tree_autumn_sculpted.glb",    new Vector3( 13.8f, 0.0f, 12.6f), -18.0f, 1.06f),
            ("tree_broadleaf_sculpted.glb", new Vector3( -9.4f, 0.0f, -2.4f),  36.0f, 0.96f),
            ("tree_broadleaf_sculpted.glb", new Vector3(-13.8f, 1.80f, -12.4f), 72.0f, 1.16f),
            ("tree_autumn_sculpted.glb",    new Vector3( -5.6f, 1.80f, -14.2f), 15.0f, 1.12f),
            ("tree_broadleaf_sculpted.glb", new Vector3(  5.2f, 1.80f, -14.5f), -42.0f, 1.10f),
            ("tree_autumn_sculpted.glb",    new Vector3( 16.8f, 1.80f, -12.8f), 85.0f, 1.12f),
            ("tree_broadleaf_sculpted.glb", new Vector3(-11.4f, 0.0f, 14.8f),  30.0f, 1.02f),
            ("tree_autumn_sculpted.glb",    new Vector3( 11.6f, 0.0f, 14.8f), -50.0f, 1.02f),
            ("tree_broadleaf_sculpted.glb", new Vector3(-21.2f, 0.2f, -2.8f),  62.0f, 1.18f),
            ("tree_broadleaf_sculpted.glb", new Vector3(-21.0f, 0.2f,  4.4f), -28.0f, 1.12f),
        };
        foreach (var t in trees) DioramaAssetHelper.SpawnGlb(envRoot, t.glb, t.pos, t.yaw, t.scl);

        DioramaAssetHelper.SpawnGlb(envRoot, "cliff_backdrop_cluster.glb", new Vector3(-12.5f, 1.80f, -16.8f), 10.0f, 1.45f);
        DioramaAssetHelper.SpawnGlb(envRoot, "cliff_backdrop_cluster.glb", new Vector3(0.0f, 2.0f, -17.5f), -4.0f, 1.55f);
        DioramaAssetHelper.SpawnGlb(envRoot, "cliff_backdrop_cluster.glb", new Vector3(13.5f, 1.80f, -16.8f), -14.0f, 1.45f);

        Vector3[] bushes =
        {
            new(-8.6f, 0.0f, 7.6f), new(9.8f, 0.0f, 8.2f), new(-5.4f, 1.80f, -9.8f), new(5.4f, 1.80f, -9.8f),
            new(-14.6f, 0.0f, 2.4f), new(15.2f, 0.0f, -2.2f),
        };
        foreach (Vector3 b in bushes) DioramaAssetHelper.SpawnGlb(envRoot, "bush_cluster_sculpted.glb", b, 18.0f, 0.88f);

        // 6. Central Blue Waystone + 4 Cardinal Rideable Transports!
        AddChild(new WaystoneNode
        {
            Name = "CapitalCentralWaystone",
            Position = new Vector3(0.0f, 0.0f, -2.2f),
            WaystoneId = WorldGraphData.WaystoneCapital,
            RegionId = WorldGraphData.RegionCapital,
            DisplayName = "중앙 대도시 세계수 전이석",
            StartsDormant = false,
            OpensAtlasInsteadOfDirectReturn = true,
        });

        // EAST: Stagecoach -> East Frontier (drives right through East City Stone Arch Gate!)
        AddChild(new MapTransportStation
        {
            Name = "EastStagecoachStation",
            Position = new Vector3(16.4f, 0.0f, 0.5f),
            TransportMode = MapTransportMode.Stagecoach,
            StationId = "capital_east_stagecoach",
            DisplayName = "가로등 역마차 — 동부 개척지행",
            TargetRegionId = WorldGraphData.RegionEastFrontier,
            TargetSpawnName = "FromStagecoach",
            IsPlayableRoute = true,
            DepartureDelta = new Vector3(10.8f, 0.0f, 0.0f),
            VehicleYawDegrees = 0.0f,
            TravelSeconds = 1.95f,
            InteractRadius = 3.6f,
        });

        // NORTH: Cliff Cable Car -> North Uncharted Canyon!
        AddChild(new MapTransportStation
        {
            Name = "NorthCableCarStation",
            Position = new Vector3(8.2f, 2.25f, -13.4f),
            TransportMode = MapTransportMode.CableCar,
            StationId = "capital_north_cablecar",
            DisplayName = "절벽 케이블카 — 북부 미개척 협곡행",
            TargetRegionId = WorldGraphData.RegionNorthUncharted,
            TargetSpawnName = "FromCableCar",
            IsPlayableRoute = true,
            DepartureDelta = new Vector3(0.0f, 0.6f, -11.5f),
            CableRopeDirection = new Vector3(0.0f, 0.0f, -1.0f),
            CableRopeLength = 26.0f,
            TravelSeconds = 2.05f,
            InteractRadius = 3.6f,
        });

        // SOUTH: Lantern Ferryboat (living canal harbor scenery + future South Frontier route!)
        AddChild(new MapTransportStation
        {
            Name = "SouthFerryboatStation",
            Position = new Vector3(0.0f, -0.45f, 11.4f),
            TransportMode = MapTransportMode.Ferryboat,
            StationId = "capital_south_ferryboat",
            DisplayName = "등불 나룻배 — 남부 개척지 선착장",
            TargetRegionId = WorldGraphData.RegionSouthFrontier,
            IsPlayableRoute = false,
            FutureRouteNotice = "등불 나룻배 — 남부 개척지 항로 개척 준비 중입니다.",
            VehicleLocalOffset = new Vector3(0.0f, 0.05f, 0.4f),
            InteractRadius = 3.6f,
        });

        // WEST: Ancient Floating Rune Lift (living west forest gate landmark + future West Frontier route!)
        AddChild(new MapTransportStation
        {
            Name = "WestRuneLiftStation",
            Position = new Vector3(-16.8f, 0.0f, 0.5f),
            TransportMode = MapTransportMode.RuneLift,
            StationId = "capital_west_runelift",
            DisplayName = "고대 부유석 승강기 — 서부 개척지 방면",
            TargetRegionId = WorldGraphData.RegionWestFrontier,
            IsPlayableRoute = false,
            FutureRouteNotice = "고대 부유석 승강기 — 서부 개척지 노선 준비 중입니다.",
            VehicleLocalOffset = new Vector3(0.0f, 0.35f, 0.0f),
            InteractRadius = 3.6f,
        });

        // 7. Southeast Training Grounds (3 Dummies + 2 HubBuildSlots for natural combat & construction!)
        Vector3[] dummySpots = { new(7.8f, 0.0f, 4.8f), new(9.8f, 0.0f, 5.4f), new(8.4f, 0.0f, 6.8f) };
        for (int i = 0; i < dummySpots.Length; i++)
        {
            AddChild(new SkillTargetDummy { Name = $"CapitalTrainingDummy_{i + 1}", Position = dummySpots[i] });
        }

        AddChild(new HubBuildSlot
        {
            Name = "CapitalBuildSlot_Training",
            Position = new Vector3(5.4f, 0.0f, 6.4f),
            SlotId = "capital_training_rack",
            DisplayName = "훈련장 무기 거치대",
            WoodCost = 2,
            StoneCost = 0,
            BuiltPrefabPath = "res://scenes/world/props/hub_training_rack.tscn",
        });
        AddChild(new HubBuildSlot
        {
            Name = "CapitalBuildSlot_Lantern",
            Position = new Vector3(-1.4f, 0.0f, 6.4f),
            SlotId = "capital_plaza_lantern",
            DisplayName = "광장 기념 등불대",
            WoodCost = 0,
            StoneCost = 2,
            BuiltPrefabPath = "res://scenes/world/props/hub_plaza_lantern.tscn",
        });
    }

    // =========================================================================
    // RING 1 — 동부 개척지 (54m x 36m, CHAPTER 02~03 · 위험도 Lv.2 · 흔적 65% -> 25%)
    // =========================================================================
    private void BuildRing1EastFrontier()
    {
        var envRoot = new Node3D { Name = "EastFrontierSculptedWorld" };
        AddChild(envRoot);

        // 1. 54x36 Rolling Meadow Terrain + Winding North-South Stream with Planar Reflection
        DioramaAssetHelper.SpawnGlb(envRoot, "terrain_east_frontier_54x36.glb", Vector3.Zero, 0.0f, 1.0f,
            addTrimeshCollision: true, renderLayerMask: 4, forceMaterial: "mat_frontier_ground_east");

        Node3D? stream = DioramaAssetHelper.SpawnGlb(envRoot, "water_east_stream.glb", new Vector3(0.0f, -0.50f, 0.0f), 0.0f, 1.0f,
            addTrimeshCollision: false, renderLayerMask: 2, forceMaterial: "mat_diorama_water", castShadow: false);
        MeshInstance3D? streamMesh = DioramaAssetHelper.FindFirstMeshInstance(stream);
        if (streamMesh != null)
        {
            envRoot.AddChild(new WaterPlanarReflector
            {
                Name = "EastStreamReflector",
                WaterSurfaceMesh = streamMesh,
                ShapeMode = 0,
                FlowVelocity = new Vector2(0.0f, 1.15f),
                StreamCenterX = -2.5f,
                StreamHalfWidth = 1.85f,
                StreamMeanderAmp = 1.40f,
                StreamMeanderFreq = 0.24f,
                ReflectionStrength = 0.28f,
            });
        }

        // 2. WEST COACH POST (Traveler Trace 65% — Stagecoach, Tent Camp, Campfire, Lanterns, Cart)
        AddChild(new MapTransportStation
        {
            Name = "EastReturnStagecoachStation",
            Position = new Vector3(-17.6f, 0.0f, 0.6f),
            TransportMode = MapTransportMode.Stagecoach,
            StationId = "east_return_stagecoach",
            DisplayName = "가로등 역마차 — 중앙 대도시 귀환",
            TargetRegionId = WorldGraphData.RegionCapital,
            TargetSpawnName = "FromStagecoach",
            IsPlayableRoute = true,
            DepartureDelta = new Vector3(-9.5f, 0.0f, 0.0f),
            VehicleYawDegrees = 180.0f,
            TravelSeconds = 1.85f,
            InteractRadius = 3.6f,
        });

        DioramaAssetHelper.SpawnGlb(envRoot, "prop_traveler_tent.glb", new Vector3(-13.8f, 0.0f, -3.6f), 24.0f, 1.08f, addTrimeshCollision: true);
        DioramaAssetHelper.SpawnGlb(envRoot, "prop_traveler_tent.glb", new Vector3(-16.2f, 0.0f, -4.8f), -18.0f, 0.96f, addTrimeshCollision: true);
        DioramaAssetHelper.SpawnGlb(envRoot, "prop_wooden_cart.glb", new Vector3(-14.6f, 0.0f, 4.2f), 28.0f, 1.0f, addTrimeshCollision: true);
        DioramaAssetHelper.SpawnGlb(envRoot, "prop_barrel_crate_cluster.glb", new Vector3(-12.2f, 0.0f, -4.4f), 14.0f, 1.0f);
        DioramaAssetHelper.SpawnGlb(envRoot, "prop_village_signpost.glb", new Vector3(-8.4f, 0.0f, -1.8f), 12.0f, 1.05f);
        SpawnLanternWithLight(envRoot, new Vector3(-15.2f, 0.0f, -1.2f), 0.0f, 2.2f);
        SpawnLanternWithLight(envRoot, new Vector3(-9.2f, 0.0f, 2.4f), 180.0f, 2.1f);
        SpawnLanternWithLight(envRoot, new Vector3(-5.8f, 0.0f, -1.6f), 0.0f, 1.8f);

        AddChild(new CampfireAnchor { Name = "EastCoachCampfire", CampfireId = "east_coach_campfire", Position = new Vector3(-11.6f, 0.0f, -1.8f) });

        // 3. CENTRAL HUNTING GROUNDS (Wooden Bridge, Spinning Windmill, Existing Blue Waystone, Monsters, Harvestables)
        DioramaAssetHelper.SpawnGlb(envRoot, "prop_wooden_bridge.glb", new Vector3(-2.4f, 0.0f, 0.6f), 0.0f, 1.02f, addTrimeshCollision: true);

        // Spinning Medieval Windmill overlooking the central pasture
        DioramaAssetHelper.SpawnGlb(envRoot, "landmark_windmill.glb", new Vector3(1.6f, 0.05f, -8.2f), 12.0f, 1.12f, addTrimeshCollision: true);
        Node3D? sails = DioramaAssetHelper.SpawnGlb(envRoot, "prop_windmill_sails.glb", new Vector3(1.98f, 5.22f, -6.12f), 12.0f, 1.12f);
        if (sails != null) _spinningWindmillSails.Add(sails);

        // Existing Active Blue Waystone set up by earlier travelers!
        AddChild(new WaystoneNode
        {
            Name = "EastFrontierWaystone",
            Position = new Vector3(4.0f, 0.0f, -3.5f),
            WaystoneId = WorldGraphData.WaystoneEastFrontier,
            RegionId = WorldGraphData.RegionEastFrontier,
            DisplayName = "동부 개척지 파란 전이석",
            StartsDormant = false,
            OpensAtlasInsteadOfDirectReturn = false,
            ReturnTargetRegionId = WorldGraphData.RegionCapital,
            ReturnTargetSpawnName = "FromWaystone",
        });

        // Harvestable wood & stone nodes for Blacksmith crafting
        AddChild(new HarvestableNode { Name = "EastWood_01", NodeId = "east_wood_01", ResourceId = WorldProgressState.ResourceWood, YieldAmount = 2, Position = new Vector3(-6.8f, 0.0f, 4.6f) });
        AddChild(new HarvestableNode { Name = "EastWood_02", NodeId = "east_wood_02", ResourceId = WorldProgressState.ResourceWood, YieldAmount = 2, Position = new Vector3(0.8f, 0.0f, 6.2f) });
        AddChild(new HarvestableNode { Name = "EastStone_01", NodeId = "east_stone_01", ResourceId = WorldProgressState.ResourceStone, YieldAmount = 2, Position = new Vector3(6.8f, 0.0f, -6.2f) });

        // Field Monsters (Visual Stagger CC + Materials + Gold + EXP drops!)
        AddChild(new FieldMonsterUnit
        {
            Name = "EastSlime_01",
            MonsterId = "plains_slime",
            DisplayName = "들판 슬라임",
            MaxHp = 320,
            DropResourceId = WorldProgressState.ResourceSlimeGel,
            DropResourceLabel = "슬라임 젤",
            DropAmount = 2,
            GoldReward = 35,
            ExpReward = 60,
            Position = new Vector3(2.4f, 0.15f, 2.8f),
        });
        AddChild(new FieldMonsterUnit
        {
            Name = "EastSlime_02",
            MonsterId = "plains_slime",
            DisplayName = "들판 슬라임",
            MaxHp = 160,
            DropResourceId = WorldProgressState.ResourceSlimeGel,
            DropResourceLabel = "슬라임 젤",
            DropAmount = 2,
            GoldReward = 35,
            ExpReward = 60,
            Position = new Vector3(8.4f, 0.15f, -1.2f),
        });
        AddChild(new FieldMonsterUnit
        {
            Name = "EastBoar_01",
            MonsterId = "forest_boar",
            DisplayName = "숲 멧돼지",
            MaxHp = 210,
            DropResourceId = WorldProgressState.ResourceHide,
            DropResourceLabel = "가죽",
            DropAmount = 2,
            GoldReward = 48,
            ExpReward = 75,
            PlaceholderColor = new Color(0.58f, 0.36f, 0.24f),
            Position = new Vector3(10.2f, 0.15f, 3.8f),
        });

        // 4. EAST EDGE — '세계의 경계' (CHAPTER 03 Diegetic Discovery: Broken Signpost + Ruined Camp + Ancient Boundary Stele!)
        DioramaAssetHelper.SpawnGlb(envRoot, "prop_broken_signpost.glb", new Vector3(14.4f, 0.10f, 1.8f), -16.0f, 1.10f);
        DioramaAssetHelper.SpawnGlb(envRoot, "prop_ruined_camp.glb", new Vector3(15.8f, 0.15f, -2.8f), 28.0f, 1.05f);
        DioramaAssetHelper.SpawnGlb(envRoot, "prop_frontier_boundary_stele.glb", new Vector3(17.6f, 0.25f, 0.3f), -12.0f, 1.18f, addTrimeshCollision: true);
        envRoot.AddChild(new OmniLight3D
        {
            Name = "BoundarySteleGlow",
            Position = new Vector3(17.1f, 2.0f, 0.5f),
            LightColor = new Color(0.52f, 0.80f, 1.0f),
            LightEnergy = 1.9f,
            OmniRange = 7.2f,
            ShadowEnabled = false,
        });
        AddChild(new CapitalFacilityInteractable
        {
            Name = "WorldBoundarySteleTrigger",
            Position = new Vector3(17.2f, 0.25f, 0.6f),
            FacilityKind = CapitalFacilityKind.BoundaryStele,
            DisplayName = "세계의 경계 석비",
            LandmarkId = "east_world_boundary_stele",
            DiegeticNote = "여기서부터는 지도 밖. 전이석이 있어야 돌아올 수 있다.",
            InteractRadius = 3.2f,
        });

        // 5. Lush 3D Trees, Bushes & Eastern Frontier Boundary Cliffs
        (string glb, Vector3 pos, float yaw, float scl)[] trees =
        {
            ("tree_broadleaf_sculpted.glb", new Vector3(-19.5f, 0.1f, -8.5f),  20.0f, 1.15f),
            ("tree_autumn_sculpted.glb",    new Vector3(-10.5f, 0.1f, -9.2f), -35.0f, 1.12f),
            ("tree_broadleaf_sculpted.glb", new Vector3( -5.2f, 0.1f, -9.6f),  55.0f, 1.16f),
            ("tree_autumn_sculpted.glb",    new Vector3(  8.8f, 0.1f, -9.8f), -22.0f, 1.10f),
            ("tree_broadleaf_sculpted.glb", new Vector3( 14.8f, 0.2f, -8.6f),  40.0f, 1.14f),
            ("tree_broadleaf_sculpted.glb", new Vector3(-17.8f, 0.1f,  8.6f),  15.0f, 1.08f),
            ("tree_autumn_sculpted.glb",    new Vector3( -9.4f, 0.1f,  8.8f), -48.0f, 1.06f),
            ("tree_broadleaf_sculpted.glb", new Vector3( 10.2f, 0.1f, 11.4f),  75.0f, 1.08f),
            ("tree_autumn_sculpted.glb",    new Vector3( 14.2f, 0.2f, 10.8f), -12.0f, 1.10f),
        };
        foreach (var t in trees) DioramaAssetHelper.SpawnGlb(envRoot, t.glb, t.pos, t.yaw, t.scl);

        DioramaAssetHelper.SpawnGlb(envRoot, "cliff_backdrop_cluster.glb", new Vector3(22.4f, 0.8f, -5.8f), -78.0f, 1.42f);
        DioramaAssetHelper.SpawnGlb(envRoot, "cliff_backdrop_cluster.glb", new Vector3(23.0f, 1.0f,  1.2f), -90.0f, 1.50f);
        DioramaAssetHelper.SpawnGlb(envRoot, "cliff_backdrop_cluster.glb", new Vector3(22.2f, 0.8f,  7.4f), -102.0f, 1.38f);
        DioramaAssetHelper.SpawnGlb(envRoot, "cliff_backdrop_cluster.glb", new Vector3( -7.2f, 0.6f, -14.2f), 8.0f, 1.35f);
        DioramaAssetHelper.SpawnGlb(envRoot, "cliff_backdrop_cluster.glb", new Vector3(  9.4f, 0.6f, -14.4f), -12.0f, 1.35f);

        Vector3[] rocks = { new(-4.6f, -0.35f, 4.2f), new(-0.8f, -0.35f, -4.4f), new(15.2f, 0.15f, 4.4f), new(18.6f, 0.45f, -4.6f) };
        foreach (Vector3 r in rocks) DioramaAssetHelper.SpawnGlb(envRoot, "cliff_rock_outcrop.glb", r, 24.0f, 0.72f);

        SpawnGoldenMotes(envRoot, new Vector3(0.0f, 2.4f, 0.0f), new Vector3(20.0f, 2.0f, 10.0f), amount: 26);
    }

    // =========================================================================
    // RING 2 — 북부 미개척 협곡 (54m x 38m, CHAPTER 04~05 · 위험도 Lv.5+ · 흔적 20% -> 0%)
    // =========================================================================
    private void BuildRing2NorthUncharted()
    {
        var envRoot = new Node3D { Name = "NorthUnchartedSculptedWorld" };
        AddChild(envRoot);

        // 1. Dramatic Deep Canyon Terrain (South +2.4m Overlook -> Gorge Floor y=0 -> North +2.6m Ancient Altar Dais)
        DioramaAssetHelper.SpawnGlb(envRoot, "terrain_north_uncharted_54x38.glb", Vector3.Zero, 0.0f, 1.0f,
            addTrimeshCollision: true, renderLayerMask: 4, forceMaterial: "mat_frontier_ground_north");

        // 2. SOUTH CLIFF OVERLOOK (+2.40m) — Cliff Cable Car Station returning to Capital + Last Fading Traveler Ruins (20%)
        AddChild(new MapTransportStation
        {
            Name = "NorthReturnCableCarStation",
            Position = new Vector3(0.0f, 2.40f, 12.6f),
            TransportMode = MapTransportMode.CableCar,
            StationId = "north_return_cablecar",
            DisplayName = "절벽 케이블카 — 중앙 대도시 귀환",
            TargetRegionId = WorldGraphData.RegionCapital,
            TargetSpawnName = "FromCableCar",
            IsPlayableRoute = true,
            DepartureDelta = new Vector3(0.0f, 0.4f, 11.2f),
            CableRopeDirection = new Vector3(0.0f, 0.0f, 1.0f),
            CableRopeLength = 26.0f,
            TravelSeconds = 2.05f,
            InteractRadius = 3.6f,
        });

        // Last fading expedition remnants right at canyon entry (ONLY here — ZERO lanterns/roads/signs further north!)
        DioramaAssetHelper.SpawnGlb(envRoot, "prop_ruined_camp.glb", new Vector3(-3.8f, 1.92f, 7.6f), 32.0f, 1.04f);
        DioramaAssetHelper.SpawnGlb(envRoot, "prop_broken_signpost.glb", new Vector3(3.4f, 1.52f, 6.8f), -24.0f, 1.08f);

        // 3. CENTRAL PURE UNCHARTED GORGE (Traveler Trace 0% — Ancient Ruined Arch, Crags, Elite Monsters)
        DioramaAssetHelper.SpawnGlb(envRoot, "landmark_ruined_arch.glb", new Vector3(0.0f, 0.0f, -3.4f), 4.0f, 1.28f, addTrimeshCollision: false);

        AddChild(new FieldMonsterUnit
        {
            Name = "NorthEliteBoar",
            MonsterId = "forest_boar",
            DisplayName = "미개척 뿔멧돼지",
            MaxHp = 270,
            PixelSizeOverride = 0.0145f,
            DropResourceId = WorldProgressState.ResourceHide,
            DropResourceLabel = "가죽",
            DropAmount = 2,
            GoldReward = 68,
            ExpReward = 95,
            PlaceholderColor = new Color(0.52f, 0.28f, 0.22f),
            Position = new Vector3(-2.4f, 0.15f, 0.8f),
        });
        AddChild(new FieldMonsterUnit
        {
            Name = "NorthEliteSlime",
            MonsterId = "plains_slime",
            DisplayName = "고대 이끼 정예 슬라임",
            MaxHp = 240,
            PixelSizeOverride = 0.0142f,
            DropResourceId = WorldProgressState.ResourceSlimeGel,
            DropResourceLabel = "슬라임 젤",
            DropAmount = 2,
            GoldReward = 58,
            ExpReward = 85,
            PlaceholderColor = new Color(0.24f, 0.66f, 0.62f),
            Position = new Vector3(2.8f, 0.15f, -5.8f),
        });

        // 4. NORTHERNMOST HIGH SANCTUARY DAIS (+2.60m) — Unactivated Ancient Waystone Altar (CHAPTER 04 Climax!)
        AddChild(new WaystoneNode
        {
            Name = "NorthUnchartedWaystoneAltar",
            Position = new Vector3(0.0f, 2.60f, -13.2f),
            WaystoneId = WorldGraphData.WaystoneNorthUncharted,
            RegionId = WorldGraphData.RegionNorthUncharted,
            DisplayName = "북부 미개척 협곡 전이석",
            StartsDormant = true,
            OpensAtlasInsteadOfDirectReturn = false,
            ReturnTargetRegionId = WorldGraphData.RegionCapital,
            ReturnTargetSpawnName = "FromWaystone",
            InteractRadius = 3.4f,
        });

        // Flanking ancient broken pillars around the northern altar dais
        DioramaAssetHelper.SpawnGlb(envRoot, "prop_rune_shrine.glb", new Vector3(-4.2f, 2.60f, -13.6f), 25.0f, 0.88f);
        DioramaAssetHelper.SpawnGlb(envRoot, "prop_rune_shrine.glb", new Vector3(4.2f, 2.60f, -13.6f), -25.0f, 0.88f);

        // 5. Towering Uncharted Canyon Cliff Walls, Crags & Wind-Swept Wild Trees
        (Vector3 pos, float yaw, float scl)[] cliffs =
        {
            (new Vector3(-13.8f, 1.4f,  7.2f),  78.0f, 1.50f),
            (new Vector3( 13.8f, 1.4f,  7.2f), -78.0f, 1.50f),
            (new Vector3(-12.6f, 0.8f,  0.2f),  86.0f, 1.55f),
            (new Vector3( 12.6f, 0.8f, -0.4f), -84.0f, 1.55f),
            (new Vector3(-12.8f, 1.2f, -7.8f),  72.0f, 1.55f),
            (new Vector3( 12.8f, 1.2f, -7.8f), -72.0f, 1.55f),
            (new Vector3( -7.8f, 2.8f, -16.8f), 16.0f, 1.55f),
            (new Vector3(  0.0f, 3.0f, -17.8f), -4.0f, 1.65f),
            (new Vector3(  8.2f, 2.8f, -16.8f), -18.0f, 1.55f),
        };
        foreach (var c in cliffs) DioramaAssetHelper.SpawnGlb(envRoot, "cliff_backdrop_cluster.glb", c.pos, c.yaw, c.scl);

        (Vector3 pos, float yaw, float scl)[] rocks =
        {
            (new Vector3(-5.8f, 0.1f,  2.2f),  24.0f, 0.95f),
            (new Vector3( 5.6f, 0.1f, -1.2f), -42.0f, 0.90f),
            (new Vector3(-6.2f, 0.2f, -6.4f),  60.0f, 1.05f),
            (new Vector3( 6.4f, 0.2f, -8.2f), -18.0f, 0.92f),
            (new Vector3(-5.4f, 2.5f, -11.4f), 45.0f, 0.85f),
            (new Vector3( 5.4f, 2.5f, -11.4f), -45.0f, 0.85f),
        };
        foreach (var r in rocks) DioramaAssetHelper.SpawnGlb(envRoot, "cliff_rock_outcrop.glb", r.pos, r.yaw, r.scl);

        (string glb, Vector3 pos, float yaw, float scl)[] wildTrees =
        {
            ("tree_broadleaf_sculpted.glb", new Vector3(-8.4f, 0.4f,  3.2f),  18.0f, 1.15f),
            ("tree_broadleaf_sculpted.glb", new Vector3( 8.6f, 0.4f,  2.4f), -36.0f, 1.12f),
            ("tree_autumn_sculpted.glb",    new Vector3(-8.8f, 0.5f, -4.6f),  64.0f, 1.10f),
            ("tree_broadleaf_sculpted.glb", new Vector3( 8.8f, 0.5f, -5.2f), -52.0f, 1.18f),
            ("tree_broadleaf_sculpted.glb", new Vector3(-7.4f, 2.6f, -14.2f), 28.0f, 1.12f),
            ("tree_autumn_sculpted.glb",    new Vector3( 7.6f, 2.6f, -14.2f), -22.0f, 1.12f),
        };
        foreach (var t in wildTrees) DioramaAssetHelper.SpawnGlb(envRoot, t.glb, t.pos, t.yaw, t.scl);
    }

    private static void SpawnLanternWithLight(Node parent, Vector3 pos, float yawDeg, float energy)
    {
        DioramaAssetHelper.SpawnGlb(parent, "prop_street_lantern.glb", pos, yawDeg, 1.0f);
        float rad = Mathf.DegToRad(yawDeg);
        Vector3 arm = new Vector3(0.54f, 2.04f, 0.0f).Rotated(Vector3.Up, rad);
        parent.AddChild(new OmniLight3D
        {
            Position = pos + arm,
            LightColor = new Color(1.0f, 0.74f, 0.36f),
            LightEnergy = energy,
            OmniRange = 7.4f,
            OmniAttenuation = 1.32f,
            ShadowEnabled = false,
        });
    }

    private static void SpawnGoldenMotes(Node parent, Vector3 center, Vector3 extents, int amount)
    {
        Texture2D? tex = ResourceLoader.Load<Texture2D>("res://assets/vfx/env/pixel_mote.png");
        if (tex == null) return;
        var mat = new StandardMaterial3D
        {
            AlbedoTexture = tex,
            AlbedoColor = new Color(1.0f, 0.90f, 0.58f, 0.54f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
        };
        var proc = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = extents,
            Gravity = new Vector3(0.05f, 0.03f, 0.0f),
            InitialVelocityMin = 0.04f,
            InitialVelocityMax = 0.14f,
            ScaleMin = 0.48f,
            ScaleMax = 0.92f,
            Color = new Color(1.0f, 0.92f, 0.64f, 0.52f),
        };
        parent.AddChild(new GpuParticles3D
        {
            Name = "GoldenSunbeamMotes",
            Position = center,
            Amount = amount,
            Lifetime = 5.4,
            Preprocess = 3.0,
            ProcessMaterial = proc,
            DrawPass1 = new QuadMesh { Size = new Vector2(0.09f, 0.09f), Material = mat },
        });
    }
}
