extends SceneTree

# Fronteris Guild · Regional World Bosses · Atomic Host Save Verifier & 30fps Showcase Recorder.
# Modes (pass via user args after `--`):
#   --stills-only : Unconstrained RTX 3060 Forward+ 3-map + Boss-combat FPS benchmark + G1..G6 raw stills.
#   --record-only : --fixed-fps 30 capture of ~27-29s core loop showcase into recordings/tmp_frames/.

const OUT_ROOT := "d:/Fronteris/captures/world_guild_boss_core"
const STILLS_DIR := "d:/Fronteris/captures/world_guild_boss_core/stills"
const RAW_DIR := "d:/Fronteris/captures/world_guild_boss_core/stills/_raw_panels"
const FRAMES_DIR := "d:/Fronteris/captures/world_guild_boss_core/recordings/tmp_frames"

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

func _grab_viewport() -> Image:
	await RenderingServer.frame_post_draw
	return root.get_texture().get_image()

func _save_png(full_path: String) -> void:
	var img := await _grab_viewport()
	img.save_png(full_path)
	print("[GUILD-BOSS-STILL] ", full_path, " (", img.get_width(), "x", img.get_height(), ")")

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
	await _wait_frames(18)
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

func _place_player(mgr: Node, pos: Vector3, snap_cam: bool = true) -> void:
	var player: Node3D = mgr.get("Player")
	if player != null:
		player.global_position = pos
		player.call("ResetForMapTransition")
	if snap_cam:
		var cam_rig: Node = mgr.get("CameraRig")
		if cam_rig != null:
			cam_rig.call("SnapToTarget")

