extends SceneTree

# Forward+ (Vulkan / RTX 3060) Priest Final Class Showcase & All-5-Classes Complete Verifier.
# Saves strictly outside game/ into d:/Fronteris/captures/class_priest/:
#   stills/S2_golden_hour_idle_walk.png            (1928x540: Golden Hour Idle | Wide-Stride Walk + Priest HUD)
#   stills/S3_attack1_holy_bolt_and_dash.png       (1928x540: [J] Holy Bolt upright cast | [E] Dash afterimage + shrunk dust)
#   stills/S4_skill_q_holy_judgment_and_stagger.png(1280x720: [Q] Holy Judgment 3rd wave + pure numeric popups + staggered dummy)
#   stills/S5_night_normal_flip.png                (1928x540: [5] Night + [L] Lantern Left | Right _normal.png relief)
#   stills/S6_all5_classes_fullsheet_complete.png  (1932x726: ALL 5 starter classes FullSheetAnims + NormalMap=true + HUD!)
#   recordings/tmp_frames/frame_00000.png ...      (~13.2s @ 30fps = ~396 frames)

const CLASS_ORDER := [
	{"id": "paladin", "idx": 0},
	{"id": "priest", "idx": 1},
	{"id": "archer", "idx": 2},
	{"id": "fire_elementalist", "idx": 3},
	{"id": "flame_rogue", "idx": 4},
]

const PRIEST_IDX := 1
const OUT_ROOT := "d:/Fronteris/captures/class_priest"
const STILLS_DIR := "d:/Fronteris/captures/class_priest/stills"
const FRAMES_DIR := "d:/Fronteris/captures/class_priest/recordings/tmp_frames"

var rec_fps: int = 30
var rec_frame_idx: int = 0
var metrics: Dictionary = {}

func _init() -> void:
	DirAccess.make_dir_recursive_absolute(STILLS_DIR)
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

func _save_side_by_side(img_a: Image, img_b: Image, filename: String) -> void:
	var pw := 960
	var ph := 540
	var comp := Image.create(pw * 2 + 8, ph, false, img_a.get_format())
	comp.fill(Color(0.06, 0.07, 0.11, 1.0))
	var a := img_a.duplicate(); a.resize(pw, ph, Image.INTERPOLATE_LANCZOS)
	var b := img_b.duplicate(); b.resize(pw, ph, Image.INTERPOLATE_LANCZOS)
	comp.blit_rect(a, Rect2i(0, 0, pw, ph), Vector2i(0, 0))
	comp.blit_rect(b, Rect2i(0, 0, pw, ph), Vector2i(pw + 8, 0))
	var full := STILLS_DIR + "/" + filename
	comp.save_png(full)
	print("[STILL] ", full, " (", comp.get_width(), "x", comp.get_height(), ")")

func _record_frames(count: int) -> void:
	for _i in range(count):
		await process_frame
		await RenderingServer.frame_post_draw
		var img := root.get_texture().get_image()
		img.save_png(FRAMES_DIR + ("/frame_%05d.png" % rec_frame_idx))
		rec_frame_idx += 1

func _find_right_dummy() -> Node3D:
	var best: Node3D = null
	for d in get_nodes_in_group("skill_targets"):
		if d is Node3D:
			if best == null or d.global_position.x > best.global_position.x:
				best = d
	return best

func _sum_dummy_hits() -> int:
	var total := 0
	for d in get_nodes_in_group("skill_targets"):
		total += int(d.get("TotalHitsReceived"))
	return total

