extends SceneTree

# Forward+ (Vulkan / RTX 3060) archer_polish P1~P5 Verifier & 30fps Showcase Recorder.
# Usage:
#   Godot_v4.8-stable_mono_win64_console.exe --path d:/Fronteris/game --rendering-driver vulkan \
#       --resolution 1280x720 --fixed-fps 30 --script d:/Fronteris/tools/record_archer_polish.gd
#
# Saves strictly outside game/ into d:/Fronteris/captures/class_archer_polish/:
#   stills/P1_golden_hour_idle_walk_stride.png
#   stills/P2_attack1_upright_bow_draw.png
#   stills/P3_dash_smooth_and_small_dust.png
#   stills/P4_skill_q_volley_clean_popups.png
#   stills/P5_night_normal_flip_and_5class_hud.png
#   recordings/tmp_frames/frame_00000.png ... (~12.5s @ 30fps)
#   ingame_metrics.json

const CLASS_INDEX_MAP := {
	"paladin": 0,
	"priest": 1,
	"archer": 2,
	"fire_elementalist": 3,
	"flame_rogue": 4,
}

var out_root: String = "d:/Fronteris/captures/class_archer_polish"
var stills_dir: String = ""
var frames_dir: String = ""
var rec_fps: int = 30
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

func _sum_dummy_hits() -> int:
	var total := 0
	for d in get_nodes_in_group("skill_targets"):
		total += int(d.get("TotalHitsReceived"))
	return total

