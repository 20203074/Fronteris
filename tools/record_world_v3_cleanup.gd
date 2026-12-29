extends SceneTree

# Phase 3 Forward+ (Vulkan / RTX 3060) V3 Cleanup Capture & 30fps Showcase Recorder.
# Saves strictly outside game/ into d:/Fronteris/captures/world_v3_cleanup/:
#   stills/C1_glade_stream_bridge_elevation.png
#   stills/C2_town_terrace_and_subtle_smoke.png
#   stills/C3_town_night_and_clean_dof.png
#   stills/C4_plains_lake_dock_and_plateau.png  (+ C4a_lake_dock.png, C4b_ruins_plateau.png)
#   stills/C5_combat_impact_restored.png        (+ C5a_basic_j.png, C5b_whirlwind_q.png)
#   recordings/tmp_frames/frame_00000.png ... (~16-18s @ 30fps)

var out_root: String = "d:/Fronteris/captures/world_v3_cleanup"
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

func _grab_viewport() -> Image:
	await RenderingServer.frame_post_draw
	return root.get_texture().get_image()

func _snap_still(filename: String) -> Image:
	var img := await _grab_viewport()
	var full_path := stills_dir + "/" + filename
	img.save_png(full_path)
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

func _hold_move_key(key: Key, frames: int, record: bool, sprint: bool = false) -> void:
	if sprint:
		var ev_s := InputEventKey.new()
		ev_s.keycode = KEY_SHIFT
		ev_s.physical_keycode = KEY_SHIFT
		ev_s.pressed = true
		Input.parse_input_event(ev_s)
	var ev := InputEventKey.new()
	ev.keycode = key
	ev.physical_keycode = key
	ev.pressed = true
	ev.echo = false
	Input.parse_input_event(ev)
	if record:
		await _record_frames(frames)
	else:
		await _wait_frames(frames)
	var ev_up := InputEventKey.new()
	ev_up.keycode = key
	ev_up.physical_keycode = key
	ev_up.pressed = false
	Input.parse_input_event(ev_up)
	if sprint:
		var ev_su := InputEventKey.new()
		ev_su.keycode = KEY_SHIFT
		ev_su.physical_keycode = KEY_SHIFT
		ev_su.pressed = false
		Input.parse_input_event(ev_su)

func _set_player_facing(face_right: bool) -> void:
	await _hold_move_key(KEY_D if face_right else KEY_A, 2, false, false)

func _wait_transition(mgr: Node, record: bool, max_frames: int = 38) -> void:
	for _i in range(max_frames):
		if record:
			await _record_frames(1)
		else:
			await _wait_frames(1)
		if not bool(mgr.get("IsTransitioning")):
			break

func _save_side_by_side(img_a: Image, img_b: Image, out_name: String, pw: int = 960, ph: int = 540) -> void:
	var comp := Image.create(pw * 2 + 8, ph, false, img_a.get_format())
	comp.fill(Color(0.05, 0.06, 0.10, 1.0))
	var a := img_a.duplicate()
	var b := img_b.duplicate()
	a.resize(pw, ph, Image.INTERPOLATE_LANCZOS)
	b.resize(pw, ph, Image.INTERPOLATE_LANCZOS)
	comp.blit_rect(a, Rect2i(0, 0, pw, ph), Vector2i(0, 0))
	comp.blit_rect(b, Rect2i(0, 0, pw, ph), Vector2i(pw + 8, 0))
	comp.save_png(stills_dir + "/" + out_name)
	print("[STILL] ", stills_dir + "/" + out_name, " (", comp.get_width(), "x", comp.get_height(), ")")

