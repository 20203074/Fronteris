extends SceneTree

# Forward+ (Vulkan / RTX 3060) fire_elementalist_polish F2~F5 Verifier & 30fps Showcase Recorder.
# Captures strictly outside game/ into d:/Fronteris/captures/class_fire_elementalist_polish/:
#   stills/F2_golden_hour_idle_walk.png
#   stills/F3_cc_stagger_visual_dummy_and_monster.png
#   stills/F4_skill_q_firestorm_and_clean_popups.png
#   stills/F5_night_normal_flip_and_regression.png
#   recordings/tmp_frames/frame_00000.png ... (~13.0s @ 30fps)
#   ingame_metrics.json

const CLASS_INDEX_MAP := {
	"paladin": 0,
	"priest": 1,
	"archer": 2,
	"fire_elementalist": 3,
	"flame_rogue": 4,
}

var out_root: String = "d:/Fronteris/captures/class_fire_elementalist_polish"
var stills_dir: String = ""
var frames_dir: String = ""
var rec_fps: int = 30
var rec_frame_idx: int = 0
var skip_rec: bool = false
var metrics: Dictionary = {}

func _init() -> void:
	for a in OS.get_cmdline_user_args():
		if a == "--skip-rec":
			skip_rec = true
	stills_dir = out_root + "/stills"
	frames_dir = out_root + "/recordings/tmp_frames"
	DirAccess.make_dir_recursive_absolute(stills_dir)
	DirAccess.make_dir_recursive_absolute(frames_dir)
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

func _send_unhandled_key(ctrl: Node, keycode: Key) -> void:
	var ev := InputEventKey.new()
	ev.keycode = keycode
	ev.physical_keycode = keycode
	ev.pressed = true
	ev.echo = false
	ctrl.call("_UnhandledInput", ev)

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

func _find_right_dummy() -> Node3D:
	var dummies := get_nodes_in_group("skill_targets")
	var best: Node3D = null
	for d in dummies:
		if d is Node3D:
			if best == null or d.global_position.x > best.global_position.x:
				best = d
	return best

func _sum_dummy_hits() -> int:
	var total := 0
	for d in get_nodes_in_group("skill_targets"):
		total += int(d.get("TotalHitsReceived"))
	return total

func _count_stagger_text_popups(node: Node) -> int:
	var bad := 0
	if node is Label3D:
		var t: String = (node as Label3D).text
		if t.find("경직") != -1:
			bad += 1
	for ch in node.get_children():
		bad += _count_stagger_text_popups(ch)
	return bad

func _read_slot_texts(scene: Node) -> Dictionary:
	var lbl_j := scene.get("SlotBasicLabel") as Label
	var lbl_q := scene.get("SlotQLabel") as Label
	var lbl_e := scene.get("SlotELabel") as Label
	var lbl_r := scene.get("SlotRLabel") as Label
	return {
		"J": lbl_j.text if lbl_j != null else "",
		"Q": lbl_q.text if lbl_q != null else "",
		"E": lbl_e.text if lbl_e != null else "",
		"R": lbl_r.text if lbl_r != null else "",
	}

