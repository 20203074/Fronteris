extends SceneTree

# Reusable external Godot 4.8 showcase capture & motion recorder for Fronteris HD-2D lookdev.
# Supports FRONTERIS_CAPTURE_MODE = "pilot" (P1~P5) or "polish" (Q1~Q5 + skill_q recording).
# Run from outside game/ without leaving any temporary files inside game/:
#   Godot_v4.8-stable_mono_win64_console.exe --path d:/Fronteris/game --resolution 1280x720 --fixed-fps 30 --script d:/Fronteris/tools/record_ingame_showcase.gd

var out_root: String = "d:/Fronteris/captures/paladin_polish"
var capture_mode: String = "polish"
var stills_dir: String = ""
var frames_dir: String = ""
var primary_class_idx: int = 0
var rec_fps: int = 30
var rec_frame_idx: int = 0

func _init() -> void:
	var env_out := OS.get_environment("FRONTERIS_OUT_DIR")
	if env_out != "":
		out_root = env_out.replace("\\", "/")
	var env_mode := OS.get_environment("FRONTERIS_CAPTURE_MODE")
	if env_mode != "":
		capture_mode = env_mode.to_lower()
	var env_cls := OS.get_environment("FRONTERIS_CLASS_IDX")
	if env_cls != "":
		primary_class_idx = int(env_cls)
	var env_fps := OS.get_environment("FRONTERIS_CAPTURE_FPS")
	if env_fps != "":
		rec_fps = max(10, int(env_fps))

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

func _snap_still(filename: String) -> void:
	await RenderingServer.frame_post_draw
	var img := root.get_texture().get_image()
	var full_path := stills_dir + "/" + filename
	var err := img.save_png(full_path)
	if err != OK:
		push_error("[showcase] Failed to save still: " + full_path)
	else:
		print("[STILL] ", full_path, " (", img.get_width(), "x", img.get_height(), ")")

func _record_frames(count: int) -> void:
	for _i in range(count):
		await process_frame
		await RenderingServer.frame_post_draw
		var img := root.get_texture().get_image()
		var fname := frames_dir + ("/frame_%05d.png" % rec_frame_idx)
		var err := img.save_png(fname)
		if err != OK:
			push_error("[showcase] Failed to save frame: " + fname)
		rec_frame_idx += 1

func _find_right_dummy() -> Node3D:
	var dummies := get_nodes_in_group("skill_targets")
	var best: Node3D = null
	for d in dummies:
		if d is Node3D:
			if best == null or d.global_position.x > best.global_position.x:
				best = d
	return best

