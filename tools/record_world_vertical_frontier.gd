extends SceneTree

# Fronteris Concentric 3-Ring Vertical Slice (CHAPTER 01..05) Verifier & 30fps Showcase Recorder.
# Modes (pass via user args after `--`):
#   --stills-only : Measure unconstrained RTX 3060 Forward+ FPS on all 3 large maps + capture raw still panels for V1..V6.
#   --record-only : Run with --fixed-fps 30 to capture ~26s (780f) CHAPTER 01->04 showcase frames into recordings/tmp_frames/.

const OUT_ROOT := "d:/Fronteris/captures/world_vertical_frontier"
const STILLS_DIR := "d:/Fronteris/captures/world_vertical_frontier/stills"
const RAW_DIR := "d:/Fronteris/captures/world_vertical_frontier/stills/_raw_panels"
const FRAMES_DIR := "d:/Fronteris/captures/world_vertical_frontier/recordings/tmp_frames"

var mode_stills := true
var mode_record := true
var rec_frame_idx := 0

func _init() -> void:
	var uargs := OS.get_cmdline_user_args()
	if uargs.has("--stills-only"):
		mode_stills = true
		mode_record = false
	elif uargs.has("--record-only"):
		mode_stills = false
		mode_record = true
	DirAccess.make_dir_recursive_absolute(STILLS_DIR)
	if mode_stills:
		DirAccess.make_dir_recursive_absolute(RAW_DIR)
	if mode_record:
		DirAccess.make_dir_recursive_absolute(FRAMES_DIR)
	call_deferred("_run")

func _wait_frames(n: int) -> void:
	for _i in range(n):
		await process_frame

func _press_key(keycode: Key, pressed: bool) -> void:
	var ev := InputEventKey.new()
	ev.keycode = keycode
	ev.physical_keycode = keycode
	ev.pressed = pressed
	ev.echo = false
	Input.parse_input_event(ev)

func _tap_key(keycode: Key) -> void:
	_press_key(keycode, true)
	await process_frame
	_press_key(keycode, false)

func _grab_viewport() -> Image:
	await RenderingServer.frame_post_draw
	return root.get_texture().get_image()

func _save_png(full_path: String) -> void:
	var img := await _grab_viewport()
	img.save_png(full_path)
	print("[FRONTIER-STILL] ", full_path, " (", img.get_width(), "x", img.get_height(), ")")

func _record_frames(count: int) -> void:
	for _i in range(count):
		await process_frame
		await RenderingServer.frame_post_draw
		var img := root.get_texture().get_image()
		img.save_png(FRAMES_DIR + ("/frame_%05d.png" % rec_frame_idx))
		rec_frame_idx += 1

func _record_until_transition_done(mgr: Node, max_frames: int = 165) -> void:
	for i in range(max_frames):
		await process_frame
		await RenderingServer.frame_post_draw
		var img := root.get_texture().get_image()
		img.save_png(FRAMES_DIR + ("/frame_%05d.png" % rec_frame_idx))
		rec_frame_idx += 1
		if i >= 12 and not bool(mgr.get("IsTransitioning")):
			break

func _measure_fps(label: String, frames: int = 90) -> Dictionary:
	await _wait_frames(20)
	var ms_list: Array[float] = []
	var prev := Time.get_ticks_usec()
	for _i in range(frames):
		await process_frame
		var now := Time.get_ticks_usec()
		ms_list.append(float(now - prev) / 1000.0)
		prev = now
	ms_list.sort()
	var sum := 0.0
	for v in ms_list:
		sum += v
	var avg_ms := sum / float(ms_list.size())
	var avg_fps := 1000.0 / maxf(0.001, avg_ms)
	var p95_ms := ms_list[int(ms_list.size() * 0.95)]
	var p95_fps := 1000.0 / maxf(0.001, p95_ms)
	print("[FPS-BENCH] ", label, ": avg=", snapped(avg_fps, 0.1), " FPS (", snapped(avg_ms, 0.01), "ms) | p95=", snapped(p95_fps, 0.1), " FPS")
	return {
		"avg_fps": snapped(avg_fps, 0.1),
		"avg_ms": snapped(avg_ms, 0.01),
		"p95_fps": snapped(p95_fps, 0.1),
	}