func _run() -> void:
	var world_packed := load("res://scenes/world/world_root.tscn") as PackedScene
	if world_packed == null:
		push_error("[v3] Failed to load world_root.tscn")
		quit(2)
		return

	var mgr := world_packed.instantiate()
	root.add_child(mgr)
	await _wait_frames(14)

	var player: CharacterBody3D = mgr.get_node("Player")
	var cam_rig: Node3D = mgr.get_node("CameraRig")
	var caster: Node3D = mgr.get_node("SkillCaster")

	# =========================================================================
	# 1. GLADE: Restored Combat VFX (J & Q + Stagger Popup Non-Overlap) -> C5!
	# =========================================================================
	# Let initial region banner fade cleanly before capturing C5
	await _wait_frames(58)
	# Position Paladin cleanly to the left of GladeDummyR (2.1, 0, 0.2) facing right
	player.global_position = Vector3(0.85, 0.05, 0.2)
	cam_rig.call("SnapToTarget")
	await _wait_frames(6)
	await _set_player_facing(true)
	await _wait_frames(4)

	# Cast J basic attack & capture right on bold golden slash + pixelfx hit spark!
	_send_key(caster, KEY_J)
	await _record_frames(5)
	var c5_j := await _grab_viewport()
	c5_j.save_png(stills_dir + "/C5a_basic_j.png")
	await _record_frames(11)

	# Cast Q Whirlwind (skill_q) right beside GladeDummyR -> bold tilted golden slash arc + hit sparks!
	_send_key(caster, KEY_Q)
	await _record_frames(7)
	var c5_q := await _grab_viewport()
	c5_q.save_png(stills_dir + "/C5b_whirlwind_q.png")
	await _record_frames(14)

	# Also verify R Aegis Guard (restored bold golden barrier + non-overlapping '70! [경직]' above dummy head!)
	_send_key(caster, KEY_R)
	await _record_frames(8)
	var c5_r := await _grab_viewport()
	c5_r.save_png(stills_dir + "/C5c_aegis_r_stagger.png")
	await _record_frames(8)

	_save_side_by_side(c5_j, c5_q, "C5_combat_impact_restored.png", 960, 540)

	# =========================================================================
	# 2. GLADE: Real Physics Walk Across Arched Wooden Bridge (y=+0.15m) & Clear Pebble Brook -> C1!
	# =========================================================================
	player.global_position = Vector3(3.1, 0.05, 0.6)
	cam_rig.call("SnapToTarget")
	await _wait_frames(12)

	# Walk right across the wooden bridge over the meandering pebble brook using REAL KEY_D input!
	var max_bridge_y := 0.0
	var shadow_node: Node3D = player.get("PixelBlobShadow") as Node3D
	var bridge_shadow_gap := 0.0
	var ev_d := InputEventKey.new()
	ev_d.keycode = KEY_D
	ev_d.physical_keycode = KEY_D
	ev_d.pressed = true
	Input.parse_input_event(ev_d)
	for step_i in range(44):
		await _record_frames(1)
		if player.global_position.y > max_bridge_y:
			max_bridge_y = player.global_position.y
		if step_i == 22:
			# Snap C1 right as Paladin stands proudly atop the arched wooden bridge over the clear brook!
			if shadow_node != null:
				bridge_shadow_gap = abs(shadow_node.position.y - 0.018)
			await _snap_still("C1_glade_stream_bridge_elevation.png")
	var ev_du := InputEventKey.new()
	ev_du.keycode = KEY_D
	ev_du.physical_keycode = KEY_D
	ev_du.pressed = false
	Input.parse_input_event(ev_du)

	metrics["glade_bridge_peak_y"] = max_bridge_y
	metrics["glade_bridge_end_x"] = player.global_position.x
	metrics["glade_bridge_shadow_local_err"] = bridge_shadow_gap

	# Gather GladeWood_02 & GladeStone_01 quickly, then climb North Gate 4-step stone stairs (y=+0.60m)!
	player.global_position = Vector3(2.4, 0.05, 2.2)
	cam_rig.call("SnapToTarget")
	await _wait_frames(4)
	_send_key(mgr, KEY_F) # +2 stone (deliberately gather right before transition to test toast cancel!)
	await _wait_frames(3)
	player.global_position = Vector3(2.2, 0.05, -2.4)
	cam_rig.call("SnapToTarget")
	await _wait_frames(3)
	_send_key(mgr, KEY_F) # +2 wood
	await _wait_frames(2)

	# Real physics climb UP the 4-step stone stairs to North Gate landing (y=+0.60m)
	player.global_position = Vector3(0.0, 0.05, -4.0)
	cam_rig.call("SnapToTarget")
	await _hold_move_key(KEY_W, 28, true, true)
	metrics["glade_north_stairs_top_y"] = player.global_position.y
	# Capture glade stairs/hill view too for diagnostics
	await _snap_still("C1b_glade_north_stairs_hills.png")

	# Enter Starter Town via [F] -> verify stale gather toast cancelled immediately!
	_send_key(mgr, KEY_F)
	await _wait_frames(1)
	metrics["toast_cleared_on_transition"] = not bool(mgr.call("IsToastVisible"))
	await _wait_transition(mgr, true, 36)
	metrics["toast_zero_after_town_arrival"] = not bool(mgr.call("IsToastVisible"))
	await _record_frames(10)

	# =========================================================================
	# 3. STARTER TOWN: Upper Terrace Stairs (y=+0.80m), Recessed Canal Bridge, Slim 80% Smoke -> C2!
	# =========================================================================
	# Walk DOWN the 5-step central town stairs from FromTutorial (y=+0.80m) onto central plaza (y=0.0m)!
	player.global_position = Vector3(0.0, 0.82, -4.2)
	cam_rig.call("SnapToTarget")
	await _record_frames(8)
	await _hold_move_key(KEY_S, 32, true, false)
	metrics["town_stairs_descend_y"] = player.global_position.y

	# Now walk BACK UP the 5-step central town stairs (y=0.0m -> +0.80m) to prove zero snagging!
	await _hold_move_key(KEY_W, 34, true, false)
	metrics["town_stairs_climb_y"] = player.global_position.y

	# Gather town stone (+2 stone -> total 2 wood, 4 stone), approach HubSlot_Campfire & build!
	player.global_position = Vector3(5.8, 0.05, 2.8)
	cam_rig.call("SnapToTarget")
	await _wait_frames(3)
	_send_key(mgr, KEY_F)
	await _wait_frames(3)

	# Stand inside HubSlot_Campfire InteractRadius BEFORE building to verify 3D plot label hides!
	player.global_position = Vector3(0.4, 0.05, 1.5)
	cam_rig.call("SnapToTarget")
	await _wait_frames(5)
	var active_town: Node = mgr.get("ActiveMapRoot")
	var cf_slot: Node = active_town.get_node_or_null("HubSlot_Campfire")
	var plot_lbl_hidden := true
	if cf_slot != null:
		var epv := cf_slot.get_node_or_null("EmptyPlotVisual")
		if epv != null:
			for c in epv.get_children():
				if c is Label3D and c.visible:
					plot_lbl_hidden = false
	metrics["hub_slot_3d_label_hidden_in_prompt_range"] = plot_lbl_hidden

	# Build Plaza Campfire (slim 80% smoke!) and Plaza Lantern
	_send_key(mgr, KEY_F)
	await _record_frames(14)
	player.global_position = Vector3(3.8, 0.05, 2.2)
	cam_rig.call("SnapToTarget")
	await _wait_frames(4)
	_send_key(mgr, KEY_F)
	await _wait_frames(6)

	# Frame C2 showing elevated upper terrace + rear inn/guild chimneys (80% slimmer wispy smoke) + central stairs + recessed canal & bridge!
	player.global_position = Vector3(-0.6, 0.05, -0.7)
	cam_rig.call("SnapToTarget")
	await _wait_frames(18)
	await _snap_still("C2_town_terrace_and_subtle_smoke.png")
	await _record_frames(14)

	# Also cross the recessed canal stone footbridge!
	player.global_position = Vector3(-3.4, 0.05, 1.8)
	cam_rig.call("SnapToTarget")
	await _hold_move_key(KEY_A, 30, true, false)
	metrics["town_canal_bridge_x"] = player.global_position.x

	# =========================================================================
	# 4. STARTER TOWN [5] NIGHT: Real Midnight Lighting + Clean Foreground DoF + Wispy Campfire Smoke -> C3!
	# =========================================================================
	player.global_position = Vector3(-0.8, 0.05, 1.65)
	cam_rig.call("SnapToTarget")
	_send_key(mgr, KEY_5) # Switch to True Midnight Night!
	await _record_frames(24)
	await _snap_still("C3_town_night_and_clean_dof.png")
	await _record_frames(16)

	# Switch back to Golden Hour and transition East -> 03_frontier_plains!
	_send_key(mgr, KEY_5)
	await _wait_frames(4)
	player.global_position = Vector3(10.0, 0.05, 0.5)
	cam_rig.call("SnapToTarget")
	await _hold_move_key(KEY_D, 24, true, true)
	await _wait_transition(mgr, true, 36)
	await _record_frames(10)

	# =========================================================================
	# 5. FRONTIER PLAINS: Clear Pebble Lake + Walkable Wooden Pier + High-Ground Ruins Portal Plateau -> C4!
	# =========================================================================
	# Light central campfire briefly to show slim wispy field campfire smoke
	player.global_position = Vector3(-6.4, 0.05, 2.5)
	cam_rig.call("SnapToTarget")
	await _wait_frames(4)
	_send_key(mgr, KEY_F)
	await _record_frames(10)

	# Collect Hidden Forest Relic so we can activate the elevated Ruins Portal!
	player.global_position = Vector3(-12.4, 0.05, -9.2)
	cam_rig.call("SnapToTarget")
	await _wait_frames(4)
	_send_key(mgr, KEY_F)
	await _wait_frames(6)

	# Walk out onto the Lake Wooden Pier/Dock (x=4.4 -> 8.2, z=6.6) using REAL KEY_D over the crystal lake!
	player.global_position = Vector3(4.5, 0.05, 6.6)
	cam_rig.call("SnapToTarget")
	await _wait_frames(10)
	var max_pier_y := 0.0
	var ev_pd := InputEventKey.new()
	ev_pd.keycode = KEY_D
	ev_pd.physical_keycode = KEY_D
	ev_pd.pressed = true
	Input.parse_input_event(ev_pd)
	for pi in range(34):
		await _record_frames(1)
		if player.global_position.y > max_pier_y:
			max_pier_y = player.global_position.y
	var ev_pdu := InputEventKey.new()
	ev_pdu.keycode = KEY_D
	ev_pdu.physical_keycode = KEY_D
	ev_pdu.pressed = false
	Input.parse_input_event(ev_pdu)
	metrics["plains_pier_peak_y"] = max_pier_y
	metrics["plains_pier_end_x"] = player.global_position.x
	await _record_frames(10)
	var c4_lake := await _grab_viewport()
	c4_lake.save_png(stills_dir + "/C4a_plains_lake_dock.png")

	# Climb the 5-step Ruins Plateau Stone Stairs (y=0.0 -> +0.90m) using REAL KEY_W input!
	player.global_position = Vector3(11.0, 0.05, -4.6)
	cam_rig.call("SnapToTarget")
	await _record_frames(8)
	await _hold_move_key(KEY_W, 42, true, false)
	metrics["plains_ruins_plateau_y"] = player.global_position.y

	# Activate pixelfx Ancient Ruins Portal atop the y=+0.90m stone plateau!
	player.global_position = Vector3(11.6, 0.92, -9.4)
	cam_rig.call("SnapToTarget")
	await _record_frames(6)
	_send_key(mgr, KEY_F)
	await _record_frames(22)
	var c4_plateau := await _grab_viewport()
	c4_plateau.save_png(stills_dir + "/C4b_plains_ruins_plateau.png")

	_save_side_by_side(c4_lake, c4_plateau, "C4_plains_lake_dock_and_plateau.png", 960, 540)

	# Finale: Show restored bold Q Whirlwind + hit sparks against PlainsSlime_01 right on the open plains!
	player.global_position = Vector3(-3.6, 0.05, 3.2)
	cam_rig.call("SnapToTarget")
	await _set_player_facing(true)
	await _record_frames(6)
	_send_key(caster, KEY_J)
	await _record_frames(12)
	_send_key(caster, KEY_Q)
	await _record_frames(24)

	metrics["total_recorded_frames"] = rec_frame_idx
	metrics["recorded_duration_sec"] = float(rec_frame_idx) / 30.0

	var f := FileAccess.open(out_root + "/v3_metrics.json", FileAccess.WRITE)
	if f != null:
		f.store_string(JSON.stringify(metrics, "  "))
		f.close()

	print("[DONE] V3 Cleanup recorded ", rec_frame_idx, " frames (", float(rec_frame_idx) / 30.0, "s) and captured C1~C5.")
	quit(0)
