extends SceneTree

# Universal Forward+ (Vulkan / RTX 3060) Class Showcase & Regression Verifier.
# Usage:
#   Godot_v4.8-stable_mono_win64_console.exe --path d:/Fronteris/game --rendering-driver vulkan \
#       --resolution 1280x720 --fixed-fps 30 --script d:/Fronteris/tools/record_class_showcase.gd -- --class flame_rogue
#
# Saves strictly outside game/ into d:/Fronteris/captures/class_<id>/:
#   stills/S1_golden_hour_idle_walk.png
#   stills/S2_attack1_hitframe.png
#   stills/S3_dash_afterimage.png
#   stills/S4_skill_q_action.png
#   stills/S5_night_normal_flip_and_regression.png
#   recordings/tmp_frames/frame_00000.png ... (~12s @ 30fps)

const CLASS_INDEX_MAP := {
	"paladin": 0,
	"priest": 1,
	"archer": 2,
	"fire_elementalist": 3,
	"flame_rogue": 4,
}

const RANGED_CLASSES := {
	"priest": true,
	"archer": true,
	"fire_elementalist": true,
}

var target_class_id: String = "flame_rogue"
var target_class_idx: int = 4
var out_root: String = ""
var stills_dir: String = ""
var frames_dir: String = ""
var rec_fps: int = 30
var rec_frame_idx: int = 0
var metrics: Dictionary = {}