func _run() -> void:
	var packed: PackedScene = load("res://scenes/world/world_root.tscn")
	if packed == null:
		push_error("[record_guild_boss] Failed to load world_root.tscn")
		quit(2)
		return

	var mgr := packed.instantiate()
	mgr.set("SaveSlotName", "verify_guild_boss")
	root.add_child(mgr)
	await _wait_frames(18)

	var cam_rig: Node = mgr.get("CameraRig")
	var skill_caster: Node = mgr.get("SkillCaster")

	if mode_stills:
		DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
		var fps_report := {}

		# =====================================================================
		# G1: Central Capital — Refined subtle Waystone aura revealing FULL World Tree + Guild Hall/Board/Rina('!') + separated Training!
		# =====================================================================
		mgr.call("LoadRegionImmediate", "world_tree_capital", "Default", false)
		mgr.call("ApplyTimePresetByIndex", 1) # Golden Afternoon
		mgr.call("SelectCharacterClass", 0, false) # Paladin
		mgr.call("SetHudVisible", false)
		_place_player(mgr, Vector3(2.4, 0.12, 1.8), true)
		cam_rig.set("FollowOffset", Vector3(0.8, 12.2, 27.6))
		cam_rig.set("PitchDegrees", -19.5)
		cam_rig.get("Camera").rotation_degrees = Vector3(-19.5, 0.0, 0.0)
		cam_rig.call("SnapToTarget")
		fps_report["00_world_tree_capital"] = await _measure_fps("Ring0 Capital + Guild Hall (58x42)")
		await _save_png(STILLS_DIR + "/G1_capital_world_tree_and_guild_hall.png")

		# Restore gameplay camera
		cam_rig.set("FollowOffset", Vector3(0.0, 10.6, 22.0))
		cam_rig.set("PitchDegrees", -24.0)
		cam_rig.get("Camera").rotation_degrees = Vector3(-24.0, 0.0, 0.0)

		# =====================================================================
		# G3: Guild Request Board UI & NPC Short Story Quest + Right-Middle Mini Tracker!
		# =====================================================================
		mgr.call("SetHudVisible", true)
		_place_player(mgr, Vector3(4.6, 0.12, -1.2), true)
		mgr.call("OpenGuildBoardOverlay")
		await _wait_frames(10)
		await _save_png(RAW_DIR + "/g3_guild_board.png")
		mgr.get("QuestOverlay").call("SetOpen", false)

		# Accept 2 Guild quests + open Rina's NPC Short Story Quest so both NPC dialog & QuestTrackerHud show!
		mgr.call("AcceptQuestForDemo", "q_board_east_road")
		mgr.call("AcceptQuestForDemo", "q_board_east_boss")
		mgr.call("AcceptQuestForDemo", "q_npc_rina_first_step")
		_place_player(mgr, Vector3(6.6, 0.12, -1.4), true)
		mgr.call("OpenNpcQuestOverlay", "guild_rina")
		await _wait_frames(10)
		await _save_png(RAW_DIR + "/g3_npc_story_tracker.png")
		mgr.get("QuestOverlay").call("SetOpen", false)

		# =====================================================================
		# G2: Phase 1 Fixes Verification — Extended East Coach Highway + Unobstructed Cable Car Canyon Vista!
		# =====================================================================
		mgr.call("SetHudVisible", false)
		# G2a: Stagecoach driving cleanly past East Arch Gate down extended lantern-lit forest road!
		var east_coach = mgr.get("ActiveMapRoot").find_child("EastStagecoachStation", true, false)
		if east_coach != null:
			east_coach.call("PreviewDepartureOffset", 0.72) # Right outside East Arch Gate on extended cobble road!
			_place_player(mgr, Vector3(26.5, 0.12, 0.5), true)
			cam_rig.set("FollowOffset", Vector3(-0.6, 9.2, 20.0))
			cam_rig.set("PitchDegrees", -23.0)
			cam_rig.get("Camera").rotation_degrees = Vector3(-23.0, 0.0, 0.0)
			cam_rig.call("SnapToTarget")
		await _wait_frames(14)
		await _save_png(RAW_DIR + "/g2_east_road_stagecoach.png")
		if east_coach != null:
			east_coach.call("ResetVehicleToHome")

		# G2b: Cliff Cable Car gliding out over canyon with ZERO roof occlusion (live ride camera override!)
		var north_cc = mgr.get("ActiveMapRoot").find_child("NorthCableCarStation", true, false)
		if north_cc != null:
			var veh: Node3D = north_cc.get("VehicleRoot")
			if veh != null:
				veh.position = veh.position + Vector3(0.0, 0.45, -4.6)
				_place_player(mgr, veh.global_position + Vector3(0.0, 0.18, 0.0), false)
				cam_rig.call("SetRideCameraOverride", Vector3(5.6, 6.8, 11.4), -22.5, 22.0)
				cam_rig.call("SnapToTarget")
				cam_rig.get("Camera").rotation_degrees = Vector3(-22.5, 22.0, 0.0)
		await _wait_frames(16)
		await _save_png(RAW_DIR + "/g2_cable_car_open_vista.png")
		cam_rig.call("ClearRideCameraOverride")
		cam_rig.set("FollowOffset", Vector3(0.0, 10.6, 22.0))
		cam_rig.set("PitchDegrees", -24.0)
		cam_rig.get("Camera").rotation_degrees = Vector3(-24.0, 0.0, 0.0)

		# =====================================================================
		# G4: East Frontier World Boss (대지 뿔멧돼지 군주) — Telegraph + 2.5s Break Visual Stagger CC + Boss FPS!
		# =====================================================================
		mgr.call("LoadRegionImmediate", "east_frontier", "Default", false)
		mgr.call("ApplyTimePresetByIndex", 1)
		mgr.call("SetHudVisible", true)
		var east_boss: Node3D = mgr.get("ActiveMapRoot").find_child("EastBoss_TuskSovereign", true, false)
		if east_boss != null:
			_place_player(mgr, Vector3(9.4, 0.15, -7.2), true)
			east_boss.call("ForceTelegraphForShowcase", 1, Vector3(9.4, 0.15, -7.2)) # Red-amber GroundSlam ring!
			await _wait_frames(10)
			fps_report["01_east_frontier_boss_combat"] = await _measure_fps("Ring1 East Frontier + Boss Combat (54x36)")
			# Refresh telegraph right before capture in case benchmark elapsed 0.95s!
			east_boss.call("ForceTelegraphForShowcase", 1, Vector3(9.4, 0.15, -7.2))
			await _wait_frames(8)
			await _save_png(RAW_DIR + "/g4_east_boss_telegraph.png")

			# Now trigger 2.5s BREAK Visual Stagger CC + follow-up Q slash (1.5x break damage, golden star icon, ZERO "[경직]" text!)
			east_boss.call("ForceBreakForShowcase", Vector3(9.4, 0.15, -7.2))
			if skill_caster != null:
				skill_caster.call("TryCast", 1)
			east_boss.call("TakeHit", 120, Vector3(9.4, 0.15, -7.2), Color(1.0, 0.86, 0.34), true)
			var t_b := Time.get_ticks_msec()
			while Time.get_ticks_msec() - t_b < 140:
				await process_frame
			print("[G4-BOSS-BREAK] broken=", east_boss.get("IsBroken"), " icon=", east_boss.get("IsStaggerIconVisible"), " hp=", east_boss.get("CurrentHp"))
			await _save_png(RAW_DIR + "/g4_east_boss_break_cc.png")

			# Defeat East Boss to earn Golden Tusk & fulfill Guild Boss Quest for G6 save/reload test!
			east_boss.call("TakeHit", 2000, Vector3(9.4, 0.15, -7.2), Color(1.0, 0.86, 0.34), false)
			await _wait_frames(8)

		# =====================================================================
		# G5: North Uncharted Canyon — Ancient Moss Rune Warden Arena (Cyan Rune Telegraph + Waystone Bypass Choice!)
		# =====================================================================
		mgr.call("LoadRegionImmediate", "north_uncharted", "FromCableCar", false)
		mgr.call("ApplyTimePresetByIndex", 1)
		mgr.call("SetHudVisible", true)
		# Clear uncharted fog via Waystone OR preview crisp twilight arena — wait, show boss right before waystone dais in atmospheric twilight!
		var north_boss: Node3D = mgr.get("ActiveMapRoot").find_child("NorthBoss_MossWarden", true, false)
		if north_boss != null:
			_place_player(mgr, Vector3(-2.6, 0.15, -6.2), true)
			cam_rig.set("FollowOffset", Vector3(0.0, 11.4, 23.0))
			cam_rig.set("PitchDegrees", -23.0)
			cam_rig.get("Camera").rotation_degrees = Vector3(-23.0, 0.0, 0.0)
			cam_rig.call("SnapToTarget")
			# Install waystone slightly AFTER or keep partial mist? Let's keep natural uncharted mist OR clear fog so Boss + Waystone Dais both read crisply!
			# Actually let's install North Waystone first under Party scope so G5 & G6 show clear dramatic canyon + Boss Arena + glowing Waystone Dais behind!
			mgr.call("SetHostWaystoneScopeForDemo", 1) # Party Scope
			_place_player(mgr, Vector3(0.0, 2.70, -11.6), false)
			await _wait_frames(4)
			mgr.call("TryInteractNearest") # Installs North Waystone under Party scope (clearing fog!)
			var t_f := Time.get_ticks_msec()
			while Time.get_ticks_msec() - t_f < 1350:
				await process_frame
			_place_player(mgr, Vector3(-2.8, 0.15, -6.0), true)
			mgr.call("ClearToast")
			north_boss.call("ForceTelegraphForShowcase", 0, Vector3(-2.8, 0.15, -6.0)) # Cyan RuneNova warning ring!
			await _wait_frames(8)
			fps_report["02_north_uncharted_boss_arena"] = await _measure_fps("Ring2 North Uncharted + Boss Arena (54x38)")
			north_boss.call("ForceTelegraphForShowcase", 0, Vector3(-2.8, 0.15, -6.0))
			await _wait_frames(8)
			await _save_png(STILLS_DIR + "/G5_north_world_boss_and_waystone_choice.png")

			# Defeat North Boss too so both boss kills & Boss Armor exist for G6!
			north_boss.call("TakeHit", 3000, Vector3(-2.8, 0.15, -6.0), Color(0.42, 0.94, 1.0), false)
			await _wait_frames(8)

		# =====================================================================
		# G6: [P] Personal/Party Host Session & Atomic JSON Save -> Reload Persistence Proof!
		# =====================================================================
		mgr.call("LoadRegionImmediate", "world_tree_capital", "Default", false)
		cam_rig.set("FollowOffset", Vector3(0.0, 10.6, 22.0))
		cam_rig.set("PitchDegrees", -24.0)
		cam_rig.get("Camera").rotation_degrees = Vector3(-24.0, 0.0, 0.0)
		mgr.call("SetHudVisible", true)
		mgr.call("GrantResourceForDemo", "stone", 4)
		mgr.call("GrantResourceForDemo", "hide", 4)
		mgr.call("CompleteQuestForDemo", "q_board_east_boss")
		mgr.call("CompleteQuestForDemo", "q_npc_rina_first_step")
		mgr.call("CraftRecipeForDemo", "craft_sovereign_greatsword") # Forges +34 ATK Boss Greatsword!
		mgr.call("CraftRecipeForDemo", "craft_warden_aegis_armor")   # Forges +28 DEF Boss Aegis Armor!
		mgr.call("SaveHostWorldManual")
		await _wait_frames(8)

		# G6a: Open [P] Host World & Party Session Panel
		mgr.call("OpenHostSessionOverlay")
		await _wait_frames(10)
		await _save_png(RAW_DIR + "/g6_host_session_panel.png")
		mgr.get("HostOverlay").call("SetOpen", false)

		# G6b: Live Reload from Atomic JSON file [F9] -> Open Blacksmith UI proving Boss Gear + Gold + Quests survived reload!
		var reload_ok: bool = mgr.call("ReloadHostWorldFromDisk")
		print("[G6-RELOAD-CHECK] reload_ok=", reload_ok, " gold=", mgr.call("GetGoldCount"))
		await _wait_frames(10)
		mgr.call("OpenFacilityOverlay", 1) # Blacksmith Forge showing BOTH boss weapons/armor [장착 중]!
		await _wait_frames(10)
		await _save_png(RAW_DIR + "/g6_after_save_reload.png")
		mgr.get("FacilityOverlay").call("SetOpen", false)

		var f := FileAccess.open(OUT_ROOT + "/fps_metrics.json", FileAccess.WRITE)
		if f != null:
			f.store_string(JSON.stringify(fps_report, "  "))
			f.close()

	if mode_record:
		# =====================================================================
		# 30fps ~28s CORE LOOP SHOWCASE:
		# Capital World Tree + Guild Board -> Rina Quest -> Extended East Road Stagecoach ->
		# East Boss (Telegraph + Break CC + Defeat) -> Open Cable Car Vista ->
		# North Boss (RuneNova) -> [P] Host Session Save & Guild Turn-In!
		# =====================================================================
		print("[GUILD-BOSS-REC] Starting 30fps ~28s Core Loop Showcase -> ", FRAMES_DIR)
		mgr.call("LoadRegionImmediate", "world_tree_capital", "Default", true)
		mgr.call("ApplyTimePresetByIndex", 1)
		mgr.call("SelectCharacterClass", 0, false)
		mgr.call("SetHudVisible", true)
		mgr.call("SetHostWaystoneScopeForDemo", 1) # Party Scope
		_place_player(mgr, Vector3(1.8, 0.12, 1.4), true)
		await _wait_frames(10)

		# 1. Capital World Tree (subtle Waystone aura!) -> Walk to Guild Board & accept Boss Hunt + Rina Short Quest (5.2s = 156f)
		await _record_frames(28)
		_place_player(mgr, Vector3(4.6, 0.12, -1.3), true)
		await _record_frames(14)
		mgr.call("OpenGuildBoardOverlay")
		await _record_frames(22)
		mgr.call("AcceptQuestForDemo", "q_board_east_boss")
		mgr.call("AcceptQuestForDemo", "q_board_north_canyon")
		await _record_frames(22)
		mgr.get("QuestOverlay").call("SetOpen", false)

		_place_player(mgr, Vector3(6.8, 0.12, -1.5), true)
		await _record_frames(12)
		mgr.call("OpenNpcQuestOverlay", "guild_rina")
		await _record_frames(18)
		mgr.call("AcceptQuestForDemo", "q_npc_rina_first_step")
		await _record_frames(20)
		mgr.get("QuestOverlay").call("SetOpen", false)
		await _record_frames(18)

		# 2. East Stagecoach departs smoothly down the EXTENDED lantern-lit forest road! (~4.4s)
		_place_player(mgr, Vector3(16.0, 0.12, 0.8), true)
		await _record_frames(14)
		mgr.call("TryInteractNearest")
		await _record_until_transition_done(mgr, 155)
		await _record_frames(10)

		# 3. East Frontier World Boss (대지 뿔멧돼지 군주): Telegraph -> 2.5s Break Visual Stagger CC -> Defeat! (~5.5s = 165f)
		var eb: Node3D = mgr.get("ActiveMapRoot").find_child("EastBoss_TuskSovereign", true, false)
		_place_player(mgr, Vector3(9.4, 0.15, -7.2), true)
		if eb != null:
			eb.call("ForceTelegraphForShowcase", 1, Vector3(9.4, 0.15, -7.2))
		await _record_frames(34)
		if eb != null:
			eb.call("ForceBreakForShowcase", Vector3(9.4, 0.15, -7.2))
		if skill_caster != null:
			skill_caster.call("TryCast", 1)
		if eb != null:
			eb.call("TakeHit", 160, Vector3(9.4, 0.15, -7.2), Color(1.0, 0.86, 0.34), true)
		await _record_frames(46)
		if eb != null:
			eb.call("TakeHit", 1500, Vector3(9.4, 0.15, -7.2), Color(1.0, 0.88, 0.34), false)
		await _record_frames(34)

		# 4. Open Cliff Cable Car Canyon Crossing (ZERO roof occlusion with dedicated ride camera!) (~4.8s)
		mgr.call("LoadRegionImmediate", "world_tree_capital", "FromCableCar", false)
		_place_player(mgr, Vector3(8.0, 2.35, -12.4), true)
		await _record_frames(14)
		mgr.call("TryInteractNearest") # Triggers live CableCar departure with open canyon vista camera!
		await _record_until_transition_done(mgr, 165)
		await _record_frames(10)

		# 5. North Uncharted Canyon — Ancient Moss Rune Warden Boss Encounter + RuneNova Telegraph! (~3.2s = 96f)
		_place_player(mgr, Vector3(0.0, 2.70, -11.6), true)
		await _record_frames(12)
		mgr.call("TryInteractNearest") # Install First Waystone (Party scope) -> clears fog!
		await _record_frames(48)
		var nb: Node3D = mgr.get("ActiveMapRoot").find_child("NorthBoss_MossWarden", true, false)
		_place_player(mgr, Vector3(-2.6, 0.15, -6.2), true)
		if nb != null:
			nb.call("ForceTelegraphForShowcase", 0, Vector3(-2.6, 0.15, -6.2))
		await _record_frames(40)
		if nb != null:
			nb.call("ForceBreakForShowcase", Vector3(-2.6, 0.15, -6.2))
		if skill_caster != null:
			skill_caster.call("TryCast", 1)
		await _record_frames(38)

		# 6. Return to Capital -> Guild Turn-In & [P] Host Party Session + Atomic Save Finale! (~4.5s = 135f)
		mgr.call("LoadRegionImmediate", "world_tree_capital", "Default", false)
		_place_player(mgr, Vector3(4.6, 0.12, -1.2), true)
		mgr.call("OpenGuildBoardOverlay")
		await _record_frames(16)
		mgr.call("CompleteQuestForDemo", "q_board_east_boss")
		mgr.call("CompleteQuestForDemo", "q_board_north_canyon")
		await _record_frames(24)
		mgr.get("QuestOverlay").call("SetOpen", false)

		mgr.call("SaveHostWorldManual")
		mgr.call("OpenHostSessionOverlay")
		await _record_frames(46)
		mgr.get("HostOverlay").call("SetOpen", false)
		await _record_frames(18)

		print("[GUILD-BOSS-REC] Finished recording ", rec_frame_idx, " frames (", snapped(float(rec_frame_idx) / 30.0, 0.01), "s)!")

	quit(0)
