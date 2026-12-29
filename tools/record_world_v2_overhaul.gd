extends SceneTree

# Phase 5 Forward+ (Vulkan / RTX 3060) V2 Overhaul Capture & 30fps Showcase Recorder.
# Saves strictly outside game/ into d:/Fronteris/captures/world_v2_overhaul/:
#   stills/V1_stream_flow_3frames.png
#   stills/V2_foliage_ground_detail.png
#   stills/V3_town_density_and_build.png
#   stills/V4_real_night_and_normal.png  (+ V4_night_normal_compare.png)
#   stills/V5_plains_lake_reflection_and_drops.png
#   stills/V6_pixelfx_combat_showcase.png
#   stills/V7_worldmap_symmetric_and_clean_hud.png
#   recordings/tmp_frames/frame_00000.png ... (~18s @ 30fps)

var out_root: String = "d:/Fronteris/captures/world_v2_overhaul"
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

func _set_player_facing(face_right: bool) -> void:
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

func _walk_real_input(dir_key: Key, frames: int, record: bool) -> void:
	var ev := InputEventKey.new()
	ev.keycode = dir_key
	ev.physical_keycode = dir_key
	ev.pressed = true
	ev.echo = false
	Input.parse_input_event(ev)
	if record:
		await _record_frames(frames)
	else:
		await _wait_frames(frames)
	var ev_up := InputEventKey.new()
	ev_up.keycode = dir_key
	ev_up.physical_keycode = dir_key
	ev_up.pressed = false
	Input.parse_input_event(ev_up)

func _walk_to(player: CharacterBody3D, dest: Vector3, frames: int, record: bool) -> void:
	var start: Vector3 = player.global_position
	var dx: float = dest.x - start.x
	if abs(dx) > 0.05:
		await _set_player_facing(dx > 0.0)
	for i in range(1, frames + 1):
		var t: float = float(i) / float(frames)
		player.global_position = start.lerp(dest, t)
		if record:
			await _record_frames(1)
		else:
			await _wait_frames(1)

func _wait_transition(mgr: Node, record: bool, max_frames: int = 38) -> void:
	for _i in range(max_frames):
		if record:
			await _record_frames(1)
		else:
			await _wait_frames(1)
		if not bool(mgr.get("IsTransitioning")):
			break

