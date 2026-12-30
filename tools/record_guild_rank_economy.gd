extends SceneTree

# Fronteris 18-Tier Adventurer Rank (E-~S+) · 0G Byproduct Economy · Diorama 3-Fixes Verifier & 30fps Recorder.
# Modes (after `--`):
#   --stills-only : Unconstrained RTX 3060 Forward+ FPS + R1..R5 stills.
#   --record-only : --fixed-fps 30 capture of ~18s economy & promotion showcase into recordings/tmp_frames/.

const OUT_ROOT := "d:/Fronteris/captures/guild_rank_economy"
const STILLS_DIR := "d:/Fronteris/captures/guild_rank_economy/stills"
const RAW_DIR := "d:/Fronteris/captures/guild_rank_economy/stills/_raw_panels"
const FRAMES_DIR := "d:/Fronteris/captures/guild_rank_economy/recordings/tmp_frames"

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

func _grab_viewport() -> Image:
	await RenderingServer.frame_post_draw
	return root.get_texture().get_image()

func _save_png(full_path: String) -> void:
	var img := await _grab_viewport()
	img.save_png(full_path)
	print("[RANK-STILL] ", full_path, " (", img.get_width(), "x", img.get_height(), ")")

func _record_frames(count: int) -> void:
	for _i in range(count):
		await process_frame
		await RenderingServer.frame_post_draw
		var img := root.get_texture().get_image()
		img.save_png(FRAMES_DIR + ("/frame_%05d.png" % rec_frame_idx))
		rec_frame_idx += 1