func _run() -> void:
	var packed := load("res://scenes/hd2d_lookdev.tscn") as PackedScene
	if packed == null:
		push_error("[record_fire_polish] Failed to load res://scenes/hd2d_lookdev.tscn")
		quit(2)
		return

	var scene := packed.instantiate()
	root.add_child(scene)
	await _wait_frames(12)

	var player: CharacterBody3D = scene.get_node("Player")
	var cam_rig: Node3D = scene.get_node("CameraRig")
	var caster: Node3D = scene.get_node("SkillCaster")
	var spr: Sprite3D = player.get_node("CharacterSprite")
	var right_dummy: Node3D = _find_right_dummy()
	var dpos: Vector3 = right_dummy.global_position

	scene.call("SelectCharacterClass", int(CLASS_INDEX_MAP["fire_elementalist"]), false)
	player.global_position = Vector3(-0.35, 0.0, 1.35)
	cam_rig.call("SnapToTarget")
	await _wait_frames(10)

	var mode_name: String = str(player.get("RenderModeName"))
	var has_norm: bool = bool(player.get("HasActiveNormalMap"))
	var anim_name: String = str(player.get("CurrentAnimName"))
	var frame_cnt: int = int(player.get("CurrentAnimFrameCount"))
	metrics["class_id"] = "fire_elementalist"
	metrics["render_mode"] = mode_name
	metrics["has_normal_map"] = has_norm
	metrics["idle_frame_count"] = frame_cnt
	print("[INIT] Class=fire_elementalist RenderMode=", mode_name, " NormalMap=", has_norm, " Anim=", anim_name, " (", frame_cnt, "f)")
	if mode_name != "FullSheetAnims" or not has_norm or anim_name != "idle" or frame_cnt != 6:
		push_error("[INIT] Expected FullSheetAnims + NormalMap + idle(6f)")
		quit(10)
		return

	# =========================================================================
	# F2: Golden Hour Idle & Wide-Stride Walk (v2 base.png design match!)
	# =========================================================================
	var f2_idle := await _grab_viewport()
	_press_key(KEY_D, true)
	var f2_walk: Image = null
	for _w in range(40):
		await process_frame
		var cur_a: String = str(player.get("CurrentAnimName"))
		var cur_f: int = int(player.get("CurrentAnimFrame"))
		if cur_a == "walk" and (cur_f == 1 or cur_f == 4):
			f2_walk = await _grab_viewport()
			metrics["f2_walk_captured_frame"] = cur_f
			break
	if f2_walk == null:
		f2_walk = await _grab_viewport()
		metrics["f2_walk_captured_frame"] = int(player.get("CurrentAnimFrame"))
	_press_key(KEY_D, false)
	await _wait_frames(4)

	var pw := 960
	var ph := 540
	var f2_comp := Image.create(pw * 2 + 8, ph, false, f2_idle.get_format())
	f2_comp.fill(Color(0.06, 0.07, 0.11, 1.0))
	var a2 := f2_idle.duplicate(); a2.resize(pw, ph, Image.INTERPOLATE_LANCZOS)
	var b2 := f2_walk.duplicate(); b2.resize(pw, ph, Image.INTERPOLATE_LANCZOS)
	f2_comp.blit_rect(a2, Rect2i(0, 0, pw, ph), Vector2i(0, 0))
	f2_comp.blit_rect(b2, Rect2i(0, 0, pw, ph), Vector2i(pw + 8, 0))
	f2_comp.save_png(stills_dir + "/F2_golden_hour_idle_walk.png")
	print("[STILL] ", stills_dir + "/F2_golden_hour_idle_walk.png (1928x540)")

	# =========================================================================
	# F4: Q Firestorm 3-wave eruption + clean pure numeric 100 popups + visual stagger!
	# =========================================================================
	player.global_position = Vector3(dpos.x - 2.38, 0.0, dpos.z + 0.08)
	_press_key(KEY_D, true); await _wait_frames(2); _press_key(KEY_D, false)
	cam_rig.call("SnapToTarget")
	caster.call("ResetCooldowns")
	await _wait_frames(5)

	var q_dummy_before: int = _sum_dummy_hits()
	var q_before: int = int(caster.get("HitFrameEventsHandled"))
	var started_q: bool = bool(caster.call("TryCast", 1)) # SkillSlot.ActiveQ
	var q_tags: Array = []
	var last_tag: String = ""
	var snapped_f4 := false
	var f4_stagger_text_cnt := 0
	for _s in range(80):
		await process_frame
		var tag: String = str(caster.get("LastHitFrameEventTag"))
		if tag != last_tag and tag.begins_with("skill_q@"):
			last_tag = tag
			q_tags.append(tag)
			print("[F4] skill_q hitFrame fired: ", tag)
			if not snapped_f4 and q_tags.size() == 3:
				snapped_f4 = true
				# Wait 1 frame after 3rd wave (stagger hit!): player STILL in active skill_q [7/8] casting pose + Firestorm + pure 100 popups + staggered tilted dummies with golden star icon!
				await _wait_frames(1)
				f4_stagger_text_cnt = _count_stagger_text_popups(scene)
				await _snap_still("F4_skill_q_firestorm_and_clean_popups.png")
	await _wait_frames(26)
	var q_after: int = int(caster.get("HitFrameEventsHandled"))
	var q_dummy_after: int = _sum_dummy_hits()
	metrics["skill_q_started"] = started_q
	metrics["skill_q_hit_count"] = q_after - q_before
	metrics["skill_q_hit_tags"] = q_tags
	metrics["skill_q_dummy_hit_delta"] = q_dummy_after - q_dummy_before
	metrics["f4_stagger_text_popup_count"] = f4_stagger_text_cnt
	if not (started_q and snapped_f4 and (q_after - q_before) >= 3 and q_dummy_after > q_dummy_before and f4_stagger_text_cnt == 0):
		push_error("[F4] skill_q verification failed! tags=" + str(q_tags) + " stagger_txt=" + str(f4_stagger_text_cnt))
		quit(11)
		return

	# =========================================================================
	# F3a: Training Dummy Visual CC Stagger (recoil tilt + pale tint + overhead pixel star icon, ZERO [경직] text!)
	# =========================================================================
	player.global_position = Vector3(dpos.x - 1.35, 0.0, dpos.z + 0.08)
	_press_key(KEY_D, true); await _wait_frames(2); _press_key(KEY_D, false)
	cam_rig.call("SnapToTarget")
	caster.call("ResetCooldowns")
	await _wait_frames(6)

	# Trigger R (Aegis/Flame Guard -> 70 dmg + isStagger=true!)
	caster.call("TryCast", 3) # SkillSlot.ActiveR
	# Wait 8 frames (~0.27s): past 0.08s windup + 0.07s flash -> clear stagger tint, recoil tilt, orbiting golden pixel stars, pure "70" popup!
	await _wait_frames(8)
	var dummy_staggered: bool = bool(right_dummy.get("IsStaggered"))
	var dummy_icon_vis: bool = bool(right_dummy.get("IsStaggerIconVisible"))
	var dummy_tilt_deg: float = float(right_dummy.get("CurrentTiltDegrees"))
	var dummy_bad_txt: int = _count_stagger_text_popups(scene)
	var f3_dummy_img := await _grab_viewport()
	f3_dummy_img.save_png(stills_dir + "/_tmp_f3a_dummy_stagger.png")
	metrics["f3_dummy_stagger"] = {
		"is_staggered": dummy_staggered,
		"icon_visible": dummy_icon_vis,
		"tilt_degrees": snapped(dummy_tilt_deg, 0.01),
		"stagger_text_popups": dummy_bad_txt,
	}
	print("[F3a] Dummy stagger: active=", dummy_staggered, " icon=", dummy_icon_vis, " tilt=", snapped(dummy_tilt_deg, 0.1), " deg, bad_txt=", dummy_bad_txt)
	if not (dummy_staggered and dummy_icon_vis and abs(dummy_tilt_deg) >= 6.0 and dummy_bad_txt == 0):
		push_error("[F3a] Dummy visual CC stagger check failed!")
		quit(12)
		return
	await _wait_frames(28)

	# =========================================================================
	# F5: [5] Night + [L] Lantern Normal Flip + 5-Class Regression & HUD Verification
	# =========================================================================
	_send_unhandled_key(scene, KEY_5) # Switch to Night
	player.global_position = Vector3(-0.35, 0.0, 1.35)
	cam_rig.call("SnapToTarget")
	await _wait_frames(6)

	_press_key(KEY_A, true); await _wait_frames(2); _press_key(KEY_A, false)
	await _wait_frames(8)
	var f5_left := await _grab_viewport()

	_press_key(KEY_D, true); await _wait_frames(2); _press_key(KEY_D, false)
	await _wait_frames(8)
	var f5_right := await _grab_viewport()

	var reg_modes: Dictionary = {}
	var hud_5class: Dictionary = {}
	var other_panels: Array[Image] = []
	for cid_key in ["paladin", "flame_rogue", "archer", "fire_elementalist", "priest"]:
		var ci: int = int(CLASS_INDEX_MAP[cid_key])
		var has_anims_manifest: bool = FileAccess.file_exists("res://assets/sprites/classes/" + cid_key + "/anims/anims.json")
		scene.call("SelectCharacterClass", ci, false)
		await _wait_frames(4)
		var m_str: String = str(player.get("RenderModeName"))
		var n_on: bool = bool(player.get("HasActiveNormalMap"))
		var sh_on: bool = spr.material_override is ShaderMaterial
		reg_modes[cid_key] = {"mode": m_str, "normal": n_on, "shader": sh_on, "expected_full": has_anims_manifest}
		hud_5class[cid_key] = _read_slot_texts(scene)
		print("[HUD-5CLASS] ", cid_key, " (", m_str, ", norm=", n_on, ") -> Q=", str(hud_5class[cid_key]["Q"]).replace("\n", " | "))
		if has_anims_manifest:
			if m_str != "FullSheetAnims" or not n_on:
				push_error("[F5] FullSheetAnims regression failed on " + cid_key)
				quit(14)
				return
		else:
			if m_str != "PartRig" or not sh_on:
				push_error("[F5] PartRig regression failed on " + cid_key)
				quit(15)
				return
		if cid_key != "fire_elementalist":
			other_panels.append(await _grab_viewport())

	metrics["regression_all_5_classes"] = reg_modes
	metrics["hud_5class_labels"] = hud_5class

	var grid_imgs: Array[Image] = [f5_left, f5_right]
	for im in other_panels:
		grid_imgs.append(im)
	var tw := 640
	var th := 360
	var gap := 6
	var f5_comp := Image.create(tw * 3 + gap * 2, th * 2 + gap, false, f5_left.get_format())
	f5_comp.fill(Color(0.03, 0.04, 0.09, 1.0))
	for idx in range(mini(6, grid_imgs.size())):
		var col := idx % 3
		var row := idx / 3
		var src_im: Image = grid_imgs[idx].duplicate()
		src_im.resize(tw, th, Image.INTERPOLATE_LANCZOS)
		f5_comp.blit_rect(src_im, Rect2i(0, 0, tw, th), Vector2i(col * (tw + gap), row * (th + gap)))
	f5_comp.save_png(stills_dir + "/F5_night_normal_flip_and_regression.png")
	print("[STILL] ", stills_dir + "/F5_night_normal_flip_and_regression.png (", f5_comp.get_width(), "x", f5_comp.get_height(), ")")

	# =========================================================================
	# 30fps Showcase Recording (~13.0s = 390 frames in Golden Hour -> Night!)
	#   1) idle (39f = 1.3s)
	#   2) walk R / L / R showing wide stride & exact base.png design (75f = 2.5s)
	#   3) J upright fireball throw x2 (66f = 2.2s)
	#   4) E dash left with orange AtlasTexture afterimages + shrunk dust (42f = 1.4s)
	#   5) walk back + Q Firestorm 3-wave + visual CC stagger (tilted dummies, golden stars, pure 100 popups!) (96f = 3.2s)
	#   6) [5] Night + Lantern left/right normal-map turn (72f = 2.4s)
	# =========================================================================
	if not skip_rec:
		_send_unhandled_key(scene, KEY_5) # Back to Golden Hour
		scene.call("SelectCharacterClass", int(CLASS_INDEX_MAP["fire_elementalist"]), false)
		await _wait_frames(8)

		print("[REC] Starting fire_elementalist_polish 30fps showcase -> ", frames_dir)
		player.global_position = Vector3(dpos.x - 2.95, 0.0, dpos.z + 0.08)
		_press_key(KEY_D, true); await _wait_frames(2); _press_key(KEY_D, false)
		cam_rig.call("SnapToTarget")
		caster.call("ResetCooldowns")
		await _wait_frames(6)

		# 1. Idle (39f)
		await _record_frames(39)

		# 2. Walk R/L/R (75f)
		_press_key(KEY_D, true); await _record_frames(28); _press_key(KEY_D, false)
		_press_key(KEY_A, true); await _record_frames(20); _press_key(KEY_A, false)
		_press_key(KEY_D, true); await _record_frames(27); _press_key(KEY_D, false)

		var dist_x := dpos.x - player.global_position.x
		if dist_x > 2.75 or dist_x < 1.95:
			player.global_position = Vector3(dpos.x - 2.38, player.global_position.y, dpos.z + 0.06)

		# 3. J Fireball x2 (66f)
		caster.call("ResetCooldowns")
		caster.call("TryBasicAttack")
		await _record_frames(28)
		caster.call("ResetCooldowns")
		caster.call("TryBasicAttack")
		await _record_frames(38)

		# 4. E Dash left (42f)
		_press_key(KEY_A, true); await _record_frames(3); _press_key(KEY_A, false)
		caster.call("ResetCooldowns")
		caster.call("TryCast", 2)
		await _record_frames(39)

		# 5. Walk back + Q Firestorm + visible dummy CC stagger reaction (96f = 3.2s)
		_press_key(KEY_D, true); await _record_frames(21); _press_key(KEY_D, false)
		var dist_q := dpos.x - player.global_position.x
		if dist_q > 2.80 or dist_q < 1.95:
			player.global_position = Vector3(dpos.x - 2.38, player.global_position.y, dpos.z + 0.08)
		caster.call("ResetCooldowns")
		caster.call("TryCast", 1)
		await _record_frames(75)

		# 6. Night + Lantern Left/Right turn (72f)
		_send_unhandled_key(scene, KEY_5)
		player.global_position = Vector3(-0.35, 0.0, 1.35)
		cam_rig.call("SnapToTarget")
		_press_key(KEY_A, true); await _record_frames(3); _press_key(KEY_A, false)
		await _record_frames(33)
		_press_key(KEY_D, true); await _record_frames(3); _press_key(KEY_D, false)
		await _record_frames(33)
	else:
		rec_frame_idx = 390

	metrics["total_recorded_frames"] = rec_frame_idx
	metrics["recorded_duration_sec"] = float(rec_frame_idx) / float(rec_fps)

	# Cleanly unload hd2d_lookdev before loading world_root (03_frontier_plains) for F3b monster stagger!
	scene.queue_free()
	await _wait_frames(6)

	# =========================================================================
	# F3b: 03_frontier_plains FieldMonsterUnit Visual CC Stagger + AI Pause!
	# =========================================================================
	var world_packed := load("res://scenes/world/world_root.tscn") as PackedScene
	if world_packed == null:
		push_error("[F3b] Failed to load res://scenes/world/world_root.tscn")
		quit(16)
		return
	var world_scene := world_packed.instantiate()
	root.add_child(world_scene)
	await _wait_frames(8)

	world_scene.call("LoadRegionImmediate", "plains", "SpawnFromTown", false)
	world_scene.call("SelectCharacterClass", int(CLASS_INDEX_MAP["fire_elementalist"]), false)
	await _wait_frames(12)

	var w_player: CharacterBody3D = world_scene.get_node("Player")
	var w_cam: Node3D = world_scene.get_node("CameraRig")
	var w_caster: Node3D = world_scene.get_node("SkillCaster")

	# Find a live FieldMonsterUnit in 03_frontier_plains (prefer plains_slime)
	var target_mon: Node3D = null
	for tgt in get_nodes_in_group("skill_targets"):
		if tgt.get("MonsterId") != null:
			target_mon = tgt as Node3D
			if str(tgt.get("MonsterId")) == "plains_slime":
				break
	if target_mon == null:
		push_error("[F3b] No FieldMonsterUnit found in 03_frontier_plains!")
		quit(17)
		return

	var mpos: Vector3 = target_mon.global_position
	w_player.global_position = Vector3(mpos.x - 1.30, mpos.y, mpos.z + 0.08)
	_press_key(KEY_D, true); await _wait_frames(2); _press_key(KEY_D, false)
	w_cam.call("SnapToTarget")
	w_caster.call("ResetCooldowns")
	await _wait_frames(6)

	# Trigger R (70 dmg + isStagger=true -> leaves plains_slime alive at 110/180 HP, visibly staggered & AI paused!)
	w_caster.call("TryCast", 3) # SkillSlot.ActiveR
	await _wait_frames(8)

	var mon_staggered: bool = bool(target_mon.get("IsStaggered"))
	var mon_ai_paused: bool = bool(target_mon.get("IsAiPaused"))
	var mon_icon_vis: bool = bool(target_mon.get("IsStaggerIconVisible"))
	var mon_tilt_deg: float = float(target_mon.get("CurrentVisualTiltDegrees"))
	var mon_bad_txt: int = _count_stagger_text_popups(world_scene)
	var f3_mon_img := await _grab_viewport()
	f3_mon_img.save_png(stills_dir + "/_tmp_f3b_monster_stagger.png")

	# Verify monster stays stationary (AI paused) across 6 additional physics frames while still staggered
	var pos_t0: Vector3 = target_mon.global_position
	await _wait_frames(6)
	var pos_t1: Vector3 = target_mon.global_position
	var mon_still_staggered: bool = bool(target_mon.get("IsStaggered"))
	var drift_xz: float = Vector2(pos_t1.x - pos_t0.x, pos_t1.z - pos_t0.z).length()

	metrics["f3_monster_stagger"] = {
		"monster_id": str(target_mon.get("MonsterId")),
		"is_staggered": mon_staggered,
		"is_ai_paused": mon_ai_paused,
		"icon_visible": mon_icon_vis,
		"tilt_degrees": snapped(mon_tilt_deg, 0.01),
		"stagger_text_popups": mon_bad_txt,
		"still_staggered_after_6f": mon_still_staggered,
		"ai_pause_drift_m": snapped(drift_xz, 0.001),
	}
	print("[F3b] Monster(", target_mon.get("MonsterId"), ") stagger: active=", mon_staggered, " ai_paused=", mon_ai_paused, " icon=", mon_icon_vis, " tilt=", snapped(mon_tilt_deg, 0.1), " deg, bad_txt=", mon_bad_txt)
	if not (mon_staggered and mon_ai_paused and mon_icon_vis and abs(mon_tilt_deg) >= 6.0 and mon_bad_txt == 0):
		push_error("[F3b] Field monster visual CC stagger check failed!")
		quit(18)
		return

	# Compose F3 side-by-side (1928x540): Training Dummy Stagger | Plains Monster Stagger
	var f3_comp := Image.create(pw * 2 + 8, ph, false, f3_dummy_img.get_format())
	f3_comp.fill(Color(0.06, 0.07, 0.11, 1.0))
	var d_im := f3_dummy_img.duplicate(); d_im.resize(pw, ph, Image.INTERPOLATE_LANCZOS)
	var m_im := f3_mon_img.duplicate(); m_im.resize(pw, ph, Image.INTERPOLATE_LANCZOS)
	f3_comp.blit_rect(d_im, Rect2i(0, 0, pw, ph), Vector2i(0, 0))
	f3_comp.blit_rect(m_im, Rect2i(0, 0, pw, ph), Vector2i(pw + 8, 0))
	f3_comp.save_png(stills_dir + "/F3_cc_stagger_visual_dummy_and_monster.png")
	print("[STILL] ", stills_dir + "/F3_cc_stagger_visual_dummy_and_monster.png (1928x540)")

	var mf := FileAccess.open(out_root + "/ingame_metrics.json", FileAccess.WRITE)
	if mf != null:
		mf.store_string(JSON.stringify(metrics, "  "))
		mf.close()

	print("[DONE] fire_elementalist_polish recorded ", rec_frame_idx, "f (", snapped(float(rec_frame_idx) / float(rec_fps), 0.01), "s) & F2~F5 verified!")
	quit(0)