func _place_player(world_mgr: Node, pos: Vector3, _face_right: bool = true) -> void:
	var player: Node3D = world_mgr.get("Player")
	var cam_rig: Node = world_mgr.get("CameraRig")
	if player != null:
		player.global_position = pos
		player.call("ResetForMapTransition")
	if cam_rig != null:
		cam_rig.call("SnapToTarget")

func _run() -> void:
	var packed := load("res://scenes/world/world_root.tscn") as PackedScene
	if packed == null:
		push_error("[record_frontier] Failed to load res://scenes/world/world_root.tscn")
		quit(2)
		return

	var mgr := packed.instantiate()
	root.add_child(mgr)
	await _wait_frames(18)

	var cam_rig: Node = mgr.get("CameraRig")
	var skill_caster: Node = mgr.get("SkillCaster")

	if mode_stills:
		DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
		var fps_report := {}

		# =====================================================================
		# 1) RING 0: WORLD TREE CAPITAL — FPS + V1 Hero + V6 3-Fixes Close-Up + V5 Night & Blacksmith UI + V2a Stagecoach + V3b Cable Car
		# =====================================================================
		mgr.call("LoadRegionImmediate", "world_tree_capital", "Default", false)
		mgr.call("ApplyTimePresetByIndex", 1) # Golden Afternoon (clean god-rays!)
		mgr.call("SelectCharacterClass", 0, false) # paladin
		mgr.call("SetHudVisible", false)
		_place_player(mgr, Vector3(0.0, 0.12, 2.2), true)
		# Pull camera cleanly so V1 frames FULL World Tree canopy + glowing roots + Waystone + Shop + Forge + Canal Bridges!
		cam_rig.set("FollowOffset", Vector3(0.0, 12.6, 29.2))
		cam_rig.set("PitchDegrees", -18.5)
		cam_rig.get("Camera").rotation_degrees = Vector3(-18.5, 0.0, 0.0)
		cam_rig.call("SnapToTarget")
		fps_report["00_world_tree_capital"] = await _measure_fps("Ring0 Capital (58x42)")
		await _save_png(STILLS_DIR + "/V1_capital_world_tree_and_diegetic_hub.png")

		# V6: Close-up 3-Fixes verification (softened cobble contrast + clean dusk god-rays + pixel-leaf sculpted tree right beside plaza!)
		cam_rig.set("FollowOffset", Vector3(0.0, 7.2, 16.5))
		cam_rig.set("PitchDegrees", -21.0)
		cam_rig.get("Camera").rotation_degrees = Vector3(-21.0, 0.0, 0.0)
		_place_player(mgr, Vector3(-7.6, 0.12, 1.4), true)
		await _wait_frames(14)
		await _save_png(STILLS_DIR + "/V6_benchmark_3fixes_verification.png")

		# Restore standard gameplay telephoto offset
		cam_rig.set("FollowOffset", Vector3(0.0, 10.6, 22.0))
		cam_rig.set("PitchDegrees", -24.0)
		cam_rig.get("Camera").rotation_degrees = Vector3(-24.0, 0.0, 0.0)

		# V5d: Night World Tree Capital chiaroscuro shot (framing full illuminated World Tree & plaza!)
		mgr.call("ApplyTimePresetByIndex", 2) # Lantern Night
		_place_player(mgr, Vector3(0.0, 0.12, 1.8), true)
		cam_rig.set("FollowOffset", Vector3(0.0, 12.4, 28.5))
		cam_rig.set("PitchDegrees", -18.5)
		cam_rig.get("Camera").rotation_degrees = Vector3(-18.5, 0.0, 0.0)
		cam_rig.call("SnapToTarget")
		await _wait_frames(16)
		await _save_png(RAW_DIR + "/v5_night_capital.png")

		# V5c: Blacksmith Forge UI (give early-game materials & craft Frontier Blade so equipped ATK+18 bonus shows live!)
		mgr.call("ApplyTimePresetByIndex", 1)
		cam_rig.set("FollowOffset", Vector3(0.0, 10.6, 22.0))
		cam_rig.set("PitchDegrees", -24.0)
		cam_rig.get("Camera").rotation_degrees = Vector3(-24.0, 0.0, 0.0)
		mgr.call("SetHudVisible", true)
		_place_player(mgr, Vector3(6.2, 0.12, 1.2), true)
		mgr.call("GrantResourceForDemo", "wood", 3)
		mgr.call("GrantResourceForDemo", "stone", 2)
		mgr.call("GrantResourceForDemo", "slime_gel", 2)
		mgr.call("CraftRecipeForDemo", "craft_frontier_blade")
		mgr.call("OpenFacilityOverlay", 1) # BlacksmithForge
		await _wait_frames(10)
		await _save_png(RAW_DIR + "/v5_blacksmith_ui.png")
		mgr.get("FacilityOverlay").call("SetOpen", false)

		# V5a: Concentric [M] World Map BEFORE North Waystone installation (SetOpen first, THEN SelectRegion so sidebar shows locked North Uncharted!)
		var map_ovl: Node = mgr.get("MapOverlay")
		map_ovl.call("SetOpen", true)
		await _wait_frames(3)
		map_ovl.call("SelectRegion", "north_uncharted")
		await _wait_frames(10)
		await _save_png(RAW_DIR + "/v5_map_before.png")
		map_ovl.call("SetOpen", false)

		# V2a: Stagecoach departing cleanly in front of East City Stone Arch Gate (all 4 spoked wheels + glowing lanterns unobstructed!)
		mgr.call("SetHudVisible", false)
		_place_player(mgr, Vector3(18.6, 0.12, 0.8), true)
		var east_coach = mgr.get("ActiveMapRoot").find_child("EastStagecoachStation", true, false)
		if east_coach != null:
			east_coach.call("PreviewDepartureOffset", 0.18)
		await _wait_frames(14)
		await _save_png(RAW_DIR + "/v2_stagecoach_depart.png")
		if east_coach != null:
			east_coach.call("ResetVehicleToHome")

		# V3b: Cliff Cable Car open wooden gondola gliding clearly past pulley tower over canyon cliff (east camera clears World Tree canopy!)
		var north_cc = mgr.get("ActiveMapRoot").find_child("NorthCableCarStation", true, false)
		if north_cc != null:
			var veh: Node3D = north_cc.get("VehicleRoot")
			if veh != null:
				veh.position = veh.position + Vector3(0.0, 0.35, -4.4)
				_place_player(mgr, veh.global_position + Vector3(0.0, 0.18, 0.0), true)
				cam_rig.set("FollowOffset", Vector3(6.8, 5.2, 13.0))
				cam_rig.call("SnapToTarget")
				var cam_node: Camera3D = cam_rig.get("Camera")
				cam_node.look_at(veh.global_position + Vector3(-0.3, 0.7, 1.4), Vector3.UP)
		await _wait_frames(14)
		await _save_png(RAW_DIR + "/v3_cable_car_ride.png")
		cam_rig.set("FollowOffset", Vector3(0.0, 10.6, 22.0))
		cam_rig.set("PitchDegrees", -24.0)
		cam_rig.get("Camera").rotation_degrees = Vector3(-24.0, 0.0, 0.0)

		# =====================================================================
		# 2) RING 1: EAST FRONTIER — FPS + V2b Combat & Visual Stagger CC + V3a World Boundary Stele
		# =====================================================================
		mgr.call("LoadRegionImmediate", "east_frontier", "Default", false)
		mgr.call("ApplyTimePresetByIndex", 1)
		mgr.call("SetHudVisible", false)
		_place_player(mgr, Vector3(2.8, 0.15, 0.6), true)
		fps_report["01_east_frontier"] = await _measure_fps("Ring1 East Frontier (54x36)")

		# V2b: Live Combat against EastSlime_01 with Visual Stagger CC (alive 320 HP -> golden slash + tilted green slime + spinning star icon!)
		var slime: Node3D = mgr.get("ActiveMapRoot").find_child("EastSlime_01", true, false)
		if slime != null:
			slime.global_position = Vector3(4.3, 0.15, 0.8)
			_place_player(mgr, Vector3(2.8, 0.15, 0.8), true)
			await _wait_frames(6)
			slime.call("TakeHit", 86, Vector3(2.8, 0.15, 0.8), Color(1.0, 0.85, 0.35), true)
			if skill_caster != null:
				skill_caster.call("TryCast", 1) # ActiveQ slash flourish!
			var t_hit := Time.get_ticks_msec()
			while Time.get_ticks_msec() - t_hit < 140:
				await process_frame
			print("[V2-CC-CHECK] slime staggered=", slime.get("IsStaggered"), " icon=", slime.get("IsStaggerIconVisible"), " ai_paused=", slime.get("IsAiPaused"))
		await _save_png(RAW_DIR + "/v2_east_combat_waystone.png")

		# V3a: Eastern World Boundary (Broken Signpost + Ruined Camp + Ancient Stele + Diegetic 1-line Journal Toast!)
		mgr.call("SetHudVisible", true)
		_place_player(mgr, Vector3(15.6, 0.25, 1.0), true)
		await _wait_frames(8)
		mgr.call("TryInteractNearest") # Triggers Boundary Stele 1-line traveler journal note!
		await _wait_frames(10)
		await _save_png(RAW_DIR + "/v3_east_world_boundary.png")

		# =====================================================================
		# 3) RING 2: NORTH UNCHARTED CANYON — FPS + V4 Before/After Waystone Install + V5b Map After!
		# =====================================================================
		mgr.call("LoadRegionImmediate", "north_uncharted", "FromCableCar", false)
		mgr.call("ApplyTimePresetByIndex", 1)
		mgr.call("SetHudVisible", false)
		_place_player(mgr, Vector3(0.0, 2.70, -10.4), true)
		fps_report["02_north_uncharted"] = await _measure_fps("Ring2 North Uncharted (54x38)")

		# V4a: BEFORE Waystone Installation (Thick Uncharted Fog + Dormant Socket Altar + 0% Traveler Trace!)
		print("[V4-BEFORE] uncharted_fog=", mgr.call("IsRegionInUnchartedFog", "north_uncharted"))
		await _save_png(RAW_DIR + "/v4_north_before_waystone.png")

		# Install First Waystone via [F] interaction!
		_place_player(mgr, Vector3(0.0, 2.70, -11.4), true)
		await _wait_frames(6)
		mgr.call("TryInteractNearest")
		# Wait 1.4s (~85+ frames or real wait) so crystal rises, cyan sky beam ignites & uncharted fog dissolves cleanly!
		var t_wait := Time.get_ticks_msec()
		while Time.get_ticks_msec() - t_wait < 1550:
			await process_frame
		print("[V4-AFTER] uncharted_fog=", mgr.call("IsRegionInUnchartedFog", "north_uncharted"))
		_place_player(mgr, Vector3(-1.4, 2.70, -10.2), true)
		await _wait_frames(10)
		await _save_png(RAW_DIR + "/v4_north_after_waystone.png")

		# V5b: Concentric [M] World Map AFTER Waystone Install (SetOpen first, THEN select Capital so cyan fast-travel button lights up!)
		mgr.call("SetHudVisible", true)
		map_ovl.call("SetOpen", true)
		await _wait_frames(3)
		map_ovl.call("SelectRegion", "world_tree_capital")
		await _wait_frames(10)
		await _save_png(RAW_DIR + "/v5_map_after.png")
		map_ovl.call("SetOpen", false)

		var f := FileAccess.open(OUT_ROOT + "/fps_metrics.json", FileAccess.WRITE)
		if f != null:
			f.store_string(JSON.stringify(fps_report, "  "))
			f.close()

	if mode_record:
		# =====================================================================
		# 30fps ~26s (780f) CHAPTER 01 -> 04 NATURAL ONBOARDING SHOWCASE!
		# =====================================================================
		print("[FRONTIER-REC] Starting 30fps ~26s CHAPTER 01->04 showcase -> ", FRAMES_DIR)
		mgr.call("LoadRegionImmediate", "world_tree_capital", "Default", true)
		mgr.call("ApplyTimePresetByIndex", 1)
		mgr.call("SelectCharacterClass", 0, false)
		mgr.call("SetHudVisible", true)
		mgr.call("GrantResourceForDemo", "wood", 3)
		mgr.call("GrantResourceForDemo", "stone", 2)
		_place_player(mgr, Vector3(-1.2, 0.15, 2.4), true)
		await _wait_frames(10)

		# 1. CHAPTER 01: World Tree Capital plaza walk + Blacksmith Forge craft + Training Dummy combat (5.2s = 156f)
		await _record_frames(30)
		_press_key(KEY_D, true); await _record_frames(46); _press_key(KEY_D, false) # Stroll east past Waystone toward Forge
		mgr.call("OpenFacilityOverlay", 1)
		await _record_frames(14)
		mgr.call("CraftRecipeForDemo", "craft_frontier_blade")
		await _record_frames(22)
		mgr.get("FacilityOverlay").call("SetOpen", false)
		_place_player(mgr, Vector3(6.6, 0.15, 5.2), true)
		await _record_frames(8)
		if skill_caster != null:
			skill_caster.call("TryCast", 1) # Training dummy Q slash + visual stagger CC!
		await _record_frames(38)

		# 2. CHAPTER 02: Board East Stagecoach -> Drive through Stone Arch Gate -> East Frontier Combat!
		_place_player(mgr, Vector3(15.6, 0.15, 0.8), true)
		await _record_frames(12)
		mgr.call("TryInteractNearest") # Boards Stagecoach -> drives through Stone Arch Gate -> arrives in East Frontier!
		await _record_until_transition_done(mgr, 155)
		await _record_frames(8)

		# Hunt East Frontier Slime with Visual Stagger CC + Windmill & Blue Waystone backdrop
		_place_player(mgr, Vector3(2.4, 0.15, 1.0), true)
		var slime2: Node3D = mgr.get("ActiveMapRoot").find_child("EastSlime_01", true, false)
		if slime2 != null:
			slime2.global_position = Vector3(3.9, 0.15, 1.0)
		await _record_frames(12)
		if slime2 != null:
			slime2.call("TakeHit", 86, Vector3(2.4, 0.15, 1.0), Color(1.0, 0.85, 0.35), true)
		if skill_caster != null:
			skill_caster.call("TryCast", 1)
		await _record_frames(46)

		# 3. CHAPTER 03: Walk to Eastern 'World Boundary' Stele -> read 1-line traveler journal note
		_place_player(mgr, Vector3(15.4, 0.25, 1.0), true)
		await _record_frames(14)
		mgr.call("TryInteractNearest")
		await _record_frames(54)

		# 4. CHAPTER 04: North Cliff Cable Car Ride (clear east camera!) -> North Uncharted Canyon Mist -> First Waystone Install!
		mgr.call("LoadRegionImmediate", "world_tree_capital", "FromCableCar", false)
		_place_player(mgr, Vector3(8.2, 2.35, -12.6), true)
		cam_rig.set("FollowOffset", Vector3(6.2, 5.4, 13.5))
		cam_rig.call("SnapToTarget")
		await _record_frames(14)
		mgr.call("TryInteractNearest") # Boards open Cliff Cable Car -> glides over cliff into North Uncharted Canyon!
		await _record_until_transition_done(mgr, 165)
		cam_rig.set("FollowOffset", Vector3(0.0, 10.6, 22.0))
		cam_rig.call("SnapToTarget")
		await _record_frames(10)

		# Approach Dormant Waystone Altar through Uncharted Fog -> Install First Waystone -> Fog Clears!
		_place_player(mgr, Vector3(0.0, 2.70, -11.4), true)
		await _record_frames(22)
		mgr.call("TryInteractNearest") # Installs First Waystone: rising crystal + sky beam + 1.2s fog clear!
		await _record_frames(72)

		# 5. CHAPTER 05 Finale: Open Concentric [M] Map (North Unlocked!) -> Instant Waystone Return -> Night World Tree!
		var map_ovl2: Node = mgr.get("MapOverlay")
		map_ovl2.call("SetOpen", true)
		await _record_frames(2)
		map_ovl2.call("SelectRegion", "world_tree_capital")
		await _record_frames(42)
		map_ovl2.call("SetOpen", false)
		mgr.call("RequestWaystoneTeleport", "world_tree_capital", "FromWaystone", "중앙 대도시")
		await _record_until_transition_done(mgr, 95)
		mgr.call("ApplyTimePresetByIndex", 2) # Lantern Night World Tree Capital Finale!
		_place_player(mgr, Vector3(0.0, 0.12, 1.8), true)
		await _record_frames(42)

		print("[FRONTIER-REC] Finished recording ", rec_frame_idx, " frames (", snapped(float(rec_frame_idx) / 30.0, 0.01), "s)!")

	quit(0)