func _measure_fps(label: String, frames: int = 80) -> Dictionary:
	await _wait_frames(16)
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
		push_error("[record_rank_econ] Failed to load world_root.tscn")
		quit(2)
		return

	var mgr := packed.instantiate()
	mgr.set("SaveSlotName", "verify_rank_economy")
	root.add_child(mgr)
	await _wait_frames(18)

	var cam_rig: Node = mgr.get("CameraRig")

	if mode_stills:
		DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
		var fps_report := {}

		# =====================================================================
		# R1: Capital Stone Fountain (Hollow 2-tier water + cascades + splashes!) & Open East Stagecoach Waiting Spot!
		# =====================================================================
		mgr.call("LoadRegionImmediate", "world_tree_capital", "Default", false)
		mgr.call("ApplyTimePresetByIndex", 1) # Golden Afternoon
		mgr.call("SelectCharacterClass", 0, false)
		mgr.call("SetHudVisible", false)

		# R1a: Close-up hero shot of hollow 2-tier fountain with turquoise water, falling pixel streams & splashes!
		_place_player(mgr, Vector3(-2.6, 0.12, 5.8), false)
		cam_rig.set("FollowOffset", Vector3(-1.4, 5.6, 11.4))
		cam_rig.set("PitchDegrees", -25.0)
		cam_rig.get("Camera").rotation_degrees = Vector3(-25.0, 0.0, 0.0)
		cam_rig.call("SnapToTarget")
		fps_report["00_capital_fountain"] = await _measure_fps("Ring0 Capital + Live Fountain (58x42)")
		await _save_png(RAW_DIR + "/r1_fountain_closeup.png")

		# R1b: Unobstructed sunlit East Stagecoach waiting spot (paladin 100% clear of roof shadows/eaves!)
		cam_rig.set("FollowOffset", Vector3(0.0, 10.2, 20.8))
		cam_rig.set("PitchDegrees", -24.0)
		cam_rig.get("Camera").rotation_degrees = Vector3(-24.0, 0.0, 0.0)
		mgr.call("SetHudVisible", true)
		_place_player(mgr, Vector3(16.0, 0.12, 1.4), true)
		await _wait_frames(14)
		await _save_png(RAW_DIR + "/r1_carriage_open_spot.png")

		# =====================================================================
		# R2: East Frontier — Strict 0G Monster Hunt (Byproducts ONLY: Slime Gel, Beast Hide & Horn Shard!)
		# =====================================================================
		mgr.call("LoadRegionImmediate", "east_frontier", "Default", false)
		mgr.call("ApplyTimePresetByIndex", 1)
		mgr.call("SetHudVisible", true)
		cam_rig.set("FollowOffset", Vector3(0.0, 10.6, 22.0))
		cam_rig.set("PitchDegrees", -24.0)
		cam_rig.get("Camera").rotation_degrees = Vector3(-24.0, 0.0, 0.0)

		var gold_before: int = mgr.call("GetGoldCount")
		var slime: Node3D = mgr.get("ActiveMapRoot").find_child("EastSlime_01", true, false)
		var boar: Node3D = mgr.get("ActiveMapRoot").find_child("EastBoar_01", true, false)
		_place_player(mgr, Vector3(2.4, 0.15, 2.8), true)
		if slime != null:
			slime.global_position = Vector3(0.8, 0.15, 2.6)
			slime.call("TakeHit", 300, Vector3(2.4, 0.15, 2.8), Color(1.0, 0.88, 0.38), false)
		if boar != null:
			boar.global_position = Vector3(4.6, 0.15, 2.4)
			await _wait_frames(6)
			boar.call("TakeHit", 350, Vector3(2.4, 0.15, 2.8), Color(1.0, 0.88, 0.38), false)
			var t_wait := Time.get_ticks_msec()
			while Time.get_ticks_msec() - t_wait < 240:
				await process_frame
		var gold_after: int = mgr.call("GetGoldCount")
		print("[R2-0G-CHECK] gold_before=", gold_before, " gold_after=", gold_after, " gel=", mgr.call("GetSlimeGelCount"), " hide=", mgr.call("GetHideCount"), " horn=", mgr.call("GetHornShardCount"))
		await _save_png(STILLS_DIR + "/R2_monster_0g_byproduct_drop.png")
		fps_report["01_east_frontier"] = await _measure_fps("Ring1 East Frontier (54x36)")

		# Also verify Boss Drop Popup +0.35m height clearance (R4d panel!)
		var eb: Node3D = mgr.get("ActiveMapRoot").find_child("EastBoss_TuskSovereign", true, false)
		if eb != null:
			_place_player(mgr, Vector3(9.4, 0.15, -7.2), true)
			await _wait_frames(8)
			var g_boss_before: int = mgr.call("GetGoldCount")
			eb.call("TakeHit", 1600, Vector3(9.4, 0.15, -7.2), Color(1.0, 0.88, 0.38), false)
			var t_bw := Time.get_ticks_msec()
			while Time.get_ticks_msec() - t_bw < 270:
				await process_frame
			print("[R4-BOSS-0G-CHECK] gold_before=", g_boss_before, " gold_after=", mgr.call("GetGoldCount"))
			await _save_png(RAW_DIR + "/r4_boss_drop_offset.png")

		# =====================================================================
		# R3: Capital [E-] Guild Board — Rank Bar, Repeatable Byproduct Deliveries & Locked [E+]/[D-] Bounties!
		# =====================================================================
		mgr.call("LoadRegionImmediate", "world_tree_capital", "Default", false)
		mgr.call("SetHudVisible", true)
		mgr.call("GrantResourceForDemo", "slime_gel", 1) # Now has 2 Slime Gel + 3 Hide + 1 Horn -> Deliveries ready!
		_place_player(mgr, Vector3(4.6, 0.12, -1.2), true)
		mgr.call("OpenGuildBoardOverlay")
		await _wait_frames(10)
		await _save_png(STILLS_DIR + "/R3_guild_board_rank_lock_and_turnin.png")

		# =====================================================================
		# R4: Sequential Promotions E- -> E -> E+ -> D- -> Unlocked Board, -12% Shop Discount & [D-] Boss Forge!
		# =====================================================================
		mgr.call("GrantResourceForDemo", "slime_gel", 4)
		mgr.call("GrantResourceForDemo", "hide", 2)
		mgr.call("GrantResourceForDemo", "horn_shard", 2)
		mgr.call("GrantResourceForDemo", "wood", 2)
		mgr.call("GrantResourceForDemo", "stone", 4)
		# Deliveries + Road Repair -> E- -> E -> E+
		mgr.call("DeliverOrCompleteQuestForDemo", "q_deliver_slime_gel")
		mgr.call("DeliverOrCompleteQuestForDemo", "q_deliver_beast_parts")
		mgr.call("AcceptQuestForDemo", "q_board_east_road")
		mgr.call("CompleteQuestForDemo", "q_board_east_road")
		mgr.call("AcceptQuestForDemo", "q_npc_rina_first_step")
		mgr.call("CompleteQuestForDemo", "q_npc_rina_first_step") # -> E+ (275 contrib)!
		# Accept & complete unlocked [E+] East Boss Bounty -> promotes E+ -> D- (455 contrib, -12% shop, +15% gold, Boss Forge unlocked!)
		mgr.call("AcceptQuestForDemo", "q_board_east_boss")
		mgr.call("CompleteQuestForDemo", "q_board_east_boss")
		print("[R4-PROMO-CHECK] rank=", mgr.call("GetAdventurerRankCode"), " contrib=", mgr.call("GetContribution"), " gold=", mgr.call("GetGoldCount"), " disc=", mgr.call("GetShopDiscountPercent"), "%")
		await _wait_frames(10)
		# R4a: Guild Board at [D-] showing golden Promotion Banner & UNLOCKED [D-] North Canyon Bounty!
		await _save_png(RAW_DIR + "/r4_promoted_guild_board.png")
		mgr.get("QuestOverlay").call("SetOpen", false)

		# R4b: Merchant Shop showing live -12% Rank Discount (50G -> 44G (-12%))!
		mgr.call("OpenFacilityOverlay", 0) # MerchantShop
		await _wait_frames(10)
		await _save_png(RAW_DIR + "/r4_shop_discount_12pct.png")
		mgr.get("FacilityOverlay").call("SetOpen", false)

		# R4c: Blacksmith Forge at [D-] showing BOTH Basic Forge & Boss Rare-Material Forge UNLOCKED (+ forge Boss Greatsword)!
		mgr.call("CraftRecipeForDemo", "craft_sovereign_greatsword")
		mgr.call("OpenFacilityOverlay", 1) # BlacksmithForge
		await _wait_frames(10)
		await _save_png(RAW_DIR + "/r4_forge_boss_unlocked.png")
		mgr.get("FacilityOverlay").call("SetOpen", false)

		# =====================================================================
		# R5: Save [F5] -> Reload [F9] -> [M] World Map & [P] Host Session Unified [D-] Rank (ZERO Lv/EXP!)
		# =====================================================================
		mgr.call("SetHostWaystoneScopeForDemo", 1) # Party Scope
		mgr.call("SaveHostWorldManual")
		await _wait_frames(6)
		var reload_ok: bool = mgr.call("ReloadHostWorldFromDisk")
		print("[R5-RELOAD-CHECK] reload_ok=", reload_ok, " rank=", mgr.call("GetAdventurerRankCode"), " contrib=", mgr.call("GetContribution"), " gold=", mgr.call("GetGoldCount"))
		await _wait_frames(10)

		var map_ovl: Node = mgr.get("MapOverlay")
		map_ovl.call("SetOpen", true)
		await _wait_frames(3)
		map_ovl.call("SelectRegion", "world_tree_capital")
		await _wait_frames(10)
		await _save_png(RAW_DIR + "/r5_map_rank_dminus.png")
		map_ovl.call("SetOpen", false)

		mgr.call("OpenHostSessionOverlay")
		await _wait_frames(10)
		await _save_png(RAW_DIR + "/r5_host_session_rank_dminus.png")
		mgr.get("HostOverlay").call("SetOpen", false)

		var f := FileAccess.open(OUT_ROOT + "/fps_metrics.json", FileAccess.WRITE)
		if f != null:
			f.store_string(JSON.stringify(fps_report, "  "))
			f.close()

	if mode_record:
		# =====================================================================
		# 30fps ~18s (540f) GUILD BYPRODUCT ECONOMY & 18-TIER RANK PROMOTION SHOWCASE!
		# =====================================================================
		print("[RANK-REC] Starting 30fps ~18s Guild Economy & Rank Promotion Showcase -> ", FRAMES_DIR)
		mgr.call("LoadRegionImmediate", "world_tree_capital", "Default", false)
		mgr.call("ApplyTimePresetByIndex", 1)
		mgr.call("SelectCharacterClass", 0, false)
		mgr.call("SetHudVisible", true)

		# 1. Flowing Capital Fountain Close-Up -> [E-] Guild Request Board (3.8s = 114f)
		_place_player(mgr, Vector3(-2.6, 0.12, 5.8), false)
		cam_rig.set("FollowOffset", Vector3(-1.4, 5.6, 11.4))
		cam_rig.set("PitchDegrees", -25.0)
		cam_rig.get("Camera").rotation_degrees = Vector3(-25.0, 0.0, 0.0)
		cam_rig.call("SnapToTarget")
		await _record_frames(54)

		cam_rig.set("FollowOffset", Vector3(0.0, 10.6, 22.0))
		cam_rig.set("PitchDegrees", -24.0)
		cam_rig.get("Camera").rotation_degrees = Vector3(-24.0, 0.0, 0.0)
		_place_player(mgr, Vector3(4.6, 0.12, -1.2), true)
		mgr.call("OpenGuildBoardOverlay")
		await _record_frames(60)
		mgr.get("QuestOverlay").call("SetOpen", false)

		# 2. East Frontier 0G Hunt (Slime + Boar -> Byproducts ONLY, 120G unchanged!) (4.0s = 120f)
		mgr.call("LoadRegionImmediate", "east_frontier", "Default", false)
		_place_player(mgr, Vector3(3.4, 0.15, 2.0), true)
		var s2: Node3D = mgr.get("ActiveMapRoot").find_child("EastSlime_01", true, false)
		var b2: Node3D = mgr.get("ActiveMapRoot").find_child("EastBoar_01", true, false)
		if s2 != null: s2.global_position = Vector3(4.5, 0.15, 2.2)
		if b2 != null: b2.global_position = Vector3(5.3, 0.15, 1.8)
		await _record_frames(18)
		if s2 != null: s2.call("TakeHit", 300, Vector3(3.4, 0.15, 2.0), Color(1.0, 0.88, 0.38), false)
		await _record_frames(22)
		if b2 != null: b2.call("TakeHit", 350, Vector3(3.4, 0.15, 2.0), Color(1.0, 0.88, 0.38), false)
		await _record_frames(46)
		# Defeat East Boss for Golden Tusk (+0.35m raised drop popup, 0G!)
		var eb2: Node3D = mgr.get("ActiveMapRoot").find_child("EastBoss_TuskSovereign", true, false)
		_place_player(mgr, Vector3(9.4, 0.15, -7.2), true)
		await _record_frames(12)
		if eb2 != null: eb2.call("TakeHit", 1600, Vector3(9.4, 0.15, -7.2), Color(1.0, 0.88, 0.38), false)
		await _record_frames(34)

		# 3. Return to Capital Guild Board -> Deliver Byproducts -> LIVE PROMOTIONS E- -> E -> E+ -> D-! (5.6s = 168f)
		mgr.call("LoadRegionImmediate", "world_tree_capital", "Default", false)
		mgr.call("GrantResourceForDemo", "slime_gel", 3)
		mgr.call("GrantResourceForDemo", "wood", 2)
		mgr.call("GrantResourceForDemo", "stone", 4)
		_place_player(mgr, Vector3(4.6, 0.12, -1.2), true)
		mgr.call("OpenGuildBoardOverlay")
		await _record_frames(24)
		mgr.call("DeliverOrCompleteQuestForDemo", "q_deliver_slime_gel")
		await _record_frames(26)
		mgr.call("DeliverOrCompleteQuestForDemo", "q_deliver_beast_parts") # PROMOTED E- -> E!
		await _record_frames(34)
		mgr.call("AcceptQuestForDemo", "q_board_east_road")
		mgr.call("CompleteQuestForDemo", "q_board_east_road")
		mgr.call("AcceptQuestForDemo", "q_npc_rina_first_step")
		mgr.call("CompleteQuestForDemo", "q_npc_rina_first_step") # PROMOTED E -> E+!
		await _record_frames(34)
		mgr.call("AcceptQuestForDemo", "q_board_east_boss")
		mgr.call("CompleteQuestForDemo", "q_board_east_boss") # PROMOTED E+ -> D-!
		await _record_frames(48)
		mgr.get("QuestOverlay").call("SetOpen", false)

		# 4. Unlocked -12% Shop Discount + [D-] Boss Greatsword Forge + [F5]/[F9] Host Save Reload! (4.8s = 144f)
		mgr.call("OpenFacilityOverlay", 0) # Merchant Shop -12%
		await _record_frames(42)
		mgr.call("OpenFacilityOverlay", 1) # Blacksmith Boss Greatsword Forge
		await _record_frames(18)
		mgr.call("CraftRecipeForDemo", "craft_sovereign_greatsword")
		await _record_frames(28)
		mgr.get("FacilityOverlay").call("SetOpen", false)

		mgr.call("SaveHostWorldManual")
		mgr.call("ReloadHostWorldFromDisk")
		mgr.call("OpenHostSessionOverlay")
		await _record_frames(48)
		mgr.get("HostOverlay").call("SetOpen", false)

		print("[RANK-REC] Finished recording ", rec_frame_idx, " frames (", snapped(float(rec_frame_idx) / 30.0, 0.01), "s)!")

	quit(0)