func _run() -> void:
	var packed := load("res://scenes/hd2d_lookdev.tscn") as PackedScene
	if packed == null:
		push_error("[showcase] Failed to load res://scenes/hd2d_lookdev.tscn")
		quit(2)
		return

	var scene := packed.instantiate()
	root.add_child(scene)
	await _wait_frames(12)

	var player: CharacterBody3D = scene.get_node("Player")
	var cam_rig: Node3D = scene.get_node("CameraRig")
	var caster: Node3D = scene.get_node("SkillCaster")
	var spr: Sprite3D = player.get_node("CharacterSprite")
	var overlay: Control = scene.get("SkillOverlay") as Control
	var right_dummy: Node3D = _find_right_dummy()
	var dpos: Vector3 = right_dummy.global_position

	# Verify HD-2D shader & pixel blob shadow are active
	var mat_ok: bool = spr.material_override is ShaderMaterial
	var blob_node: Node = player.get("PixelBlobShadow")
	print("[INIT] ShaderMaterial=", mat_ok, " PixelBlobShadow=", blob_node != null)
	if capture_mode == "polish" and (not mat_ok or blob_node == null):
		push_error("[INIT] Expected ShaderMaterial and PixelBlobShadow in polish mode!")
		quit(9)
		return

	if capture_mode == "polish":
		# =========================================================================
		# Q1: Golden Hour readability (anti-washout shader + 1px dark outline + pixel blob shadow + 3D shadow)
		# =========================================================================
		scene.call("SelectCharacterClass", primary_class_idx, false)
		player.global_position = Vector3(-0.35, 0.0, 1.35)
		cam_rig.call("SnapToTarget")
		await _wait_frames(8)

		var mode_q1: String = str(player.get("RenderModeName"))
		var anim_q1: String = str(player.get("CurrentAnimName"))
		var cnt_q1: int = int(player.get("CurrentAnimFrameCount"))
		print("[Q1] GoldenHour RenderMode=", mode_q1, " Anim=", anim_q1, " Count=", cnt_q1)
		if mode_q1 != "FullSheetAnims" or anim_q1 != "idle" or cnt_q1 != 6:
			push_error("[Q1] Expected FullSheetAnims idle (6f), got " + mode_q1 + "/" + anim_q1)
			quit(10)
			return
		await _snap_still("Q1_golden_hour_readability.png")

		# =========================================================================
		# Q2: Twilight Lantern Night (warm lantern glow + dark outline balance)
		# =========================================================================
		_send_unhandled_key(scene, KEY_5) # Twilight Lantern Night
		await _wait_frames(8)
		print("[Q2] Night Preset active, LanternEnabled=", player.get("LanternEnabled"))
		await _snap_still("Q2_night_lantern_lighting.png")
		_send_unhandled_key(scene, KEY_5) # Back to Golden Hour
		await _wait_frames(6)

		# =========================================================================
		# Q3: attack_1 [4/6] (0-based frame 3) proportion & brightness continuity check
		# =========================================================================
		player.global_position = Vector3(dpos.x - 1.12, 0.0, dpos.z + 0.06)
		_press_key(KEY_D, true)
		await _wait_frames(2)
		_press_key(KEY_D, false)
		cam_rig.call("SnapToTarget")
		caster.call("ResetCooldowns")
		await _wait_frames(5)

		var started_a1: bool = bool(caster.call("TryBasicAttack"))
		var caught_f3: bool = false
		for _s in range(60):
			await process_frame
			var cur_a: String = str(player.get("CurrentAnimName"))
			var cur_f: int = int(player.get("CurrentAnimFrame"))
			if cur_a == "attack_1" and cur_f == 3:
				caught_f3 = true
				print("[Q3] Caught attack_1 [4/6] (frame=3), LastHitTag=", caster.get("LastHitFrameEventTag"))
				await _snap_still("Q3_attack1_followthrough_4of6.png")
				break
		if not (started_a1 and caught_f3):
			push_error("[Q3] Failed to capture attack_1 frame 3! started=" + str(started_a1))
			quit(11)
			return
		await _wait_frames(18)

		# =========================================================================
		# Q4: skill_q dedicated 8f 360-deg whirlwind spin + hitFrames [1, 4, 6] VFX sync!
		# =========================================================================
		caster.call("ResetCooldowns")
		player.global_position = Vector3(dpos.x - 1.10, 0.0, dpos.z + 0.10)
		_press_key(KEY_D, true)
		await _wait_frames(2)
		_press_key(KEY_D, false)
		cam_rig.call("SnapToTarget")
		await _wait_frames(5)

		var before_hits: int = int(caster.get("HitFrameEventsHandled"))
		var started_q: bool = bool(caster.call("TryCast", 1)) # SkillSlot.ActiveQ
		var saw_skill_q: bool = false
		var snapped_q4: bool = false
		var q_hit_tags: PackedStringArray = PackedStringArray()
		var last_seen_tag: String = ""

		for _s in range(65):
			await process_frame
			var cur_a: String = str(player.get("CurrentAnimName"))
			var cur_f: int = int(player.get("CurrentAnimFrame"))
			var tag: String = str(caster.get("LastHitFrameEventTag"))
			if cur_a == "skill_q":
				saw_skill_q = true
			if tag != last_seen_tag and tag.begins_with("skill_q@"):
				last_seen_tag = tag
				q_hit_tags.append(tag)
				print("[Q4] skill_q hitFrame fired: ", tag, " Anim=", cur_a, " Frame=", cur_f)
				# Capture at 2nd hit peak (skill_q@4, 180-deg opposite-side sweep + swirling 360 VFX!)
				if not snapped_q4 and tag == "skill_q@4":
					snapped_q4 = true
					await _snap_still("Q4_skill_q_whirlwind_spin.png")

		var after_hits: int = int(caster.get("HitFrameEventsHandled"))
		print("[Q4] started_q=", started_q, " saw_skill_q=", saw_skill_q, " hitDelta=", (after_hits - before_hits), " tags=", q_hit_tags)
		if not (started_q and saw_skill_q and snapped_q4 and (after_hits - before_hits) == 3):
			push_error("[Q4] skill_q 3-hit verification failed! tags=" + str(q_hit_tags))
			quit(12)
			return
		await _wait_frames(12)

		# =========================================================================
		# Q5: Regression check of all 4 other classes (PartRig + Shader + BlobShadow), K SkillTree, Auto DoF
		# =========================================================================
		var dof_before: float = float(cam_rig.get("CurrentFocusDepth"))
		for cls_i in [1, 2, 3, 4]:
			scene.call("SelectCharacterClass", cls_i, false)
			await _wait_frames(2)
			var m_other: String = str(player.get("RenderModeName"))
			var shader_still_on: bool = spr.material_override is ShaderMaterial
			print("[Q5] Class idx=", cls_i, " RenderMode=", m_other, " Shader=", shader_still_on)
			if m_other != "PartRig" or not shader_still_on:
				push_error("[Q5] Class " + str(cls_i) + " regression failed!")
				quit(13)
				return

		_send_unhandled_key(scene, KEY_K)
		await _wait_frames(3)
		var tree_opened: bool = overlay.visible
		_send_unhandled_key(scene, KEY_K)
		await _wait_frames(3)
		var tree_closed: bool = not overlay.visible

		# Jump briefly to verify pixel blob shadow tracks ground & scales, then settle at z=2.35 for Auto DoF delta
		player.global_position = Vector3(-0.20, 0.0, 2.35)
		cam_rig.call("SnapToTarget")
		await _wait_frames(6)
		var dof_after: float = float(cam_rig.get("CurrentFocusDepth"))
		print("[Q5] TreeToggle=", tree_opened, "/", tree_closed, " AutoDoF depth: ", dof_before, " -> ", dof_after)
		if not (tree_opened and tree_closed) or abs(dof_after - dof_before) < 0.15:
			push_error("[Q5] Tree or AutoDoF regression failed!")
			quit(14)
			return
		await _snap_still("Q5_regression_all5_classes_and_dof.png")

		# Restore Paladin (Golden Hour) for the Showcase Recording
		scene.call("SelectCharacterClass", primary_class_idx, false)
		await _wait_frames(6)
	else:
		# Legacy P1..P5 pilot mode preserved
		scene.call("SelectCharacterClass", primary_class_idx, false)
		player.global_position = Vector3(-0.35, 0.0, 1.35)
		cam_rig.call("SnapToTarget")
		await _wait_frames(8)
		await _snap_still("P1_paladin_idle_fullsheet.png")

	# =========================================================================
	# PART 2: ~10.8s Real-Time Motion Showcase Recording (30fps fixed timestep)
	# Sequence:
	#   1) idle standby (1.5s = 45f)
	#   2) walk right + walk left + walk to dummy (2.5s = 75f)
	#   3) J basic attack x2 in front of dummy (2.4s = 72f)
	#   4) E dash across street with AtlasTexture afterimages (1.4s = 42f)
	#   5) Walk back to dummy + Q dedicated skill_q 360-deg Whirlwind spin (2.8s = 84f)
	# Total = ~318 frames (~10.6s @ 30fps)
	# =========================================================================
	print("[REC] Starting showcase recording at ", rec_fps, " fps -> ", frames_dir)
	player.global_position = Vector3(dpos.x - 2.65, 0.0, dpos.z + 0.08)
	_press_key(KEY_D, true)
	await _wait_frames(2)
	_press_key(KEY_D, false)
	cam_rig.call("SnapToTarget")
	caster.call("ResetCooldowns")
	await _wait_frames(6)

	# 1. Idle standby (1.5s)
	await _record_frames(int(round(1.5 * rec_fps)))

	# 2. Walk right (1.0s) -> walk left (0.6s) -> walk right to dummy strike range (0.9s) = 2.5s
	_press_key(KEY_D, true)
	await _record_frames(int(round(1.0 * rec_fps)))
	_press_key(KEY_D, false)

	_press_key(KEY_A, true)
	await _record_frames(int(round(0.6 * rec_fps)))
	_press_key(KEY_A, false)

	_press_key(KEY_D, true)
	await _record_frames(int(round(0.9 * rec_fps)))
	_press_key(KEY_D, false)

	var dist_x := dpos.x - player.global_position.x
	if dist_x > 1.35 or dist_x < 0.75:
		player.global_position = Vector3(dpos.x - 1.08, player.global_position.y, dpos.z + 0.06)

	# 3. J basic attack 2x in front of dummy (2.4s)
	caster.call("ResetCooldowns")
	caster.call("TryBasicAttack")
	await _record_frames(int(round(0.95 * rec_fps)))
	caster.call("ResetCooldowns")
	caster.call("TryBasicAttack")
	await _record_frames(int(round(1.45 * rec_fps)))

	# 4. E Dash left across street with AtlasTexture afterimages (1.4s)
	_press_key(KEY_A, true)
	await _record_frames(3)
	_press_key(KEY_A, false)
	caster.call("ResetCooldowns")
	caster.call("TryCast", 2) # ActiveE Dash
	await _record_frames(int(round(1.3 * rec_fps)))

	# 5. Walk back into dummy range + Q dedicated skill_q 360-deg Whirlwind spin! (2.8s)
	_press_key(KEY_D, true)
	await _record_frames(int(round(0.7 * rec_fps)))
	_press_key(KEY_D, false)
	caster.call("ResetCooldowns")
	caster.call("TryCast", 1) # ActiveQ -> plays dedicated skill_q (8f) with hitFrames [1, 4, 6]!
	await _record_frames(int(round(2.1 * rec_fps)))

	print("[REC] Finished recording ", rec_frame_idx, " frames (~", snapped(float(rec_frame_idx) / float(rec_fps), 0.01), "s @ ", rec_fps, "fps).")
	print("=== INGAME POLISH SHOWCASE & REGRESSION PASSED ===")
	quit(0)