func _scan_popup_texts(node: Node, out_list: Array) -> void:
	if node is Label3D:
		var txt: String = (node as Label3D).text
		if txt != "":
			out_list.append(txt)
	for ch in node.get_children():
		_scan_popup_texts(ch, out_list)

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
		push_error("[record_priest] Failed to load res://scenes/hd2d_lookdev.tscn")
		quit(2)
		return

	var scene := packed.instantiate()
	root.add_child(scene)
	await _wait_frames(12)

	var player: CharacterBody3D = scene.get_node("Player")
	var cam_rig: Node3D = scene.get_node("CameraRig")
	var caster: Node3D = scene.get_node("SkillCaster")
	var right_dummy: Node3D = _find_right_dummy()
	var dpos: Vector3 = right_dummy.global_position

	# Switch to Priest (index 1) & verify FullSheetAnims + NormalMap active
	scene.call("SelectCharacterClass", PRIEST_IDX, false)
	player.global_position = Vector3(-0.35, 0.0, 1.35)
	cam_rig.call("SnapToTarget")
	await _wait_frames(10)

	var mode_name: String = str(player.get("RenderModeName"))
	var has_norm: bool = bool(player.get("HasActiveNormalMap"))
	var anim_name: String = str(player.get("CurrentAnimName"))
	var frame_cnt: int = int(player.get("CurrentAnimFrameCount"))
	metrics["class_id"] = "priest"
	metrics["render_mode"] = mode_name
	metrics["has_normal_map"] = has_norm
	metrics["idle_frame_count"] = frame_cnt
	metrics["priest_hud"] = _read_slot_texts(scene)
	print("[INIT] priest RenderMode=", mode_name, " NormalMap=", has_norm, " Anim=", anim_name, " (", frame_cnt, "f)")
	if mode_name != "FullSheetAnims" or not has_norm or anim_name != "idle" or frame_cnt != 6:
		push_error("[INIT] Expected FullSheetAnims + NormalMap + idle(6f), got " + mode_name + " norm=" + str(has_norm))
		quit(10)
		return

	# =========================================================================
	# S2: Golden Hour Idle | Wide-Stride Walk + Priest HUD
	# =========================================================================
	var s2_idle := await _grab_viewport()
	_press_key(KEY_D, true)
	var s2_walk: Image = null
	for _w in range(42):
		await process_frame
		var cur_a: String = str(player.get("CurrentAnimName"))
		var cur_f: int = int(player.get("CurrentAnimFrame"))
		if cur_a == "walk" and (cur_f == 1 or cur_f == 4):
			s2_walk = await _grab_viewport()
			metrics["s2_walk_captured_frame"] = cur_f
			break
	if s2_walk == null:
		s2_walk = await _grab_viewport()
		metrics["s2_walk_captured_frame"] = int(player.get("CurrentAnimFrame"))
	_press_key(KEY_D, false)
	await _wait_frames(4)
	_save_side_by_side(s2_idle, s2_walk, "S2_golden_hour_idle_walk.png")

	# =========================================================================
	# S3: [J] Holy Bolt upright cast | [E] Dash AtlasTexture afterimage + shrunk dust
	# =========================================================================
	player.global_position = Vector3(dpos.x - 2.60, 0.0, dpos.z + 0.06)
	_press_key(KEY_D, true); await _wait_frames(2); _press_key(KEY_D, false)
	cam_rig.call("SnapToTarget")
	caster.call("ResetCooldowns")
	await _wait_frames(5)

	var dummy_hits_before: int = _sum_dummy_hits()
	var h_before: int = int(caster.get("HitFrameEventsHandled"))
	var started_j: bool = bool(caster.call("TryBasicAttack"))
	var caught_j := false
	var s3_bolt: Image = null
	for _s in range(45):
		await process_frame
		var cur_h: int = int(caster.get("HitFrameEventsHandled"))
		var tag: String = str(caster.get("LastHitFrameEventTag"))
		if cur_h > h_before and tag.begins_with("attack_1@"):
			caught_j = true
			metrics["attack_1_hit_tag"] = tag
			await _wait_frames(3)
			s3_bolt = await _grab_viewport()
			break
	await _wait_frames(22)
	var dummy_hits_after_j: int = _sum_dummy_hits()
	metrics["attack_1_started"] = started_j
	metrics["attack_1_hit_synced"] = caught_j
	metrics["attack_1_dummy_hit_delta"] = dummy_hits_after_j - dummy_hits_before
	if not (started_j and caught_j and dummy_hits_after_j > dummy_hits_before and s3_bolt != null):
		push_error("[S3] attack_1 Holy Bolt hitFrame/damage sync failed!")
		quit(11)
		return

	# [E] Dash left with AtlasTexture afterimages
	player.global_position = Vector3(1.6, 0.0, 1.35)
	_press_key(KEY_A, true); await _wait_frames(2); _press_key(KEY_A, false)
	cam_rig.call("SnapToTarget")
	caster.call("ResetCooldowns")
	await _wait_frames(4)
	var started_e: bool = bool(caster.call("TryCast", 2))
	await _wait_frames(5)
	var s3_dash := await _grab_viewport()
	var used_atlas: int = int(caster.get("LastAfterimageUsedAtlas"))
	metrics["dash_started"] = started_e
	metrics["dash_used_atlas_afterimage"] = (used_atlas == 1)
	if not (started_e and used_atlas == 1):
		push_error("[S3] Dash AtlasTexture afterimage verification failed!")
		quit(12)
		return
	_save_side_by_side(s3_bolt, s3_dash, "S3_attack1_holy_bolt_and_dash.png")
	await _wait_frames(18)

	# =========================================================================
	# S4: [Q] Holy Judgment 3 waves + pure numeric popups (0 [경직] text) + Dummy Visual Stagger!
	# =========================================================================
	player.global_position = Vector3(dpos.x - 2.35, 0.0, dpos.z + 0.08)
	_press_key(KEY_D, true); await _wait_frames(2); _press_key(KEY_D, false)
	cam_rig.call("SnapToTarget")
	caster.call("ResetCooldowns")
	await _wait_frames(5)

	var q_dummy_before: int = _sum_dummy_hits()
	var q_before: int = int(caster.get("HitFrameEventsHandled"))
	var started_q: bool = bool(caster.call("TryCast", 1))
	var q_tags: Array = []
	var last_tag: String = ""
	var snapped_s4 := false
	var observed_popups: Array = []
	var stagger_text_hits := 0
	var s4_dummy_staggered := false
	var s4_dummy_tilt := 0.0
	for _s in range(80):
		await process_frame
		var cur_pops: Array = []
		_scan_popup_texts(scene, cur_pops)
		for ptxt in cur_pops:
			if not observed_popups.has(ptxt):
				observed_popups.append(ptxt)
			if str(ptxt).find("경직") >= 0:
				stagger_text_hits += 1
		var tag: String = str(caster.get("LastHitFrameEventTag"))
		if tag != last_tag and tag.begins_with("skill_q@"):
			last_tag = tag
			q_tags.append(tag)
			print("[S4] priest skill_q hitFrame fired: ", tag)
			if not snapped_s4 and q_tags.size() == 3:
				snapped_s4 = true
				await _wait_frames(3)
				s4_dummy_staggered = bool(right_dummy.get("IsStaggered"))
				var tilt_v = right_dummy.get("CurrentTiltDegrees")
				s4_dummy_tilt = float(tilt_v) if tilt_v != null else 0.0
				metrics["skill_q_dummy_icon_visible"] = bool(right_dummy.get("IsStaggerIconVisible"))
				var s4_img := await _grab_viewport()
				s4_img.save_png(STILLS_DIR + "/S4_skill_q_holy_judgment_and_stagger.png")
				print("[STILL] ", STILLS_DIR + "/S4_skill_q_holy_judgment_and_stagger.png (1280x720) | dummy_staggered=", s4_dummy_staggered, " tilt=", snapped(s4_dummy_tilt, 0.01))
	await _wait_frames(20)
	var q_after: int = int(caster.get("HitFrameEventsHandled"))
	var q_dummy_after: int = _sum_dummy_hits()
	metrics["skill_q_started"] = started_q
	metrics["skill_q_hit_count"] = q_after - q_before
	metrics["skill_q_hit_tags"] = q_tags
	metrics["skill_q_dummy_hit_delta"] = q_dummy_after - q_dummy_before
	metrics["skill_q_observed_popups"] = observed_popups
	metrics["skill_q_stagger_text_count"] = stagger_text_hits
	metrics["skill_q_dummy_staggered"] = s4_dummy_staggered
	metrics["skill_q_dummy_tilt_deg"] = snapped(s4_dummy_tilt, 0.01)
	if not (started_q and snapped_s4 and (q_after - q_before) >= 3 and q_dummy_after > q_dummy_before and stagger_text_hits == 0 and s4_dummy_staggered):
		push_error("[S4] Holy Judgment + Stagger CC verification failed! tags=" + str(q_tags) + " staggered=" + str(s4_dummy_staggered) + " text_hits=" + str(stagger_text_hits))
		quit(13)
		return

	# =========================================================================
	# S5: [5] Night + [L] Lantern Normal-Map Left | Right Flip
	# =========================================================================
	_send_unhandled_key(scene, KEY_5) # Switch to Night
	player.global_position = Vector3(-0.35, 0.0, 1.35)
	cam_rig.call("SnapToTarget")
	await _wait_frames(6)
	_press_key(KEY_A, true); await _wait_frames(2); _press_key(KEY_A, false)
	await _wait_frames(8)
	var s5_left := await _grab_viewport()
	_press_key(KEY_D, true); await _wait_frames(2); _press_key(KEY_D, false)
	await _wait_frames(8)
	var s5_right := await _grab_viewport()
	_save_side_by_side(s5_left, s5_right, "S5_night_normal_flip.png")

	# =========================================================================
	# S6: ALL 5 STARTER CLASSES 100% FullSheetAnims + NormalMap=true + Distinct HUD!
	# =========================================================================
	_send_unhandled_key(scene, KEY_5) # Back to Golden Hour for bright readable 5-class showcase
	player.global_position = Vector3(-0.35, 0.0, 1.35)
	cam_rig.call("SnapToTarget")
	await _wait_frames(6)

	var all5_modes: Dictionary = {}
	var all5_hud: Dictionary = {}
	var class_panels: Array[Image] = []
	for entry in CLASS_ORDER:
		var cid: String = str(entry["id"])
		var cidx: int = int(entry["idx"])
		scene.call("SelectCharacterClass", cidx, false)
		await _wait_frames(6)
		var m_str: String = str(player.get("RenderModeName"))
		var n_on: bool = bool(player.get("HasActiveNormalMap"))
		var f_cnt: int = int(player.get("CurrentAnimFrameCount"))
		var slots := _read_slot_texts(scene)
		all5_modes[cid] = {"mode": m_str, "normal": n_on, "idle_frames": f_cnt}
		all5_hud[cid] = slots
		print("[ALL5] ", cid, " -> mode=", m_str, " normal=", n_on, " Q=", str(slots["Q"]).replace("\n", " | "))
		if m_str != "FullSheetAnims" or not n_on:
			push_error("[S6] Expected ALL 5 classes FullSheetAnims + NormalMap=true, failed on " + cid + ": " + m_str + " norm=" + str(n_on))
			quit(14)
			return
		class_panels.append(await _grab_viewport())
	metrics["all_5_classes_complete"] = all5_modes
	metrics["all_5_classes_hud"] = all5_hud

	# Save individual 5 class Golden Hour panels to temp for crisp labeled S6 composite in Python, AND save direct 2x3 Godot composite!
	var tw := 640
	var th := 360
	var gap := 6
	var s6_comp := Image.create(tw * 3 + gap * 2, th * 2 + gap, false, class_panels[0].get_format())
	s6_comp.fill(Color(0.05, 0.06, 0.10, 1.0))
	# Panels 0..4 = 5 classes; Panel 5 = Priest Night Normal highlight!
	var s6_grid: Array[Image] = []
	for im in class_panels:
		s6_grid.append(im)
	s6_grid.append(s5_right)
	for i in range(6):
		var col := i % 3
		var row := i / 3
		var im_dup: Image = s6_grid[i].duplicate()
		im_dup.resize(tw, th, Image.INTERPOLATE_LANCZOS)
		s6_comp.blit_rect(im_dup, Rect2i(0, 0, tw, th), Vector2i(col * (tw + gap), row * (th + gap)))
	s6_comp.save_png(STILLS_DIR + "/S6_all5_classes_fullsheet_complete.png")
	print("[STILL] ", STILLS_DIR + "/S6_all5_classes_fullsheet_complete.png (", s6_comp.get_width(), "x", s6_comp.get_height(), ")")

	# =========================================================================
	# 30fps Showcase Recording (~13.2s = 396 frames):
	#   1) Golden Hour idle (1.3s = 39f)
	#   2) Walk R/L/R wide stride (2.5s = 75f)
	#   3) [J] Holy Bolt x2 upright casts (2.3s = 69f)
	#   4) [E] Light Step dash left with AtlasTexture afterimages + shrunk dust (1.4s = 42f)
	#   5) Walk back + [Q] Holy Judgment 3-wave pillars + Dummy Visual Stagger (3.1s = 93f)
	#   6) [5] Night + [L] Lantern Left/Right turn showing _normal.png relief (2.6s = 78f)
	# =========================================================================
	scene.call("SelectCharacterClass", PRIEST_IDX, false)
	player.global_position = Vector3(dpos.x - 2.60, 0.0, dpos.z + 0.08)
	_press_key(KEY_D, true); await _wait_frames(2); _press_key(KEY_D, false)
	cam_rig.call("SnapToTarget")
	caster.call("ResetCooldowns")
	await _wait_frames(6)

	print("[REC] Starting priest 30fps showcase -> ", FRAMES_DIR)
	# 1. Idle (1.3s = 39f)
	await _record_frames(39)

	# 2. Wide-stride walk R/L/R (2.5s = 75f)
	_press_key(KEY_D, true); await _record_frames(28); _press_key(KEY_D, false)
	_press_key(KEY_A, true); await _record_frames(20); _press_key(KEY_A, false)
	_press_key(KEY_D, true); await _record_frames(27); _press_key(KEY_D, false)

	var dist_x := dpos.x - player.global_position.x
	if dist_x > 2.75 or dist_x < 1.95:
		player.global_position = Vector3(dpos.x - 2.35, player.global_position.y, dpos.z + 0.06)

	# 3. [J] Holy Bolt x2 (2.3s = 69f)
	caster.call("ResetCooldowns")
	caster.call("TryBasicAttack")
	await _record_frames(30)
	caster.call("ResetCooldowns")
	caster.call("TryBasicAttack")
	await _record_frames(39)

	# 4. [E] Light Step dash left (1.4s = 42f)
	_press_key(KEY_A, true); await _record_frames(3); _press_key(KEY_A, false)
	caster.call("ResetCooldowns")
	caster.call("TryCast", 2)
	await _record_frames(39)

	# 5. Walk back + [Q] Holy Judgment 3-wave pillars + Visual Stagger (3.1s = 93f)
	_press_key(KEY_D, true); await _record_frames(21); _press_key(KEY_D, false)
	caster.call("ResetCooldowns")
	caster.call("TryCast", 1)
	await _record_frames(72)

	# 6. [5] Night + [L] Lantern Left/Right turn showing _normal.png relief (2.6s = 78f)
	_send_unhandled_key(scene, KEY_5)
	player.global_position = Vector3(-0.35, 0.0, 1.35)
	cam_rig.call("SnapToTarget")
	_press_key(KEY_A, true); await _record_frames(3); _press_key(KEY_A, false)
	await _record_frames(36)
	_press_key(KEY_D, true); await _record_frames(3); _press_key(KEY_D, false)
	await _record_frames(36)

	metrics["total_recorded_frames"] = rec_frame_idx
	metrics["recorded_duration_sec"] = snapped(float(rec_frame_idx) / float(rec_fps), 0.01)

	var mf := FileAccess.open(OUT_ROOT + "/ingame_metrics.json", FileAccess.WRITE)
	if mf != null:
		mf.store_string(JSON.stringify(metrics, "  "))
		mf.close()

	print("[DONE] priest recorded ", rec_frame_idx, "f (", metrics["recorded_duration_sec"], "s) & ALL 5 CLASSES FullSheetAnims+NormalMap COMPLETE!")
	quit(0)