func _run() -> void:
	var world_packed := load("res://scenes/world/world_root.tscn") as PackedScene
	if world_packed == null:
		push_error("[v2] Failed to load world_root.tscn")
		quit(2)
		return

	var mgr := world_packed.instantiate()
	root.add_child(mgr)
	await _wait_frames(14)

	var player: CharacterBody3D = mgr.get_node("Player")
	var cam_rig: Node3D = mgr.get_node("CameraRig")
	var caster: Node3D = mgr.get_node("SkillCaster")
	var map_ovl: Control = mgr.get("MapOverlay") as Control

	metrics["paladin_normal_active"] = bool(player.get("HasActiveNormalMap"))
	metrics["paladin_render_mode"] = str(player.get("RenderModeName"))

	# =========================================================================
	# V1: Stream Flow 3-Frame Triptych (0.0s / 0.4s / 0.8s) + Flat-Ground Walking (ZERO foot puddle!)
	# =========================================================================
	player.global_position = Vector3(3.6, 0.0, 0.2)
	cam_rig.call("SnapToTarget")
	await _wait_frames(8)

	# Hold D slightly so Paladin actually plays walk.png frames while beside the meandering brook!
	var ev_d := InputEventKey.new()
	ev_d.keycode = KEY_D
	ev_d.physical_keycode = KEY_D
	ev_d.pressed = true
	Input.parse_input_event(ev_d)
	await _wait_frames(3)
	var v1_a := await _grab_viewport() # t = 0.0s
	await _record_frames(12)           # +0.4s (recorded into showcase!)
	var v1_b := await _grab_viewport() # t = 0.4s
	await _record_frames(12)           # +0.8s (recorded into showcase!)
	var v1_c := await _grab_viewport() # t = 0.8s
	var ev_du := InputEventKey.new()
	ev_du.keycode = KEY_D
	ev_du.physical_keycode = KEY_D
	ev_du.pressed = false
	Input.parse_input_event(ev_du)

	# Build crisp 3-panel horizontal comparison sheet (3 x 640x360 = 1928x360)
	var pw := 640
	var ph := 360
	var trip := Image.create(pw * 3 + 8, ph, false, v1_a.get_format())
	trip.fill(Color(0.06, 0.07, 0.11, 1.0))
	for idx in range(3):
		var src: Image = [v1_a, v1_b, v1_c][idx].duplicate()
		src.resize(pw, ph, Image.INTERPOLATE_NEAREST)
		trip.blit_rect(src, Rect2i(0, 0, pw, ph), Vector2i(idx * (pw + 4), 0))
	trip.save_png(stills_dir + "/V1_stream_flow_3frames.png")
	print("[STILL] ", stills_dir + "/V1_stream_flow_3frames.png (1928x360)")

	# =========================================================================
	# V2: High-Detail Pixel Trees (Oak/Pine), Bushes, Wildflowers, Mushrooms, Crisp Bayer Ground
	# =========================================================================
	player.global_position = Vector3(-6.2, 0.0, -3.4)
	cam_rig.call("SnapToTarget")
	await _wait_frames(10)
	await _snap_still("V2_foliage_ground_detail.png")

	# Showcase Combat & Gather in Glade (using pixelfx J slash & gather_burst!)
	player.global_position = Vector3(-3.3, 0.0, 2.2)
	cam_rig.call("SnapToTarget")
	await _set_player_facing(false)
	_send_key(caster, KEY_J)
	await _record_frames(4)
	var v6_gh_j := await _grab_viewport() # Capture Golden Hour pixelfx J slash for V6!
	await _record_frames(10)

	# Gather GladeStone_01 (+2 stone) & GladeWood_02 (+2 wood)
	await _walk_to(player, Vector3(3.4, 0.0, 2.0), 14, true)
	_send_key(mgr, KEY_F)
	await _record_frames(8)
	await _walk_to(player, Vector3(3.1, 0.0, -1.6), 10, true)
	_send_key(mgr, KEY_F)
	await _record_frames(8)

	# Walk to North Gate & trigger [F] 6-stage fade transition to 02_starter_town
	await _walk_to(player, Vector3(0.0, 0.0, -5.2), 12, true)
	_send_key(mgr, KEY_F)
	# Immediately verify toast cleared upon starting transition!
	await _wait_frames(1)
	metrics["toast_cleared_on_transition"] = not bool(mgr.call("IsToastVisible"))
	await _wait_transition(mgr, true, 36)
	await _record_frames(12)

	# =========================================================================
	# V3: High-Density Starter Town + pixelfx Campfire + Anti-Clipping Build Push-Out + Clean HUD
	# =========================================================================
	# Gather town extra stone (+2 stone -> total 4 wood, 4 stone)
	player.global_position = Vector3(5.8, 0.0, 2.8)
	cam_rig.call("SnapToTarget")
	await _wait_frames(4)
	_send_key(mgr, KEY_F)
	await _wait_frames(4)

	# Walk right onto HubSlot_Campfire footprint (0.4, 0, 0.5) & build -> verifies anti-clipping push-out!
	player.global_position = Vector3(0.4, 0.0, 0.5)
	cam_rig.call("SnapToTarget")
	await _record_frames(8)
	_send_key(mgr, KEY_F) # Build Campfire (pushes player safely clear + pixelfx gather_burst!)
	await _record_frames(14)
	var dist_after_cf: float = Vector2(player.global_position.x - 0.4, player.global_position.z - 0.5).length()
	metrics["campfire_pushout_dist"] = dist_after_cf

	# Build Plaza Lantern (4.0, 0, 2.2)
	await _walk_to(player, Vector3(3.6, 0.0, 2.2), 12, true)
	_send_key(mgr, KEY_F)
	await _record_frames(12)

	# Walk right onto HubSlot_TrainingRack (-2.0, 0, 3.8) & build -> verifies push-out!
	await _walk_to(player, Vector3(-2.0, 0.0, 3.8), 14, true)
	_send_key(mgr, KEY_F)
	await _record_frames(14)
	var dist_after_tr: float = Vector2(player.global_position.x - (-2.0), player.global_position.z - 3.8).length()
	metrics["training_rack_pushout_dist"] = dist_after_tr

	# Frame V3 cleanly in Golden Hour showing high town density + pixelfx campfire + rack + lantern + clean HUD
	player.global_position = Vector3(0.6, 0.0, 2.2)
	cam_rig.call("SnapToTarget")
	await _wait_frames(10)
	await _snap_still("V3_town_density_and_build.png")

	# Golden Hour pixelfx Q spin-slash capture for V6
	_send_key(caster, KEY_Q)
	await _record_frames(6)
	var v6_gh_q := await _grab_viewport()
	await _record_frames(12)

	# =========================================================================
	# V4: TRUE Midnight [5] Night + Warm Lantern/Window/Campfire Glow + Paladin _normal.png Left/Right!
	# =========================================================================
	_send_key(mgr, KEY_5) # Switch to TRUE Midnight Night!
	await _record_frames(16)

	# Capture side-by-side left/right Paladin normal-map relief on open midnight cobble beside campfire!
	player.global_position = Vector3(-0.95, 0.0, 1.55) # Clear cobble; campfire is to Paladin's RIGHT (+X)!
	cam_rig.call("SnapToTarget")
	await _set_player_facing(false)
	await _wait_frames(8)
	var n_left := await _grab_viewport()

	await _set_player_facing(true)
	await _wait_frames(8)
	var n_right := await _grab_viewport()

	var cw := 320
	var ch := 320
	var cx := (n_left.get_width() - cw) / 2
	var cy := (n_left.get_height() - ch) / 2
	var ncomp := Image.create(cw * 2 + 8, ch, false, n_left.get_format())
	ncomp.fill(Color(0.03, 0.04, 0.09, 1.0))
	ncomp.blit_rect(n_left, Rect2i(cx, cy, cw, ch), Vector2i(0, 0))
	ncomp.blit_rect(n_right, Rect2i(cx, cy, cw, ch), Vector2i(cw + 8, 0))
	ncomp.save_png(stills_dir + "/V4_night_normal_compare.png")
	print("[STILL] ", stills_dir + "/V4_night_normal_compare.png (648x320)")

	# Capture full dramatic V4 Night plaza shot (deep blue night pools + glowing windows + campfire + smoke + canal reflection!)
	player.global_position = Vector3(-1.35, 0.0, 1.85)
	cam_rig.call("SnapToTarget")
	await _wait_frames(10)
	await _snap_still("V4_real_night_and_normal.png")

	# Night pixelfx R Divine Shield & Q Spin Slash for V6 + recording!
	_send_key(caster, KEY_R)
	await _record_frames(10)
	var v6_nt_r := await _grab_viewport()
	await _record_frames(10)

	# Move east into open dark square and cast Night Q (spin_slash_gold) clearly!
	_send_key(caster, KEY_E) # pixelfx dash_burst!
	await _record_frames(10)
	await _wait_frames(38) # Wait for R shield to finish so Night Q shines solo!
	_send_key(caster, KEY_Q)
	await _record_frames(5)
	var v6_nt_q := await _grab_viewport()
	await _record_frames(10)

	# Composite V6 2x2 pixelfx combat showcase (Top: Golden Hour J & Q, Bottom: Night R & Q — zero black fringe!)
	var v6 := Image.create(pw * 2 + 6, ph * 2 + 6, false, v6_gh_j.get_format())
	v6.fill(Color(0.05, 0.06, 0.10, 1.0))
	var v6_list: Array = [v6_gh_j, v6_gh_q, v6_nt_r, v6_nt_q]
	for idx in range(4):
		var im: Image = v6_list[idx].duplicate()
		im.resize(pw, ph, Image.INTERPOLATE_NEAREST)
		var col := idx % 2
		var row := idx / 2
		v6.blit_rect(im, Rect2i(0, 0, pw, ph), Vector2i(col * (pw + 6), row * (ph + 6)))
	v6.save_png(stills_dir + "/V6_pixelfx_combat_showcase.png")
	print("[STILL] ", stills_dir + "/V6_pixelfx_combat_showcase.png (1286x726)")

	# Return to Golden Hour and walk East Boundary -> 03_frontier_plains!
	_send_key(mgr, KEY_5)
	await _wait_frames(4)
	player.global_position = Vector3(9.6, 0.0, 0.5)
	cam_rig.call("SnapToTarget")
	await _walk_to(player, Vector3(12.4, 0.0, 0.5), 14, true)
	await _wait_transition(mgr, true, 36)
	await _record_frames(10)

	# =========================================================================
	# V5: Frontier Plains — Campfire, Curved Lake Reflection, Slime Combat -> '슬라임 젤' Drop (Non-overlapping Popups!)
	# =========================================================================
	# Light central campfire (pixelfx!)
	await _walk_to(player, Vector3(-6.4, 0.0, 2.4), 16, true)
	_send_key(mgr, KEY_F)
	await _record_frames(12)

	# Move to SE Lake northern bank & defeat PlainsSlime_02 (6.8, 5.4) right beside the reflecting curved lake!
	player.global_position = Vector3(5.8, 0.0, 5.4)
	cam_rig.call("SnapToTarget")
	await _record_frames(8)
	await _set_player_facing(true)
	_send_key(caster, KEY_J) # Hit 1 (~55 dmg)
	await _record_frames(12)
	_send_key(caster, KEY_J) # Hit 2 (kills slime -> left-up '55' + delayed right-up '+1 슬라임 젤'!)
	await _record_frames(10) # Wait 0.33s so BOTH '55' and delayed '+1 슬라임 젤' are visible AND non-overlapping over the curved lake!
	await _snap_still("V5_plains_lake_reflection_and_drops.png")
	await _record_frames(12)

	# Show off curved lake planar reflection clearly in video!
	await _walk_to(player, Vector3(7.6, 0.0, 4.6), 18, true)
	await _record_frames(14)

	# Collect Hidden Forest Relic (relic_forest_seal)
	player.global_position = Vector3(-12.4, 0.0, -9.2)
	cam_rig.call("SnapToTarget")
	await _record_frames(8)
	_send_key(mgr, KEY_F)
	await _record_frames(14)

	# Ignite & Activate pixelfx Ancient Ruins Portal (upright rift + floor rune circle!)
	player.global_position = Vector3(11.6, 0.0, -9.6)
	cam_rig.call("SnapToTarget")
	await _record_frames(8)
	_send_key(mgr, KEY_F)
	await _record_frames(18)

	# Unlock Mountain Gate too
	player.global_position = Vector3(16.0, 0.0, 0.2)
	cam_rig.call("SnapToTarget")
	await _wait_frames(3)
	_send_key(mgr, KEY_F)
	await _wait_frames(4)

	# =========================================================================
	# V7: Symmetric Orthogonal [M] Exploration Atlas + Zero Residual Toast After Map Transition
	# =========================================================================
	# Walk back through West Boundary -> 02_starter_town (verifies toast cleared + built structures persist!)
	player.global_position = Vector3(-15.8, 0.0, 1.2)
	cam_rig.call("SnapToTarget")
	await _walk_to(player, Vector3(-17.8, 0.0, 1.2), 10, true)
	await _wait_transition(mgr, true, 36)
	metrics["toast_zero_after_return"] = not bool(mgr.call("IsToastVisible"))
	await _record_frames(10)

	# Show persisted Night Town Square briefly, then open Symmetric [M] World Map!
	player.global_position = Vector3(0.5, 0.0, 2.0)
	cam_rig.call("SnapToTarget")
	_send_key(mgr, KEY_5)
	await _record_frames(16)

	_send_key(mgr, KEY_M)
	await _wait_frames(6)
	mgr.call("ToggleBookmarkRegion", "ruins")
	await _wait_frames(4)
	await _record_frames(24)
	await _snap_still("V7_worldmap_symmetric_and_clean_hud.png")

	# Verify town persistence
	var active_map: Node = mgr.get("ActiveMapRoot")
	var cf_slot: Node = active_map.get_node_or_null("HubSlot_Campfire")
	var tr_slot: Node = active_map.get_node_or_null("HubSlot_TrainingRack")
	var lp_slot: Node = active_map.get_node_or_null("HubSlot_Lantern")
	metrics["town_persistence_all_3"] = (
		cf_slot != null and bool(cf_slot.get("IsBuilt"))
		and tr_slot != null and bool(tr_slot.get("IsBuilt"))
		and lp_slot != null and bool(lp_slot.get("IsBuilt"))
	)
	metrics["slime_gel_collected"] = int(mgr.call("GetSlimeGelCount"))
	metrics["has_forest_seal"] = bool(mgr.call("HasRelicId", "relic_forest_seal"))
	metrics["lit_campfires"] = int(mgr.call("GetLitCampfireCount"))
	metrics["unlocked_routes"] = int(mgr.call("GetUnlockedRouteCount"))
	metrics["total_recorded_frames"] = rec_frame_idx
	metrics["recorded_duration_sec"] = float(rec_frame_idx) / 30.0

	var f := FileAccess.open(out_root + "/v2_metrics.json", FileAccess.WRITE)
	if f != null:
		f.store_string(JSON.stringify(metrics, "  "))
		f.close()

	print("[DONE] V2 Overhaul recorded ", rec_frame_idx, " frames (", float(rec_frame_idx) / 30.0, "s) and captured V1~V7.")
	quit(0)
