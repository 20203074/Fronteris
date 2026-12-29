extends SceneTree

# Forward+ (Vulkan / RTX 3060) verification capture & 30fps vertical-slice recorder for Fronteris.
# Outputs strictly outside game/ into d:/Fronteris/captures/world_vertical_slice/:
#   - stills/W1_lookdev_env5_and_normal.png  (+ W1_normal_flip_check.png)
#   - stills/W2_tutorial_glade_gather.png
#   - stills/W3_starter_town_built.png
#   - stills/W4_frontier_plains_camp_lake.png
#   - stills/W5_hidden_forest_atlas_map.png
#   - stills/W6_persistence_and_regression.png
#   - recordings/tmp_frames/frame_00000.png ... (~16.5s @ 30fps)
#   - world_slice_metrics.json

var out_root: String = "d:/Fronteris/captures/world_vertical_slice"
var stills_dir: String = ""
var frames_dir: String = ""
var rec_frame_idx: int = 0
var metrics: Dictionary = {}

func _init() -> void:
	stills_dir = out_root + "/stills"
	frames_dir = out_root + "/recordings/tmp_frames"
	DirAccess.make_dir_recursive_absolute(stills_dir)
	DirAccess.make_dir_recursive_absolute(frames_dir)
	call_deferred("_run")

func _wait_frames(n: int) -> void:
	for _i in range(n):
		await process_frame

func _send_key(target: Node, keycode: Key) -> void:
	var ev := InputEventKey.new()
	ev.keycode = keycode
	ev.physical_keycode = keycode
	ev.pressed = true
	ev.echo = false
	target.call("_UnhandledInput", ev)

func _snap_still(filename: String) -> Image:
	await RenderingServer.frame_post_draw
	var img := root.get_texture().get_image()
	var full_path := stills_dir + "/" + filename
	var err := img.save_png(full_path)
	if err != OK:
		push_error("[vertical_slice] Failed to save still: " + full_path)
	else:
		print("[STILL] ", full_path, " (", img.get_width(), "x", img.get_height(), ")")
	return img

func _record_frames(count: int) -> void:
	for _i in range(count):
		await process_frame
		await RenderingServer.frame_post_draw
		var img := root.get_texture().get_image()
		var fname := frames_dir + ("/frame_%05d.png" % rec_frame_idx)
		img.save_png(fname)
		rec_frame_idx += 1

func _walk_to_recording(player: CharacterBody3D, dest: Vector3, frames: int, record: bool) -> void:
	var start: Vector3 = player.global_position
	var dir_x: float = dest.x - start.x
	if abs(dir_x) > 0.05:
		_set_player_facing(player, dir_x > 0.0)
	for i in range(1, frames + 1):
		var t: float = float(i) / float(frames)
		player.global_position = start.lerp(dest, t)
		if record:
			await _record_frames(1)
		else:
			await _wait_frames(1)

func _set_player_facing(player: CharacterBody3D, face_right: bool) -> void:
	var key := KEY_D if face_right else KEY_A
	var ev := InputEventKey.new()
	ev.keycode = key
	ev.physical_keycode = key
	ev.pressed = true
	ev.echo = false
	Input.parse_input_event(ev)
	await _wait_frames(2)
	var ev_up := InputEventKey.new()
	ev_up.keycode = key
	ev_up.physical_keycode = key
	ev_up.pressed = false
	Input.parse_input_event(ev_up)

func _wait_transition_and_record(mgr: Node, record: bool, max_frames: int = 45) -> void:
	for _i in range(max_frames):
		if record:
			await _record_frames(1)
		else:
			await _wait_frames(1)
		if not bool(mgr.get("IsTransitioning")):
			break