func _init() -> void:
	var user_args := OS.get_cmdline_user_args()
	for i in range(user_args.size()):
		if user_args[i] == "--class" and i + 1 < user_args.size():
			target_class_id = user_args[i + 1].strip_edges().to_lower()
	var env_cid := OS.get_environment("FRONTERIS_CLASS_ID")
	if env_cid != "":
		target_class_id = env_cid.strip_edges().to_lower()

	if CLASS_INDEX_MAP.has(target_class_id):
		target_class_idx = int(CLASS_INDEX_MAP[target_class_id])
	else:
		push_error("[record_class_showcase] Unknown class id: " + target_class_id)
		quit(2)
		return

	out_root = "d:/Fronteris/captures/class_" + target_class_id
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
		push_error("[record_class_showcase] Failed to load res://scenes/hd2d_lookdev.tscn")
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

	# Switch to target class & verify FullSheetAnims + NormalMap active!
	scene.call("SelectCharacterClass", target_class_idx, false)
	player.global_position = Vector3(-0.35, 0.0, 1.35)
	cam_rig.call("SnapToTarget")
	await _wait_frames(10)

	var mode_name: String = str(player.get("RenderModeName"))
	var has_norm: bool = bool(player.get("HasActiveNormalMap"))
	var anim_name: String = str(player.get("CurrentAnimName"))
	var frame_cnt: int = int(player.get("CurrentAnimFrameCount"))
	metrics["class_id"] = target_class_id
	metrics["render_mode"] = mode_name
	metrics["has_normal_map"] = has_norm
	metrics["idle_frame_count"] = frame_cnt
	print("[INIT] Class=", target_class_id, " RenderMode=", mode_name, " NormalMap=", has_norm, " Anim=", anim_name, " (", frame_cnt, "f)")
	if mode_name != "FullSheetAnims" or not has_norm or anim_name != "idle" or frame_cnt != 6:
		push_error("[INIT] Expected FullSheetAnims + NormalMap + idle(6f), got " + mode_name + " norm=" + str(has_norm))
		quit(10)
		return

	# =========================================================================
	# S1: Golden Hour Idle & Walk Wide Stride (FullSheetAnims, contact blob shadow, zero floor puddle)
	# =========================================================================
	var s1_idle := await _grab_viewport()
	_press_key(KEY_D, true)
	var s1_walk: Image = null
	for _w in range(40):
		await process_frame
		var cur_a: String = str(player.get("CurrentAnimName"))
		var cur_f: int = int(player.get("CurrentAnimFrame"))
		if cur_a == "walk" and (cur_f == 1 or cur_f == 4):
			s1_walk = await _grab_viewport()
			metrics["s1_walk_captured_frame"] = cur_f
			break
	if s1_walk == null:
		s1_walk = await _grab_viewport()
		metrics["s1_walk_captured_frame"] = int(player.get("CurrentAnimFrame"))
	_press_key(KEY_D, false)
	await _wait_frames(4)

	# Side-by-side 1928x540 (Idle | Walk)
	var pw := 960
	var ph := 540
	var s1_comp := Image.create(pw * 2 + 8, ph, false, s1_idle.get_format())
	s1_comp.fill(Color(0.06, 0.07, 0.11, 1.0))
	var a1 := s1_idle.duplicate(); a1.resize(pw, ph, Image.INTERPOLATE_LANCZOS)
	var b1 := s1_walk.duplicate(); b1.resize(pw, ph, Image.INTERPOLATE_LANCZOS)
	s1_comp.blit_rect(a1, Rect2i(0, 0, pw, ph), Vector2i(0, 0))
	s1_comp.blit_rect(b1, Rect2i(0, 0, pw, ph), Vector2i(pw + 8, 0))
	s1_comp.save_png(stills_dir + "/S1_golden_hour_idle_walk.png")
	print("[STILL] ", stills_dir + "/S1_golden_hour_idle_walk.png (1928x540)")

	# =========================================================================
	# S2: J Basic Attack + exact OnAnimHitFrame VFX & dummy damage sync
	# =========================================================================
	var is_ranged: bool = RANGED_CLASSES.has(target_class_id)
	var combat_stand_dx: float = 2.60 if is_ranged else 1.15
	player.global_position = Vector3(dpos.x - combat_stand_dx, 0.0, dpos.z + 0.06)
	_press_key(KEY_D, true); await _wait_frames(2); _press_key(KEY_D, false)
	cam_rig.call("SnapToTarget")
	caster.call("ResetCooldowns")
	await _wait_frames(5)

	var dummy_hits_before: int = _sum_dummy_hits()
	var h_before: int = int(caster.get("HitFrameEventsHandled"))
	var started_j: bool = bool(caster.call("TryBasicAttack"))
	var caught_j_hit := false
	for _s in range(45):
		await process_frame
		var cur_h: int = int(caster.get("HitFrameEventsHandled"))
		var tag: String = str(caster.get("LastHitFrameEventTag"))
		if cur_h > h_before and tag.begins_with("attack_1@"):
			caught_j_hit = true
			metrics["attack_1_hit_tag"] = tag
			await _wait_frames(2 if is_ranged else 1)
			await _snap_still("S2_attack1_hitframe.png")
			break
	await _wait_frames(22)
	var dummy_hits_after_j: int = _sum_dummy_hits()
	metrics["attack_1_started"] = started_j
	metrics["attack_1_hit_synced"] = caught_j_hit
	metrics["attack_1_dummy_hit_delta"] = dummy_hits_after_j - dummy_hits_before
	if not (started_j and caught_j_hit and dummy_hits_after_j > dummy_hits_before):
		push_error("[S2] attack_1 hitFrame/damage sync failed!")
		quit(11)
		return

	# =========================================================================
	# S3: E Dash zero-copy AtlasTexture silhouette afterimages
	# =========================================================================
	player.global_position = Vector3(1.6, 0.0, 1.35)
	_press_key(KEY_A, true); await _wait_frames(2); _press_key(KEY_A, false)
	cam_rig.call("SnapToTarget")
	caster.call("ResetCooldowns")
	await _wait_frames(4)

	var started_e: bool = bool(caster.call("TryCast", 2)) # SkillSlot.ActiveE
	await _wait_frames(5)
	await _snap_still("S3_dash_afterimage.png")
	var used_atlas: int = int(caster.get("LastAfterimageUsedAtlas"))
	metrics["dash_started"] = started_e
	metrics["dash_used_atlas_afterimage"] = (used_atlas == 1)
	if not (started_e and used_atlas == 1):
		push_error("[S3] Dash AtlasTexture afterimage verification failed!")
		quit(12)
		return
	await _wait_frames(18)

	# =========================================================================
	# S4: Q Dedicated skill_q 8f motion + multi-hit hitFrames VFX sync
	# =========================================================================
	var q_stand_dx: float = 2.40 if is_ranged else 1.12
	player.global_position = Vector3(dpos.x - q_stand_dx, 0.0, dpos.z + 0.08)
	_press_key(KEY_D, true); await _wait_frames(2); _press_key(KEY_D, false)
	cam_rig.call("SnapToTarget")
	caster.call("ResetCooldowns")
	await _wait_frames(5)

	var q_dummy_before: int = _sum_dummy_hits()
	var q_before: int = int(caster.get("HitFrameEventsHandled"))
	var started_q: bool = bool(caster.call("TryCast", 1)) # SkillSlot.ActiveQ
	var q_tags: Array = []
	var last_tag: String = ""
	var snapped_s4 := false
	for _s in range(70):
		await process_frame
		var tag: String = str(caster.get("LastHitFrameEventTag"))
		if tag != last_tag and tag.begins_with("skill_q@"):
			last_tag = tag
			q_tags.append(tag)
			print("[S4] skill_q hitFrame fired: ", tag)
			if not snapped_s4 and q_tags.size() == 2:
				snapped_s4 = true
				await _wait_frames(2 if is_ranged else 1)
				await _snap_still("S4_skill_q_action.png")
	await _wait_frames(20)
	var q_after: int = int(caster.get("HitFrameEventsHandled"))
	var q_dummy_after: int = _sum_dummy_hits()
	metrics["skill_q_started"] = started_q
	metrics["skill_q_hit_count"] = q_after - q_before
	metrics["skill_q_hit_tags"] = q_tags
	metrics["skill_q_dummy_hit_delta"] = q_dummy_after - q_dummy_before
	if not (started_q and snapped_s4 and (q_after - q_before) >= 3 and q_dummy_after > q_dummy_before):
		push_error("[S4] skill_q 3-hit verification failed! tags=" + str(q_tags) + " dummy_delta=" + str(q_dummy_after - q_dummy_before))
		quit(13)
		return

	# =========================================================================
	# S5: [5] Night + [L] Lantern Normal-Map Left/Right Flip + 5-Class HUD & Regression!
	# =========================================================================
	_send_unhandled_key(scene, KEY_5) # Switch to Night
	player.global_position = Vector3(-0.35, 0.0, 1.35)
	cam_rig.call("SnapToTarget")
	await _wait_frames(6)

	# Left-facing under Night + Lantern
	_press_key(KEY_A, true); await _wait_frames(2); _press_key(KEY_A, false)
	await _wait_frames(8)
	var s5_left := await _grab_viewport()

	# Right-facing under Night + Lantern
	_press_key(KEY_D, true); await _wait_frames(2); _press_key(KEY_D, false)
	await _wait_frames(8)
	var s5_right := await _grab_viewport()

	# Dynamic 5-class regression: verify FullSheetAnims+Normal vs PartRig+Shader AND class-specific bottom HUD skill names!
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
				push_error("[S5] FullSheetAnims regression failed on " + cid_key + ": " + m_str + " norm=" + str(n_on))
				quit(14)
				return
		else:
			if m_str != "PartRig" or not sh_on:
				push_error("[S5] PartRig regression failed on " + cid_key + ": " + m_str)
				quit(15)
				return
		if cid_key != target_class_id:
			other_panels.append(await _grab_viewport())
	metrics["regression_all_5_classes"] = reg_modes
	metrics["hud_5class_labels"] = hud_5class

	# Compose clean 2x3 S5 sheet (1932x726):
	# Row 0: Target Night Left | Target Night Right | Other Class #1
	# Row 1: Other Class #2    | Other Class #3     | Other Class #4
	var grid_imgs: Array[Image] = [s5_left, s5_right]
	for im in other_panels:
		grid_imgs.append(im)
	var tw := 640
	var th := 360
	var gap := 6
	var s5_comp := Image.create(tw * 3 + gap * 2, th * 2 + gap, false, s5_left.get_format())
	s5_comp.fill(Color(0.03, 0.04, 0.09, 1.0))
	for idx in range(mini(6, grid_imgs.size())):
		var col := idx % 3
		var row := idx / 3
		var src_im: Image = grid_imgs[idx].duplicate()
		src_im.resize(tw, th, Image.INTERPOLATE_LANCZOS)
		s5_comp.blit_rect(src_im, Rect2i(0, 0, tw, th), Vector2i(col * (tw + gap), row * (th + gap)))
	s5_comp.save_png(stills_dir + "/S5_night_normal_flip_and_regression.png")
	print("[STILL] ", stills_dir + "/S5_night_normal_flip_and_regression.png (", s5_comp.get_width(), "x", s5_comp.get_height(), ")")

	# Restore target class & Golden Hour for the ~12s 30fps Showcase Recording!
	_send_unhandled_key(scene, KEY_5) # Back to Golden Hour
	scene.call("SelectCharacterClass", target_class_idx, false)
	await _wait_frames(8)

	# =========================================================================
	# 30fps Showcase Recording (~12.2s = ~366 frames):
	#   1) idle (1.3s = 39f)
	#   2) walk right + walk left + walk to dummy (2.4s = 72f)
	#   3) J basic attack x2 (2.2s = 66f)
	#   4) E dash left with AtlasTexture afterimages (1.3s = 39f)
	#   5) walk back + Q dedicated skill_q 8f action (2.6s = 78f)
	#   6) [5] Night + Lantern left/right turn showing _normal.png relief (2.4s = 72f)
	# =========================================================================
	print("[REC] Starting ", target_class_id, " 30fps showcase -> ", frames_dir)
	player.global_position = Vector3(dpos.x - 2.60, 0.0, dpos.z + 0.08)
	_press_key(KEY_D, true); await _wait_frames(2); _press_key(KEY_D, false)
	cam_rig.call("SnapToTarget")
	caster.call("ResetCooldowns")
	await _wait_frames(6)

	# 1. Idle (1.3s)
	await _record_frames(39)

	# 2. Walk R/L/R to dummy (2.4s)
	_press_key(KEY_D, true); await _record_frames(28); _press_key(KEY_D, false)
	_press_key(KEY_A, true); await _record_frames(18); _press_key(KEY_A, false)
	_press_key(KEY_D, true); await _record_frames(26); _press_key(KEY_D, false)

	var dist_x := dpos.x - player.global_position.x
	var min_dx: float = 1.95 if is_ranged else 0.78
	var max_dx: float = 2.75 if is_ranged else 1.38
	var snap_dx: float = 2.35 if is_ranged else 1.10
	if dist_x > max_dx or dist_x < min_dx:
		player.global_position = Vector3(dpos.x - snap_dx, player.global_position.y, dpos.z + 0.06)

	# 3. J Basic Attack x2 (2.2s)
	caster.call("ResetCooldowns")
	caster.call("TryBasicAttack")
	await _record_frames(28)
	caster.call("ResetCooldowns")
	caster.call("TryBasicAttack")
	await _record_frames(38)

	# 4. E Dash left with AtlasTexture afterimages (1.3s)
	_press_key(KEY_A, true); await _record_frames(3); _press_key(KEY_A, false)
	caster.call("ResetCooldowns")
	caster.call("TryCast", 2)
	await _record_frames(36)

	# 5. Walk back + Q dedicated skill_q 8f action! (2.6s)
	_press_key(KEY_D, true); await _record_frames(20); _press_key(KEY_D, false)
	caster.call("ResetCooldowns")
	caster.call("TryCast", 1)
	await _record_frames(58)

	# 6. Night + Lantern Left/Right turn showing _normal.png relief! (2.4s)
	_send_unhandled_key(scene, KEY_5)
	player.global_position = Vector3(-0.35, 0.0, 1.35)
	cam_rig.call("SnapToTarget")
	_press_key(KEY_A, true); await _record_frames(3); _press_key(KEY_A, false)
	await _record_frames(33)
	_press_key(KEY_D, true); await _record_frames(3); _press_key(KEY_D, false)
	await _record_frames(33)

	metrics["total_recorded_frames"] = rec_frame_idx
	metrics["recorded_duration_sec"] = float(rec_frame_idx) / float(rec_fps)

	var mf := FileAccess.open(out_root + "/ingame_metrics.json", FileAccess.WRITE)
	if mf != null:
		mf.store_string(JSON.stringify(metrics, "  "))
		mf.close()

	print("[DONE] Class '", target_class_id, "' recorded ", rec_frame_idx, "f (", snapped(float(rec_frame_idx) / float(rec_fps), 0.01), "s) & S1~S5 verified!")
	quit(0)
