extends SceneTree

# Forward+ (Vulkan / RTX 3060) HD-2D Diorama Benchmark Verifier & 30fps Showcase Recorder.
# Modes (pass via user args after `--`):
#   --stills-only : Run unconstrained real-time FPS benchmark (120 frames) + capture D1..D4 stills (~15s).
#   --record-only : Run with --fixed-fps 30 to capture ~15s (450f) showcase frames into recordings/tmp_frames/.

const OUT_ROOT := "d:/Fronteris/captures/hd2d_diorama_benchmark"
const STILLS_DIR := "d:/Fronteris/captures/hd2d_diorama_benchmark/stills"
const FRAMES_DIR := "d:/Fronteris/captures/hd2d_diorama_benchmark/recordings/tmp_frames"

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

func _grab_viewport() -> Image:
	await RenderingServer.frame_post_draw
	return root.get_texture().get_image()

func _save_still(name: String) -> void:
	var img := await _grab_viewport()
	var full := STILLS_DIR + "/" + name
	img.save_png(full)
	print("[DIORAMA-STILL] ", full, " (", img.get_width(), "x", img.get_height(), ")")

func _record_frames(count: int) -> void:
	for _i in range(count):
		await process_frame
		await RenderingServer.frame_post_draw
		var img := root.get_texture().get_image()
		img.save_png(FRAMES_DIR + ("/frame_%05d.png" % rec_frame_idx))
		rec_frame_idx += 1