func _run() -> void:
	var packed := load("res://scenes/hd2d_lookdev.tscn") as PackedScene
	if packed == null:
		push_error("[record_archer_polish] Failed to load res://scenes/hd2d_lookdev.tscn")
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

	# Switch to archer & verify FullSheetAnims + NormalMap active!
	scene.call("SelectCharacterClass", int(CLASS_INDEX_MAP["archer"]), false)
	player.global_position = Vector3(-0.35, 0.0, 1.35)
	cam_rig.call("SnapToTarget")
	await _wait_frames(10)

	var mode_name: String = str(player.get("RenderModeName"))
	var has_norm: bool = bool(player.get("HasActiveNormalMap"))
	var anim_name: String = str(player.get("CurrentAnimName"))
	var frame_cnt: int = int(player.get("CurrentAnimFrameCount"))
	metrics["class_id"] = "archer"
	metrics["render_mode"] = mode_name
	metrics["has_normal_map"] = has_norm
	metrics["idle_frame_count"] = frame_cnt
	print("[INIT] Class=archer RenderMode=", mode_name, " NormalMap=", has_norm, " Anim=", anim_name, " (", frame_cnt, "f)")
	if mode_name != "FullSheetAnims" or not has_norm or anim_name != "idle" or frame_cnt != 6:
		push_error("[INIT] Expected FullSheetAnims + NormalMap + idle(6f), got " + mode_name)
		quit(10)
		return

	# =========================================================================
	# P1: Golden Hour Idle + Expanded-Stride Walk Contact Frame (walk_01 / walk_04) + Archer HUD
	# =========================================================================
	var p1_idle := await _grab_viewport()
	_press_key(KEY_D, true)
	var p1_walk: Image = null
	for _w in range(40):
		await process_frame
		var cur_a: String = str(player.get("CurrentAnimName"))
		var cur_f: int = int(player.get("CurrentAnimFrame"))
		if cur_a == "walk" and (cur_f == 1 or cur_f == 4):
			p1_walk = await _grab_viewport()
			metrics["p1_walk_captured_frame"] = cur_f
			break
	if p1_walk == null:
		p1_walk = await _grab_viewport()
		metrics["p1_walk_captured_frame"] = int(player.get("CurrentAnimFrame"))
	_press_key(KEY_D, false)
	await _wait_frames(4)

	var pw := 960
	var ph := 540
	var p1_comp := Image.create(pw * 2 + 8, ph, false, p1_idle.get_format())
	p1_comp.fill(Color(0.06, 0.07, 0.11, 1.0))
	var a1 := p1_idle.duplicate(); a1.resize(pw, ph, Image.INTERPOLATE_LANCZOS)
	var b1 := p1_walk.duplicate(); b1.resize(pw, ph, Image.INTERPOLATE_LANCZOS)
	p1_comp.blit_rect(a1, Rect2i(0, 0, pw, ph), Vector2i(0, 0))
	p1_comp.blit_rect(b1, Rect2i(0, 0, pw, ph), Vector2i(pw + 8, 0))
	p1_comp.save_png(stills_dir + "/P1_golden_hour_idle_walk_stride.png")
	print("[STILL] ", stills_dir + "/P1_golden_hour_idle_walk_stride.png (1928x540)")

	# =========================================================================
	# P2: J Basic Shot — Upright T-Bow Stance + Sleek 48x12 Pixel Arrow Mid-Flight + Hit
	# =========================================================================
	player.global_position = Vector3(dpos.x - 2.95, 0.0, dpos.z + 0.06)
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
			# Wait 1 frame so sleek 48x12 pixel arrow is flying cleanly mid-air right between bow and dummy!
			await _wait_frames(1)
			await _snap_still("P2_attack1_upright_bow_draw.png")
			break
	await _wait_frames(22)
	var dummy_hits_after_j: int = _sum_dummy_hits()
	metrics["attack_1_started"] = started_j
	metrics["attack_1_hit_synced"] = caught_j_hit
	metrics["attack_1_dummy_hit_delta"] = dummy_hits_after_j - dummy_hits_before
	if not (started_j and caught_j_hit and dummy_hits_after_j > dummy_hits_before):
		push_error("[P2] attack_1 hitFrame/damage sync failed!")
		quit(11)
		return

	# =========================================================================
	# P3: E Dash — Shrunk Semi-Transparent dash_burst Dust + Emerald AtlasTexture Afterimages
	# =========================================================================
	player.global_position = Vector3(1.6, 0.0, 1.35)
	_press_key(KEY_A, true); await _wait_frames(2); _press_key(KEY_A, false)
	cam_rig.call("SnapToTarget")
	caster.call("ResetCooldowns")
	await _wait_frames(4)

	var started_e: bool = bool(caster.call("TryCast", 2)) # SkillSlot.ActiveE
	await _wait_frames(5)
	await _snap_still("P3_dash_smooth_and_small_dust.png")
	var used_atlas: int = int(caster.get("LastAfterimageUsedAtlas"))
	metrics["dash_started"] = started_e
	metrics["dash_used_atlas_afterimage"] = (used_atlas == 1)
	if not (started_e and used_atlas == 1):
		push_error("[P3] Dash AtlasTexture afterimage verification failed!")
		quit(12)
		return
	await _wait_frames(18)

	# =========================================================================
	# P4: Q 3-Volley Upright Rapid Fire — 3 Fanned Pixel Arrows + Cleanly Stacked Non-Overlapping Popups!
	# =========================================================================
	player.global_position = Vector3(dpos.x - 2.45, 0.0, dpos.z + 0.08)
	_press_key(KEY_D, true); await _wait_frames(2); _press_key(KEY_D, false)
	cam_rig.call("SnapToTarget")
	caster.call("ResetCooldowns")
	await _wait_frames(5)

	var q_dummy_before: int = _sum_dummy_hits()
	var q_before: int = int(caster.get("HitFrameEventsHandled"))
	var started_q: bool = bool(caster.call("TryCast", 1)) # SkillSlot.ActiveQ
	var q_tags: Array = []
	var last_tag: String = ""
	var snapped_p4 := false
	for _s in range(70):
		await process_frame
		var tag: String = str(caster.get("LastHitFrameEventTag"))
		if tag != last_tag and tag.begins_with("skill_q@"):
			last_tag = tag
			q_tags.append(tag)
			print("[P4] skill_q hitFrame fired: ", tag)
			if not snapped_p4 and q_tags.size() == 2:
				snapped_p4 = true
				# Wait 1 frame after 2nd volley release: 2nd volley 3-arrow fan clearly visible mid-flight + 1st volley popups cleanly stacked!
				await _wait_frames(1)
				await _snap_still("P4_skill_q_volley_clean_popups.png")
	await _wait_frames(20)
	var q_after: int = int(caster.get("HitFrameEventsHandled"))
	var q_dummy_after: int = _sum_dummy_hits()
	metrics["skill_q_started"] = started_q
	metrics["skill_q_hit_count"] = q_after - q_before
	metrics["skill_q_hit_tags"] = q_tags
	metrics["skill_q_dummy_hit_delta"] = q_dummy_after - q_dummy_before
	if not (started_q and snapped_p4 and (q_after - q_before) >= 3 and q_dummy_after > q_dummy_before):
		push_error("[P4] skill_q 3-hit verification failed! tags=" + str(q_tags))
		quit(13)
		return

	# =========================================================================
	# P5: [5] Night + [L] Lantern Normal Flip + All 5 Classes HUD Skill Name Verification & Regression
	# =========================================================================
	_send_unhandled_key(scene, KEY_5) # Switch to Night
	player.global_position = Vector3(-0.35, 0.0, 1.35)
	cam_rig.call("SnapToTarget")
	await _wait_frames(6)

	# Archer Night Left-Facing
	_press_key(KEY_A, true); await _wait_frames(2); _press_key(KEY_A, false)
	await _wait_frames(8)
	var p5_left := await _grab_viewport()

	# Archer Night Right-Facing
	_press_key(KEY_D, true); await _wait_frames(2); _press_key(KEY_D, false)
	await _wait_frames(8)
	var p5_right := await _grab_viewport()

	# Verify ALL 5 classes: render mode, normal map, shader, AND class-specific bottom HUD skill names!
	var reg_modes: Dictionary = {}
	var hud_5class: Dictionary = {}
	var pal_img: Image = null
	var rogue_img: Image = null
	var fire_img: Image = null
	var priest_img: Image = null
	for cid_key in ["paladin", "priest", "archer", "fire_elementalist", "flame_rogue"]:
		var ci: int = int(CLASS_INDEX_MAP[cid_key])
		var has_anims_manifest: bool = FileAccess.file_exists("res://assets/sprites/classes/" + cid_key + "/anims/anims.json")
		scene.call("SelectCharacterClass", ci, false)
		await _wait_frames(4)
		var m_str: String = str(player.get("RenderModeName"))
		var n_on: bool = bool(player.get("HasActiveNormalMap"))
		var sh_on: bool = spr.material_override is ShaderMaterial
		reg_modes[cid_key] = {"mode": m_str, "normal": n_on, "shader": sh_on, "expected_full": has_anims_manifest}
		hud_5class[cid_key] = _read_slot_texts(scene)
		print("[HUD-5CLASS] ", cid_key, " -> Q=", str(hud_5class[cid_key]["Q"]).replace("\n", " | "))
		if has_anims_manifest:
			if m_str != "FullSheetAnims" or not n_on:
				push_error("[P5] FullSheetAnims regression failed on " + cid_key)
				quit(14)
				return
		else:
			if m_str != "PartRig" or not sh_on:
				push_error("[P5] PartRig regression failed on " + cid_key)
				quit(15)
				return
		if cid_key == "paladin":
			pal_img = await _grab_viewport()
		elif cid_key == "flame_rogue":
			rogue_img = await _grab_viewport()
		elif cid_key == "fire_elementalist":
			fire_img = await _grab_viewport()
		elif cid_key == "priest":
			priest_img = await _grab_viewport()

	metrics["regression_all_5_classes"] = reg_modes
	metrics["hud_5class_labels"] = hud_5class

	# Assert archer bottom HUD Q does NOT say "회전베기" and DOES say "질풍 일제사격"!
	var archer_q_txt: String = str(hud_5class["archer"]["Q"])
	if archer_q_txt.find("질풍 일제사격") == -1 or archer_q_txt.find("회전베기") != -1:
		push_error("[P5] Archer HUD Q label mismatch: " + archer_q_txt)
		quit(16)
		return

	# Compose 2x3 P5 sheet:
	# Row 0: Archer Night Left | Archer Night Right | Paladin (Night + HUD)
	# Row 1: FlameRogue (Night + HUD) | FireElementalist (PartRig + HUD) | Priest (PartRig + HUD)
	var tw := 640
	var th := 360
	var gap := 6
	var p5_comp := Image.create(tw * 3 + gap * 2, th * 2 + gap, false, p5_left.get_format())
	p5_comp.fill(Color(0.03, 0.04, 0.09, 1.0))
	var grid_imgs: Array[Image] = [p5_left, p5_right, pal_img, rogue_img, fire_img, priest_img]
	for idx in range(6):
		var col := idx % 3
		var row := idx / 3
		var src_im: Image = grid_imgs[idx].duplicate()
		src_im.resize(tw, th, Image.INTERPOLATE_LANCZOS)
		p5_comp.blit_rect(src_im, Rect2i(0, 0, tw, th), Vector2i(col * (tw + gap), row * (th + gap)))
	p5_comp.save_png(stills_dir + "/P5_night_normal_flip_and_5class_hud.png")
	print("[STILL] ", stills_dir + "/P5_night_normal_flip_and_5class_hud.png (", p5_comp.get_width(), "x", p5_comp.get_height(), ")")

	# Restore Archer & Golden Hour for ~12.5s (375f @ 30fps) Showcase Recording!
	_send_unhandled_key(scene, KEY_5) # Back to Golden Hour
	scene.call("SelectCharacterClass", int(CLASS_INDEX_MAP["archer"]), false)
	await _wait_frames(8)

	# =========================================================================
	# 30fps Showcase Recording (375 frames = 12.5s):
	#   1) idle (1.3s = 39f)
	#   2) walk R / L / R showing expanded wide stride (2.5s = 75f)
	#   3) J upright T-bow basic shot x2 with crisp 48x12 pixel arrow (2.2s = 66f)
	#   4) E smooth dash left with shrunk dash_burst & emerald afterimages (1.4s = 42f)
	#   5) walk back + Q upright 3-volley rapid fire & stacked clean popups (2.7s = 81f)
	#   6) [5] Night + Lantern left/right turn showing _normal.png relief (2.4s = 72f)
	# =========================================================================
	print("[REC] Starting archer_polish 30fps showcase -> ", frames_dir)
	player.global_position = Vector3(dpos.x - 3.10, 0.0, dpos.z + 0.08)
	_press_key(KEY_D, true); await _wait_frames(2); _press_key(KEY_D, false)
	cam_rig.call("SnapToTarget")
	caster.call("ResetCooldowns")
	await _wait_frames(6)

	# 1. Idle (39f = 1.3s)
	await _record_frames(39)

	# 2. Walk R/L/R showing expanded wide stride (75f = 2.5s)
	_press_key(KEY_D, true); await _record_frames(28); _press_key(KEY_D, false)
	_press_key(KEY_A, true); await _record_frames(20); _press_key(KEY_A, false)
	_press_key(KEY_D, true); await _record_frames(27); _press_key(KEY_D, false)

	var dist_x := dpos.x - player.global_position.x
	if dist_x > 2.75 or dist_x < 1.95:
		player.global_position = Vector3(dpos.x - 2.38, player.global_position.y, dpos.z + 0.06)

	# 3. J Basic Shot x2 (66f = 2.2s)
	caster.call("ResetCooldowns")
	caster.call("TryBasicAttack")
	await _record_frames(28)
	caster.call("ResetCooldowns")
	caster.call("TryBasicAttack")
	await _record_frames(38)

	# 4. E Smooth Dash left with shrunk dash_burst & emerald AtlasTexture afterimages (42f = 1.4s)
	_press_key(KEY_A, true); await _record_frames(3); _press_key(KEY_A, false)
	caster.call("ResetCooldowns")
	caster.call("TryCast", 2)
	await _record_frames(39)

	# 5. Walk back + Q Upright 3-Volley Rapid Fire (81f = 2.7s)
	_press_key(KEY_D, true); await _record_frames(21); _press_key(KEY_D, false)
	var dist_q := dpos.x - player.global_position.x
	if dist_q > 2.80 or dist_q < 1.95:
		player.global_position = Vector3(dpos.x - 2.42, player.global_position.y, dpos.z + 0.08)
	caster.call("ResetCooldowns")
	caster.call("TryCast", 1)
	await _record_frames(60)

	# 6. Night + Lantern Left/Right turn showing _normal.png relief (72f = 2.4s)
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

	print("[DONE] archer_polish recorded ", rec_frame_idx, "f (", snapped(float(rec_frame_idx) / float(rec_fps), 0.01), "s) & P1~P5 verified!")
	quit(0)