func _run() -> void:
	# =========================================================================
	# PART A: Verify hd2d_lookdev.tscn (Environment 5 Pillars + Paladin Normal Map)
	# =========================================================================
	var lookdev_packed := load("res://scenes/hd2d_lookdev.tscn") as PackedScene
	if lookdev_packed == null:
		push_error("[vertical_slice] Failed to load hd2d_lookdev.tscn")
		quit(2)
		return

	var lookdev := lookdev_packed.instantiate()
	root.add_child(lookdev)
	await _wait_frames(16)

	var ld_player: CharacterBody3D = lookdev.get_node("Player")
	var ld_cam: Node3D = lookdev.get_node("CameraRig")
	var has_norm: bool = bool(ld_player.get("HasActiveNormalMap"))
	var render_mode: String = str(ld_player.get("RenderModeName"))
	print("[W1] Lookdev Paladin RenderMode=", render_mode, " HasActiveNormalMap=", has_norm)
	metrics["lookdev_render_mode"] = render_mode
	metrics["lookdev_paladin_normal_active"] = has_norm

	# Switch to Twilight Lantern Night [5] to dramatically test normal-map relief + water + smoke + dust
	_send_key(lookdev, KEY_5)
	await _wait_frames(6)

	# Diagnostic side-by-side normal-flip verification near MidLantern_Right (x=1.77, z=-0.35)
	ld_player.global_position = Vector3(0.65, 0.0, 0.15)
	ld_cam.call("SnapToTarget")
	await _set_player_facing(ld_player, false)
	await _wait_frames(6)
	var img_left: Image = await _snap_still("_tmp_left.png")

	await _set_player_facing(ld_player, true)
	await _wait_frames(6)
	var img_right: Image = await _snap_still("_tmp_right.png")

	# Composite tight crops of left-facing vs right-facing Paladin under the right-hand lantern
	var crop_w := 320
	var crop_h := 320
	var cx := (img_left.get_width() - crop_w) / 2
	var cy := (img_left.get_height() - crop_h) / 2
	var comp := Image.create(crop_w * 2 + 8, crop_h, false, img_left.get_format())
	comp.fill(Color(0.08, 0.08, 0.12, 1.0))
	comp.blit_rect(img_left, Rect2i(cx, cy, crop_w, crop_h), Vector2i(0, 0))
	comp.blit_rect(img_right, Rect2i(cx, cy, crop_w, crop_h), Vector2i(crop_w + 8, 0))
	comp.save_png(stills_dir + "/W1_normal_flip_check.png")
	DirAccess.remove_absolute(stills_dir + "/_tmp_left.png")
	DirAccess.remove_absolute(stills_dir + "/_tmp_right.png")
	print("[STILL] ", stills_dir + "/W1_normal_flip_check.png (648x320)")

	# Frame W1 full showcase: Ground blend + Foliage + Plaza Canal Water + Chimney Smoke + Dust + Night Paladin Normal
	ld_player.global_position = Vector3(1.15, 0.0, 1.35)
	ld_cam.call("SnapToTarget")
	await _wait_frames(22)
	await _snap_still("W1_lookdev_env5_and_normal.png")

	root.remove_child(lookdev)
	lookdev.queue_free()
	await _wait_frames(8)

	# =========================================================================
	# PART B: Load world_root.tscn -> Full Vertical Slice Loop + Stills W2~W6 + 30fps Recording
	# =========================================================================
	var world_packed := load("res://scenes/world/world_root.tscn") as PackedScene
	if world_packed == null:
		push_error("[vertical_slice] Failed to load world_root.tscn")
		quit(3)
		return

	var mgr := world_packed.instantiate()
	root.add_child(mgr)
	await _wait_frames(14)

	var player: CharacterBody3D = mgr.get_node("Player")
	var cam_rig: Node3D = mgr.get_node("CameraRig")
	var caster: Node3D = mgr.get_node("SkillCaster")
	var skill_ovl: Control = mgr.get("SkillOverlay") as Control
	var map_ovl: Control = mgr.get("MapOverlay") as Control

	# -------------------------------------------------------------------------
	# SCENE 1: 01_tutorial_glade (시작 공터 — Combat, Gathering, Brook, [F] Gate)
	# -------------------------------------------------------------------------
	await _record_frames(14) # Show glade + region banner

	# Harvest wood #1 via J combat attack!
	await _walk_to_recording(player, Vector3(-3.6, 0.0, 2.2), 14, true)
	await _set_player_facing(player, false)
	_send_key(caster, KEY_J)
	await _record_frames(12)

	# Walk across glade past brook & gather stone + wood #2 via [F]
	await _walk_to_recording(player, Vector3(3.6, 0.0, 2.0), 16, true)
	_send_key(mgr, KEY_F) # Harvest GladeStone_01 (+2 stone)
	await _record_frames(8)
	await _walk_to_recording(player, Vector3(3.2, 0.0, -1.5), 10, true)
	_send_key(mgr, KEY_F) # Harvest GladeWood_02 (+2 wood)
	await _record_frames(8)

	# Walk to Northern Wooden Gate -> [F] 거점 마을 prompt visible
	await _walk_to_recording(player, Vector3(0.0, 0.0, -5.2), 12, true)
	await _wait_frames(4)
	await _snap_still("W2_tutorial_glade_gather.png")
	metrics["after_glade_wood"] = int(mgr.call("GetWoodCount"))
	metrics["after_glade_stone"] = int(mgr.call("GetStoneCount"))

	# Trigger [F] 6-stage fade transition into 02_starter_town!
	_send_key(mgr, KEY_F)
	await _wait_transition_and_record(mgr, true, 36)
	await _record_frames(10) # Show "— 거점 마을 —" banner

	# -------------------------------------------------------------------------
	# SCENE 2: 02_starter_town (거점 마을 — Artisan Hint, Hub Building x3, Boundary Exit)
	# -------------------------------------------------------------------------
	# Gather town extra stone so we can build ALL 3 hub structures (4 wood, 4 stone)
	await _walk_to_recording(player, Vector3(7.0, 0.0, 4.4), 10, false)
	_send_key(mgr, KEY_F) # TownStone_01 (+2 stone -> total 4 wood, 4 stone!)
	await _wait_frames(3)

	# Return to central plaza smoothly and interact with artisan + build all 3 hub facilities on camera!
	player.global_position = Vector3(-1.6, 0.0, -2.0)
	cam_rig.call("SnapToTarget")
	await _record_frames(8)
	_send_key(mgr, KEY_F) # 1-line functional hint from town_artisan
	await _record_frames(8)

	# Build #1: Plaza Campfire (2 wood)
	await _walk_to_recording(player, Vector3(0.4, 0.0, -0.4), 10, true)
	_send_key(mgr, KEY_F)
	await _record_frames(12)

	# Build #2: Plaza Lantern (2 stone)
	await _walk_to_recording(player, Vector3(3.2, 0.0, 2.0), 10, true)
	_send_key(mgr, KEY_F)
	await _record_frames(10)

	# Build #3: Adventurer Training Rack (2 wood, 2 stone)
	await _walk_to_recording(player, Vector3(-1.4, 0.0, 2.8), 12, true)
	_send_key(mgr, KEY_F)
	await _record_frames(14)

	# Frame the newly transformed town plaza cleanly (campfire + lantern + training rack + canal + smoke + NPC)
	player.global_position = Vector3(0.8, 0.0, 1.9)
	cam_rig.call("SnapToTarget")
	await _wait_frames(8)
	await _snap_still("W3_starter_town_built.png")
	metrics["town_built_count"] = int(mgr.call("GetBuiltStructureCount"))

	# Walk East into Boundary Exit -> 6-stage fade transition to 03_frontier_plains!
	await _walk_to_recording(player, Vector3(12.2, 0.0, 0.5), 18, true)
	await _wait_transition_and_record(mgr, true, 36)
	await _record_frames(10) # Show "— 개척 들판 —" banner

	# -------------------------------------------------------------------------
	# SCENE 3: 03_frontier_plains (개척 들판 — Campfire, Slime Combat, Lake, Hidden Forest Relic, Portal, [M] Atlas)
	# -------------------------------------------------------------------------
	# Walk to Central Campfire and ignite [F]
	await _walk_to_recording(player, Vector3(-6.4, 0.0, 3.0), 14, true)
	_send_key(mgr, KEY_F) # Ignite PlainsCampfire!
	await _record_frames(12)

	# Engage PlainsSlime_01 with skill_q (360 whirlwind!) right between lit campfire & meadow
	await _walk_to_recording(player, Vector3(-3.2, 0.0, 3.4), 12, true)
	await _set_player_facing(player, true)
	_send_key(caster, KEY_Q)
	await _record_frames(16)

	# Also discover SE lake shoreline & frame campfire + slime + curved road + lake!
	await _walk_to_recording(player, Vector3(5.6, 0.0, 5.2), 18, true)
	await _record_frames(12) # Shimmering lake + fireflies + reeds!

	# Position W4 to clearly show lit campfire + slime combat + curved road + SE lake shore together
	player.global_position = Vector3(-1.8, 0.0, 4.2)
	cam_rig.call("SnapToTarget")
	await _wait_frames(6)
	_send_key(caster, KEY_J)
	await _wait_frames(4)
	await _snap_still("W4_frontier_plains_camp_lake.png")

	# Explore NW Hidden Forest -> Collect relic_forest_seal!
	player.global_position = Vector3(-11.8, 0.0, -8.8)
	cam_rig.call("SnapToTarget")
	await _record_frames(8)
	await _walk_to_recording(player, Vector3(-12.6, 0.0, -9.4), 8, true)
	_send_key(mgr, KEY_F) # Collect relic_forest_seal + emerald light pillar!
	await _record_frames(16)

	# Activate Ruins Portal (NE) with relic_forest_seal!
	player.global_position = Vector3(11.6, 0.0, -9.6)
	cam_rig.call("SnapToTarget")
	await _record_frames(8)
	_send_key(mgr, KEY_F) # Ignite & activate ancient Ruins Portal!
	await _record_frames(14)

	# Also unlock Mountain Gate (East) with relic_forest_seal
	player.global_position = Vector3(16.0, 0.0, 0.2)
	cam_rig.call("SnapToTarget")
	await _wait_frames(4)
	_send_key(mgr, KEY_F) # Unseal Mountain Gate!
	await _wait_frames(4)

	# Open [M] Exploration Atlas, bookmark 'ruins', wait for layout & record 22 frames, capture W5!
	_send_key(mgr, KEY_M)
	await _wait_frames(6)
	mgr.call("ToggleBookmarkRegion", "ruins")
	await _wait_frames(4)
	await _record_frames(22)
	await _snap_still("W5_hidden_forest_atlas_map.png")
	metrics["atlas_open_verified"] = bool(map_ovl.get("IsOpen"))

	# Close [M] Exploration Atlas
	_send_key(mgr, KEY_M)
	await _record_frames(4)

	# -------------------------------------------------------------------------
	# SCENE 4: Boundary Return to 02_starter_town -> Verify Persistence & Regression!
	# -------------------------------------------------------------------------
	player.global_position = Vector3(-15.5, 0.0, 1.2)
	cam_rig.call("SnapToTarget")
	await _walk_to_recording(player, Vector3(-17.8, 0.0, 1.2), 10, true)
	await _wait_transition_and_record(mgr, true, 36)
	await _record_frames(10)

	# Verify built hub structures persisted on returning to Starter Town!
	var active_map: Node = mgr.get("ActiveMapRoot")
	var cf_slot: Node = active_map.get_node_or_null("HubSlot_Campfire")
	var tr_slot: Node = active_map.get_node_or_null("HubSlot_TrainingRack")
	var lp_slot: Node = active_map.get_node_or_null("HubSlot_Lantern")
	var all_persisted: bool = (
		cf_slot != null and bool(cf_slot.get("IsBuilt"))
		and tr_slot != null and bool(tr_slot.get("IsBuilt"))
		and lp_slot != null and bool(lp_slot.get("IsBuilt"))
	)
	print("[W6] Town hub persistence verified: ", all_persisted)
	metrics["town_persistence_all_3_built"] = all_persisted

	# Walk into transformed town square, switch to Night [5] to showcase persistent campfire + lantern glow!
	await _walk_to_recording(player, Vector3(0.5, 0.0, 1.6), 22, true)
	_send_key(mgr, KEY_5) # Twilight Night showcase!
	await _record_frames(18)

	# Regression verification: Class switch (Tab -> priest -> back to paladin), [K] Skill Tree, [Q] skill_q, [1] DoF, [L] Lantern
	_send_key(mgr, KEY_TAB)
	await _wait_frames(4)
	var switched_cls: String = str(mgr.call("GetActiveClassId"))
	_send_key(mgr, KEY_6) # Back to Paladin
	await _wait_frames(4)
	_send_key(mgr, KEY_K) # Open Skill Tree
	await _wait_frames(4)
	var skill_open_ok: bool = bool(skill_ovl.get("IsOpen"))
	_send_key(mgr, KEY_K) # Close Skill Tree
	await _wait_frames(4)
	_send_key(mgr, KEY_1) # Toggle DoF off -> on
	await _wait_frames(2)
	_send_key(mgr, KEY_1)
	await _wait_frames(2)
	_send_key(mgr, KEY_L) # Toggle Lantern off -> on
	await _wait_frames(2)
	_send_key(mgr, KEY_L)
	await _wait_frames(4)

	# Cast Q (skill_q) right beside the persistent plaza campfire & training rack for W6!
	_send_key(caster, KEY_Q)
	await _record_frames(10)
	await _snap_still("W6_persistence_and_regression.png")
	await _record_frames(16)

	metrics["regression_tab_switch_id"] = switched_cls
	metrics["regression_skill_tree_ok"] = skill_open_ok
	metrics["total_recorded_frames"] = rec_frame_idx
	metrics["recorded_duration_sec"] = float(rec_frame_idx) / 30.0
	metrics["final_wood"] = int(mgr.call("GetWoodCount"))
	metrics["final_stone"] = int(mgr.call("GetStoneCount"))
	metrics["lit_campfires"] = int(mgr.call("GetLitCampfireCount"))
	metrics["discovered_landmarks"] = int(mgr.call("GetDiscoveredLandmarkCount"))
	metrics["unlocked_routes"] = int(mgr.call("GetUnlockedRouteCount"))
	metrics["has_forest_seal"] = bool(mgr.call("HasRelicId", "relic_forest_seal"))

	var f := FileAccess.open(out_root + "/world_slice_metrics.json", FileAccess.WRITE)
	if f != null:
		f.store_string(JSON.stringify(metrics, "  "))
		f.close()

	print("[DONE] Recorded ", rec_frame_idx, " frames (", float(rec_frame_idx) / 30.0, "s) and captured W1~W6.")
	quit(0)