func _run() -> void:
	var packed := load("res://scenes/hd2d_diorama_benchmark.tscn") as PackedScene
	if packed == null:
		push_error("[record_diorama] Failed to load res://scenes/hd2d_diorama_benchmark.tscn")
		quit(2)
		return

	var scene := packed.instantiate()
	root.add_child(scene)
	await _wait_frames(16)

	var glb_cnt: int = int(scene.get("GlbInstancesLoaded"))
	var roster_cnt: int = int(scene.get("RosterCount"))
	print("[DIORAMA-INIT] GLB instances=", glb_cnt, " | Roster=", roster_cnt, " | FOV=", scene.get("CurrentFov"))
	if glb_cnt < 30 or roster_cnt != 9:
		push_error("[DIORAMA-INIT] Expected >=30 GLB instances and 9 roster characters!")
		quit(10)
		return

	if mode_stills:
		# Disable VSync so we measure true unconstrained RTX 3060 Forward+ FPS!
		DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
		scene.call("ApplyTimePresetByIndex", 1) # Golden Afternoon (AgX + SSAO + SSIL + VolumetricFog + WaterPlanar)
		scene.call("SetCameraFov", 24.0)
		scene.call("SelectRosterCharacter", 0) # holy_knight
		scene.call("SetHudVisible", false)
		scene.call("SetPlayerWorldPosition", Vector3(0.0, 0.05, 0.65), true)
		await _wait_frames(25) # Warm up shaders & GI/SSIL/VolumetricFog temporal buffers

		var frame_ms: Array[float] = []
		var t_prev := Time.get_ticks_usec()
		for _f in range(120):
			await process_frame
			var t_now := Time.get_ticks_usec()
			frame_ms.append(float(t_now - t_prev) / 1000.0)
			t_prev = t_now
		frame_ms.sort()
		var sum_ms := 0.0
		for ms in frame_ms:
			sum_ms += ms
		var avg_ms := sum_ms / float(frame_ms.size())
		var avg_fps := 1000.0 / maxf(0.001, avg_ms)
		var p95_ms := frame_ms[int(frame_ms.size() * 0.95)]
		var p95_fps := 1000.0 / maxf(0.001, p95_ms)
		var max_ms := frame_ms[frame_ms.size() - 1]
		print("[FPS-BENCH] RTX 3060 1280x720 Forward+ (AgX+SSAO+SSIL+VolFog+PlanarWater): avg=", snapped(avg_fps, 0.1), " FPS (", snapped(avg_ms, 0.01), "ms) | p95=", snapped(p95_fps, 0.1), " FPS | worst=", snapped(max_ms, 0.01), "ms")

		# D1: Golden Afternoon Hero Shot (HUD Hidden, FOV 24, holy_knight center plaza)
		scene.call("SetHudVisible", false)
		scene.call("ApplyTimePresetByIndex", 1)
		scene.call("SetCameraFov", 24.0)
		scene.call("SelectRosterCharacter", 0)
		scene.call("SetPlayerWorldPosition", Vector3(0.0, 0.05, 0.65), true)
		await _wait_frames(12)
		await _save_still("D1_golden_afternoon_hero.png")

		# D2: Lantern Night Chiaroscuro Shot (HUD Hidden, FOV 24, holy_knight near warm west bridgehead lantern!)
		scene.call("ApplyTimePresetByIndex", 2) # LanternNight
		scene.call("SetPlayerWorldPosition", Vector3(-0.72, 0.05, 1.55), true)
		await _wait_frames(16)
		await _save_still("D2_night_lantern_chiaroscuro.png")

		# D3: Crisp Daylight Architectural & Stream Detail Shot (HUD Hidden, FOV 21 closer inspection!)
		scene.call("ApplyTimePresetByIndex", 0) # Daylight
		scene.call("SetCameraFov", 21.0)
		scene.call("SetPlayerWorldPosition", Vector3(0.0, 0.05, 1.70), true)
		await _wait_frames(16)
		await _save_still("D3_daylight_crisp_detail.png")

		# D4: All 9 Unaltered User Characters Staged Together in the Diorama!
		scene.call("ApplyTimePresetByIndex", 1) # Golden Afternoon
		scene.call("SetCameraFov", 24.0)
		scene.call("SetNineCharacterLineupVisible", true)
		await _wait_frames(16)
		await _save_still("D4_roster_9_lineup_in_diorama.png")
		scene.call("SetNineCharacterLineupVisible", false)

		var metrics := {
			"glb_instances_loaded": glb_cnt,
			"roster_count": roster_cnt,
			"resolution": "1280x720",
			"renderer": "Forward+ Vulkan (RTX 3060)",
			"tonemapper": "AgX",
			"avg_fps": snapped(avg_fps, 0.1),
			"avg_frame_ms": snapped(avg_ms, 0.01),
			"p95_fps": snapped(p95_fps, 0.1),
			"worst_frame_ms": snapped(max_ms, 0.01),
		}
		var f := FileAccess.open(OUT_ROOT + "/fps_metrics.json", FileAccess.WRITE)
		if f != null:
			f.store_string(JSON.stringify(metrics, "  "))
			f.close()

	if mode_record:
		# 30fps ~15.4s (462f) Showcase Recording:
		#   1) Golden Afternoon hero idle + plaza stroll (2.8s = 84f)
		#   2) Walk south across the Arched Stone Bridge (up & over!) and back to plaza (3.4s = 102f)
		#   3) Climb central stone stairs onto Upper Terrace in front of Guild Hall (2.6s = 78f)
		#   4) Cycle through ALL 9 unaltered user characters on plaza/stairs (3.2s = 96f)
		#   5) Time-of-Day sweep: Crisp Daylight [1] -> Golden Afternoon [2] -> Lantern Night [3] (3.4s = 102f)
		print("[DIORAMA-REC] Starting 30fps ~15.4s showcase -> ", FRAMES_DIR)
		scene.call("SetHudVisible", true)
		scene.call("ApplyTimePresetByIndex", 1) # Golden Afternoon
		scene.call("SetCameraFov", 24.0)
		scene.call("SelectRosterCharacter", 0) # holy_knight
		scene.call("SetPlayerWorldPosition", Vector3(-1.35, 0.05, 0.65), true)
		await _wait_frames(10)

		# 1. Plaza stroll east & center (2.8s = 84f)
		await _record_frames(20)
		_press_key(KEY_D, true); await _record_frames(38); _press_key(KEY_D, false)
		_press_key(KEY_A, true); await _record_frames(26); _press_key(KEY_A, false)

		# 2. Cross Arched Stone Bridge south -> pause on bridge apex -> walk north back to plaza! (3.4s = 102f)
		scene.call("SetPlayerWorldPosition", Vector3(0.0, 0.05, 1.85), true)
		await _record_frames(6)
		_press_key(KEY_S, true); await _record_frames(42); _press_key(KEY_S, false) # Walks smoothly up & over bridge arch!
		var p_bridge: Vector3 = scene.call("GetPlayerWorldPosition")
		print("[DIORAMA-WALK] Bridge walk pos=", p_bridge)
		await _record_frames(12)
		_press_key(KEY_W, true); await _record_frames(42); _press_key(KEY_W, false) # Walks back north across bridge to plaza!

		# 3. Walk straight north up the 7 beveled stone stairs onto Upper Terrace! (2.6s = 78f)
		scene.call("SetPlayerWorldPosition", Vector3(0.0, 0.05, -0.35), false)
		await _record_frames(4)
		_press_key(KEY_W, true); await _record_frames(52); _press_key(KEY_W, false) # Climbs stairs cleanly to y=+1.25!
		var p_terrace: Vector3 = scene.call("GetPlayerWorldPosition")
		print("[DIORAMA-WALK] Upper terrace pos=", p_terrace)
		_press_key(KEY_D, true); await _record_frames(12); _press_key(KEY_D, false)
		await _record_frames(10)

		# 4. Real-time showcase of all 9 unaltered user characters on center plaza! (3.2s = 96f)
		scene.call("SetPlayerWorldPosition", Vector3(0.0, 0.05, 0.55), false)
		for ci in range(9):
			scene.call("SelectRosterCharacter", ci)
			scene.call("SetFacingRight", (ci % 2 == 1))
			await _record_frames(10)
		await _record_frames(6)

		# 5. Time-of-Day lighting showcase (Daylight -> Golden Afternoon -> Lantern Night with L/R turn!) (3.4s = 102f)
		scene.call("SelectRosterCharacter", 0)
		scene.call("ApplyTimePresetByIndex", 0) # Crisp Daylight
		await _record_frames(28)
		scene.call("ApplyTimePresetByIndex", 1) # Golden Afternoon God-Rays
		await _record_frames(32)
		scene.call("ApplyTimePresetByIndex", 2) # Deep Lantern Night Chiaroscuro
		scene.call("SetFacingRight", false)
		await _record_frames(20)
		scene.call("SetFacingRight", true)
		await _record_frames(22)

		print("[DIORAMA-REC] Finished recording ", rec_frame_idx, " frames (", snapped(float(rec_frame_idx) / 30.0, 0.01), "s)!")

	quit(0)
