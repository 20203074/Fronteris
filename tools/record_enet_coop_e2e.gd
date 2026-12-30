extends SceneTree

const BASE_DIR := "d:/Fronteris/captures/enet_party_multiplayer"
const RAW_DIR := BASE_DIR + "/stills/_raw_panels"
const SYNC_DIR := BASE_DIR + "/_sync"
const REC_DIR := BASE_DIR + "/recordings/tmp_frames"

const INVITE_CODE := "COOP42"
const GAME_PORT := 24560
const BEACON_PORT := 24561

var _role := "host"
var _mode := "e2e"
var _recording := false
var _frame_idx := 0

func _init() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--role="):
			_role = arg.substr(7).to_lower()
		elif arg.begins_with("--mode="):
			_mode = arg.substr(7).to_lower()

	DirAccess.make_dir_recursive_absolute(RAW_DIR)
	DirAccess.make_dir_recursive_absolute(SYNC_DIR)
	DirAccess.make_dir_recursive_absolute(REC_DIR)

	var packed: PackedScene = load("res://scenes/world/world_root.tscn")
	var world: Node = packed.instantiate()
	root.add_child(world)
	call_deferred("_run", world)

func _wait_frames(n: int) -> void:
	for _i in range(n):
		await process_frame
		if _recording:
			_save_rec_frame()

func _wait_seconds(sec: float, fps_hint: float = 30.0) -> void:
	if _recording:
		var frames: int = maxi(1, int(round(sec * fps_hint)))
		await _wait_frames(frames)
		return
	var end_ms := Time.get_ticks_msec() + int(round(sec * 1000.0))
	while Time.get_ticks_msec() < end_ms:
		await process_frame

func _save_rec_frame() -> void:
	var img: Image = root.get_viewport().get_texture().get_image()
	img.save_png("%s/frame_%05d.png" % [REC_DIR, _frame_idx])
	_frame_idx += 1

func _capture_raw(filename: String) -> void:
	await RenderingServer.frame_post_draw
	var img: Image = root.get_viewport().get_texture().get_image()
	var full := "%s/%s" % [RAW_DIR, filename]
	img.save_png(full)
	print("[ENET-STILL] %s (%dx%d)" % [full, img.get_width(), img.get_height()])

func _write_flag(name: String, payload: Dictionary = {}) -> void:
	var f := FileAccess.open("%s/%s.json" % [SYNC_DIR, name], FileAccess.WRITE)
	if f != null:
		f.store_string(JSON.stringify(payload))
		f.close()

func _read_flag(name: String) -> Dictionary:
	var path := "%s/%s.json" % [SYNC_DIR, name]
	if not FileAccess.file_exists(path):
		return {}
	var txt := FileAccess.get_file_as_string(path)
	var parsed = JSON.parse_string(txt)
	return parsed if typeof(parsed) == TYPE_DICTIONARY else {}

func _wait_flag(name: String, timeout_sec: float = 28.0) -> bool:
	var path := "%s/%s.json" % [SYNC_DIR, name]
	var end_ms := Time.get_ticks_msec() + int(round(timeout_sec * 1000.0))
	while Time.get_ticks_msec() < end_ms:
		if FileAccess.file_exists(path):
			return true
		await process_frame
		if _recording:
			_save_rec_frame()
	print("[ENET-%s] TIMEOUT waiting for flag '%s'" % [_role.to_upper(), name])
	return false

func _write_json(path: String, data: Dictionary) -> void:
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f != null:
		f.store_string(JSON.stringify(data, "  "))
		f.close()

func _find_boss(world: Node, boss_id: String) -> Node:
	for n in get_nodes_in_group("world_bosses"):
		if is_instance_valid(n) and str(n.get("BossId")) == boss_id:
			return n
	return null

func _place_player(world: Node, pos: Vector3, face_dir: Vector3) -> void:
	var player: Node3D = world.get("Player")
	var cam: Node = world.get("CameraRig")
	player.global_position = pos
	player.call("ResetForMapTransition")
	player.call("SetFacingDirectionForDemo", face_dir)
	if cam != null:
		cam.call("SnapToTarget")

func _run(world: Node) -> void:
	await _wait_frames(10)
	if _role == "ui_fixes":
		await _run_ui_fixes(world)
	elif _role == "host" and _mode == "e2e":
		await _run_host_e2e(world)
	elif _role == "guest" and _mode == "e2e":
		await _run_guest_e2e(world)
	elif _role == "host" and _mode == "record":
		await _run_host_record(world)
	elif _role == "guest" and _mode == "record":
		await _run_guest_record(world)
	else:
		print("[ENET] Unknown role/mode: %s / %s" % [_role, _mode])
	quit(0)

# =========================================================================
# MODE A: N1 UI Fixes (y=2.95m Boss Drop Popup + No-Clip [D-] Guild Board)
# =========================================================================
func _run_ui_fixes(world: Node) -> void:
	world.set("AutoSaveEnabled", false)
	world.call("SelectCharacterClass", 0, false)
	world.call("ApplyTimePresetByIndex", 1)

	# 1) Capture [D-] Guild Board with 2-line wrapped bottom card completely unclipped!
	world.call("GrantResourceForDemo", "slime_gel", 8)
	world.call("GrantResourceForDemo", "hide", 4)
	world.call("GrantResourceForDemo", "horn_shard", 4)
	world.call("GrantResourceForDemo", "wood", 4)
	world.call("GrantResourceForDemo", "stone", 4)
	world.call("DeliverOrCompleteQuestForDemo", "q_deliver_slime_gel")
	world.call("DeliverOrCompleteQuestForDemo", "q_deliver_beast_parts")
	world.call("AcceptQuestForDemo", "q_board_east_road")
	world.call("DeliverOrCompleteQuestForDemo", "q_board_east_road")
	world.call("DeliverOrCompleteQuestForDemo", "q_deliver_slime_gel")
	world.call("DeliverOrCompleteQuestForDemo", "q_deliver_beast_parts")
	world.call("DeliverOrCompleteQuestForDemo", "q_deliver_slime_gel")
	world.call("DeliverOrCompleteQuestForDemo", "q_deliver_beast_parts")
	world.call("OpenGuildBoardOverlay")
	await _wait_frames(8)
	await _capture_raw("n1_guild_board_noclip.png")
	world.get("QuestOverlay").call("SetOpen", false)

	# 2) Capture World Boss defeat with adjusted y=2.95m byproduct drop popup (clear of BOTH damage hit & top-right toast!)
	world.call("LoadRegionImmediate", "east_frontier", "Default", false)
	await _wait_frames(8)
	_place_player(world, Vector3(9.8, 0.15, -7.4), Vector3(1, 0, 0))
	await _wait_frames(5)
	var boss := _find_boss(world, "east_tusk_sovereign")
	if boss != null:
		boss.call("TakeHit", 1600, Vector3(9.8, 0.15, -7.4), Color(1.0, 0.88, 0.36, 1.0), true)
	await _wait_seconds(0.24)
	await _capture_raw("n1_boss_popup_295m.png")
	print("[N1-UI-FIX] Completed N1 UI fix panels.")

# =========================================================================
# MODE B1: LIVE 2P ENET E2E — HOST PROCESS (Forward+ Vulkan, Paladin)
# =========================================================================
func _run_host_e2e(world: Node) -> void:
	var metrics := {}
	world.set("SaveSlotName", "enet_host_e2e")
	world.set("AutoSaveEnabled", true)
	world.call("SetHostPlayerNameForDemo", "호스트 개척자")
	world.call("SelectCharacterClass", 0, false) # Paladin
	world.call("ApplyTimePresetByIndex", 1)
	_place_player(world, Vector3(-1.4, 0.10, 3.0), Vector3(1, 0, 0))
	await _wait_frames(8)

	# STEP 1: Open real ENet server (:24560) + LAN UDP beacon (:24561) with Personal scope
	world.call("SetHostWaystoneScopeForDemo", 0) # Personal
	var host_ok: bool = world.call("StartENetHostForDemo", GAME_PORT, BEACON_PORT, INVITE_CODE)
	metrics["step1_host_started"] = host_ok
	metrics["invite_code"] = world.call("GetHostInviteCodeForDemo")
	_write_flag("host_ready", {"code": INVITE_CODE, "port": GAME_PORT})

	# Wait for Guest to discover via 6-char LAN beacon & join!
	var joined := false
	var t0 := Time.get_ticks_msec()
	while Time.get_ticks_msec() - t0 < 20000:
		await process_frame
		if int(world.call("GetActivePartyCount")) >= 2 and int(world.call("GetVisibleRemoteAvatarCount")) >= 1:
			joined = true
			break
	metrics["step1_guest_joined"] = joined
	metrics["step1_party_count"] = int(world.call("GetActivePartyCount"))
	metrics["step1_visible_avatars"] = int(world.call("GetVisibleRemoteAvatarCount"))
	print("[E2E-HOST] Step 1 joined=%s count=%d avatars=%d" % [str(joined), metrics["step1_party_count"], metrics["step1_visible_avatars"]])

	# Capture Host [P] room showing 2/4 live party!
	world.call("OpenHostSessionOverlay")
	await _wait_frames(6)
	await _capture_raw("n2_host_room_2of4.png")
	world.get("HostOverlay").call("SetOpen", false)
	await _wait_frames(4)
	_write_flag("host_n2_done", {})

	# STEP 2: Capital 2P uncapped RTX 3060 Forward+ FPS benchmark + Guest move + facing flip + Skill VFX -> N3!
	DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
	await _wait_frames(6)
	var fps_samples: Array[float] = []
	for _f in range(45):
		var dt0 := Time.get_ticks_usec()
		await process_frame
		var dt_ms := float(Time.get_ticks_usec() - dt0) / 1000.0
		if dt_ms > 0.1:
			fps_samples.append(1000.0 / dt_ms)
	var sum_fps := 0.0
	for v in fps_samples: sum_fps += v
	var avg_fps: float = sum_fps / float(maxi(1, fps_samples.size()))
	metrics["step6_host_2p_avg_fps"] = snappedf(avg_fps, 0.1)
	print("[E2E-HOST] Step 6 2P Forward+ FPS (vsync off): avg=%.1f FPS" % avg_fps)

	await _wait_flag("guest_step2_moved", 20.0)
	await _wait_seconds(0.45) # Let 20Hz lerp settle smoothly!
	var move_info := _read_flag("guest_step2_moved")
	var guest_actual := Vector3(float(move_info.get("x", 0.0)), float(move_info.get("y", 0.0)), float(move_info.get("z", 0.0)))
	var remote_pos: Vector3 = world.call("GetFirstRemoteAvatarPosition")
	var pos_err := Vector2(remote_pos.x - guest_actual.x, remote_pos.z - guest_actual.z).length()
	metrics["step2_remote_pos_err_m"] = snappedf(pos_err, 0.001)
	metrics["step2_remote_facing_right"] = bool(world.call("GetFirstRemoteAvatarFacingRight"))
	print("[E2E-HOST] Step 2 remote_pos=(%.2f,%.2f) actual=(%.2f,%.2f) err=%.3fm facingRight=%s" % [remote_pos.x, remote_pos.z, guest_actual.x, guest_actual.z, pos_err, str(metrics["step2_remote_facing_right"])])

	# Trigger synchronized Skill VFX capture in Capital!
	_write_flag("host_step2_cast_go", {})
	var caster: Node = world.get("SkillCaster")
	caster.call("ResetCooldowns")
	caster.call("TryCast", 1) # SkillSlot.ActiveQ (Paladin Whirlwind)
	await _wait_seconds(0.28)
	metrics["step2_remote_skill_vfx_received"] = int(world.call("GetRemoteSkillVfxCount"))
	await _capture_raw("n3_capital_host.png")
	_write_flag("host_step2_done", {})

	# STEP 3: East Frontier World Boss 2P Cooperative Break & 0G Byproduct Defeat -> N4!
	world.call("LoadRegionImmediate", "east_frontier", "Default", false)
	await _wait_frames(8)
	_place_player(world, Vector3(9.4, 0.15, -7.4), Vector3(1, 0, 0))
	var boss := _find_boss(world, "east_tusk_sovereign")
	if boss != null:
		boss.global_position = Vector3(11.8, 0.15, -7.8)
		boss.call("ForceTelegraphForShowcase", 1, Vector3(9.4, 0.15, -7.4))
	await _wait_frames(6)
	_write_flag("host_step3_ready", {})
	await _wait_flag("guest_step3_ready", 20.0)
	await _wait_seconds(0.35)

	var gold_before_boss := int(world.call("GetGoldCount"))
	# Host lands 1 opening strike (+38 break), then Guest fires [Q] arrows via RPC -> triggers real co-op BREAK!
	if boss != null:
		boss.call("TakeHit", 160, Vector3(9.4, 0.15, -7.4), Color(1.0, 0.88, 0.42, 1.0), false)
	_write_flag("host_step3_attack_now", {})

	# Wait until Guest's networked arrows push Boss into BREAK!
	var t_brk := Time.get_ticks_msec()
	while Time.get_ticks_msec() - t_brk < 10000:
		await process_frame
		if boss != null and bool(boss.get("IsBroken")):
			break
	await _wait_seconds(0.22)
	var host_break_hp := int(boss.get("CurrentHp")) if boss != null else -1
	var host_is_broken := bool(boss.get("IsBroken")) if boss != null else false
	var host_star_vis := bool(boss.get("IsStaggerIconVisible")) if boss != null else false
	metrics["step3_break_hp"] = host_break_hp
	metrics["step3_is_broken"] = host_is_broken
	metrics["step3_stagger_icon_visible"] = host_star_vis
	print("[E2E-HOST] Step 3 CO-OP BREAK! hp=%d broken=%s star_icon=%s" % [host_break_hp, str(host_is_broken), str(host_star_vis)])
	_write_flag("host_step3_capture_break", {"hp": host_break_hp, "broken": host_is_broken})
	await _capture_raw("n4_boss_break_host.png")
	await _wait_flag("guest_step3_break_captured", 15.0)

	# Finish off Boss together -> verify 0G + Golden Tusk shared to BOTH!
	if boss != null and not bool(boss.get("IsDefeated")):
		boss.call("TakeHit", 1200, Vector3(9.4, 0.15, -7.4), Color(1.0, 0.90, 0.40, 1.0), false)
	await _wait_seconds(0.55)
	var gold_after_boss := int(world.call("GetGoldCount"))
	metrics["step3_gold_before"] = gold_before_boss
	metrics["step3_gold_after"] = gold_after_boss
	metrics["step3_tusk_count"] = int(world.call("GetBossGoldenTuskCount"))
	metrics["step3_boss_kills"] = int(world.call("GetBossDefeatCountForDemo", "east_tusk_sovereign"))
	print("[E2E-HOST] Step 3 Boss Defeat: gold %d->%d (0G!) tusk=%d kills=%d" % [gold_before_boss, gold_after_boss, metrics["step3_tusk_count"], metrics["step3_boss_kills"]])
	_write_flag("host_step3_done", {})

	# STEP 4: North Uncharted Canyon — Personal Reject -> Switch to Party -> Guest Installs Waystone -> N5!
	world.call("LoadRegionImmediate", "north_uncharted", "Default", false)
	await _wait_frames(8)
	_place_player(world, Vector3(-1.7, 2.60, -11.3), Vector3(1, 0, 0))
	await _wait_frames(6)
	metrics["step4_initial_fog"] = bool(world.call("IsRegionInUnchartedFog", "north_uncharted"))
	_write_flag("host_step4_ready_personal", {})

	# Wait for Guest to attempt install under Personal scope (Host auto-rejects via RPC!)
	await _wait_flag("guest_step4_personal_tested", 20.0)
	metrics["step4_still_locked_after_personal"] = not bool(world.call("IsWaystoneUnlockedForDemo", "ws_north_uncharted"))

	# Switch to Party scope & tell Guest to install!
	world.call("SetHostWaystoneScopeForDemo", 1) # WaystoneUnlockScope.Party
	await _wait_seconds(0.25)
	_write_flag("host_step4_party_enabled", {})

	# Wait for Guest's [F] install RPC to unlock North Waystone & clear fog!
	var t_ws := Time.get_ticks_msec()
	while Time.get_ticks_msec() - t_ws < 12000:
		await process_frame
		if bool(world.call("IsWaystoneUnlockedForDemo", "ws_north_uncharted")):
			break
	await _wait_seconds(1.45) # Let 1.2s Uncharted Fog smoothly clear while sky-beam shines!
	metrics["step4_waystone_unlocked"] = bool(world.call("IsWaystoneUnlockedForDemo", "ws_north_uncharted"))
	metrics["step4_fog_after_unlock"] = bool(world.call("IsRegionInUnchartedFog", "north_uncharted"))
	print("[E2E-HOST] Step 4 Party Waystone Sync: unlocked=%s fog_after=%s" % [str(metrics["step4_waystone_unlocked"]), str(metrics["step4_fog_after_unlock"])])
	_write_flag("host_step4_capture_now", {})
	await _capture_raw("n5_waystone_host.png")
	world.call("OpenWorldMapForWaystoneTravel")
	await _wait_frames(6)
	await _capture_raw("n5_map_host.png")
	world.get("MapOverlay").call("SetOpen", false)
	_write_flag("host_step4_done", {})

	# STEP 5: Wait for Guest clean disconnect -> verify 1/4 recovery & [F9] Host Save Reload -> N6!
	await _wait_flag("guest_step5_left", 20.0)
	var t_dc := Time.get_ticks_msec()
	while Time.get_ticks_msec() - t_dc < 8000:
		await process_frame
		if int(world.call("GetActivePartyCount")) == 1 and int(world.call("GetVisibleRemoteAvatarCount")) == 0:
			break
	await _wait_frames(6)
	metrics["step5_party_count_after_leave"] = int(world.call("GetActivePartyCount"))
	metrics["step5_avatars_after_leave"] = int(world.call("GetVisibleRemoteAvatarCount"))
	world.call("OpenHostSessionOverlay")
	await _wait_frames(6)
	await _capture_raw("n6_host_after_leave.png")
	world.get("HostOverlay").call("SetOpen", false)

	# Close ENet room cleanly -> reload Host save from disk [F9] -> confirm co-op waystone + boss kills survived!
	world.call("LeaveENetSessionForDemo")
	await _wait_frames(6)
	var reload_ok: bool = world.call("ReloadHostWorldFromDisk")
	await _wait_frames(8)
	metrics["step5_f9_reload_ok"] = reload_ok
	metrics["step5_reloaded_ws_unlocked"] = bool(world.call("IsWaystoneUnlockedForDemo", "ws_north_uncharted"))
	metrics["step5_reloaded_boss_kills"] = int(world.call("GetBossDefeatCountForDemo", "east_tusk_sovereign"))
	metrics["step5_reloaded_tusk"] = int(world.call("GetBossGoldenTuskCount"))
	world.call("OpenHostSessionOverlay")
	await _wait_frames(6)
	await _capture_raw("n6_host_f9_reloaded.png")
	world.get("HostOverlay").call("SetOpen", false)

	_write_json(BASE_DIR + "/e2e_host_metrics.json", metrics)
	print("[E2E-HOST] ALL 6 STEPS COMPLETE! Metrics written.")

# =========================================================================
# MODE B2: LIVE 2P ENET E2E — GUEST PROCESS (Forward+ Vulkan, Archer)
# =========================================================================
func _run_guest_e2e(world: Node) -> void:
	var metrics := {}
	world.set("SaveSlotName", "enet_guest_sentinel")
	world.set("AutoSaveEnabled", true)
	world.call("SelectCharacterClass", 2, false) # Archer
	world.call("ApplyTimePresetByIndex", 1)
	_place_player(world, Vector3(3.2, 0.10, 3.2), Vector3(-1, 0, 0))
	await _wait_frames(8)

	await _wait_flag("host_ready", 20.0)

	# STEP 1: Open [P] Join UI with ONLY 6-char invite code (empty IP:Port -> proves LAN beacon auto-discovery!)
	world.call("OpenHostSessionOverlay")
	world.get("HostOverlay").call("SetJoinInputsForDemo", "아처 여행자", INVITE_CODE, "")
	await _wait_frames(6)
	await _capture_raw("n2_guest_join_ui.png")
	world.get("HostOverlay").call("SetOpen", false)

	var t_join0 := Time.get_ticks_msec()
	world.call("JoinENetByCodeForDemo", INVITE_CODE, "아처 여행자", "", BEACON_PORT)
	var handshake_ok := false
	while Time.get_ticks_msec() - t_join0 < 12000:
		await process_frame
		if bool(world.call("IsPartyHandshakeComplete")) and int(world.call("GetActivePartyCount")) >= 2:
			handshake_ok = true
			break
	metrics["step1_lan_beacon_join_ok"] = handshake_ok
	metrics["step1_join_latency_ms"] = Time.get_ticks_msec() - t_join0
	metrics["step1_party_count"] = int(world.call("GetActivePartyCount"))
	metrics["step1_visible_avatars"] = int(world.call("GetVisibleRemoteAvatarCount"))
	print("[E2E-GUEST] Step 1 LAN Auto-Discovery Join: ok=%s latency=%dms count=%d" % [str(handshake_ok), metrics["step1_join_latency_ms"], metrics["step1_party_count"]])

	await _wait_flag("host_n2_done", 20.0)

	# STEP 2: Real movement across Capital Plaza (facing left, clear spacing from Host!) + cast [Q] Archer Volley!
	var player: Node3D = world.get("Player")
	player.set("ScriptedMoveInput", Vector2(-1.0, 0.0))
	await _wait_seconds(0.62)
	player.set("ScriptedMoveInput", Vector2.ZERO)
	await _wait_seconds(0.25)
	var gpos := player.global_position
	_write_flag("guest_step2_moved", {"x": gpos.x, "y": gpos.y, "z": gpos.z})

	await _wait_flag("host_step2_cast_go", 20.0)
	var caster: Node = world.get("SkillCaster")
	caster.call("ResetCooldowns")
	caster.call("TryCast", 1) # Archer [Q] 3-Arrow Fan Volley -> broadcasts SkillCastSyncEvent!
	await _wait_seconds(0.28)
	metrics["step2_remote_skill_vfx_received"] = int(world.call("GetRemoteSkillVfxCount"))
	await _capture_raw("n3_capital_guest.png")
	await _wait_flag("host_step2_done", 20.0)

	# STEP 3: East Frontier World Boss 2P Co-op Assault (Guest attacks via RPC -> Host Break -> 0G Byproduct Share!)
	await _wait_flag("host_step3_ready", 20.0)
	world.call("LoadRegionImmediate", "east_frontier", "Default", false)
	await _wait_frames(8)
	_place_player(world, Vector3(14.0, 0.15, -7.4), Vector3(-1, 0, 0))
	await _wait_frames(6)
	var gold_before_boss := int(world.call("GetGoldCount"))
	_write_flag("guest_step3_ready", {})

	await _wait_flag("host_step3_attack_now", 20.0)
	caster.call("ResetCooldowns")
	caster.call("TryCast", 1) # Archer [Q] Volley -> InterceptNetworkDamage -> RpcC2S_RequestDamageNpc!
	await _wait_seconds(0.30)
	caster.call("ResetCooldowns")
	caster.call("TryBasicAttack")

	await _wait_flag("host_step3_capture_break", 15.0)
	var boss := _find_boss(world, "east_tusk_sovereign")
	var guest_break_hp := int(boss.get("CurrentHp")) if boss != null else -1
	var guest_is_broken := bool(boss.get("IsBroken")) if boss != null else false
	var guest_star_vis := bool(boss.get("IsStaggerIconVisible")) if boss != null else false
	metrics["step3_break_hp"] = guest_break_hp
	metrics["step3_is_broken"] = guest_is_broken
	metrics["step3_stagger_icon_visible"] = guest_star_vis
	metrics["step3_boss_snapshots_received"] = int(world.call("GetBossSnapshotsReceived"))
	print("[E2E-GUEST] Step 3 Synced Boss BREAK: hp=%d broken=%s star_icon=%s snaps=%d" % [guest_break_hp, str(guest_is_broken), str(guest_star_vis), metrics["step3_boss_snapshots_received"]])
	await _capture_raw("n4_boss_break_guest.png")
	_write_flag("guest_step3_break_captured", {})

	await _wait_flag("host_step3_done", 20.0)
	await _wait_seconds(0.30)
	var gold_after_boss := int(world.call("GetGoldCount"))
	metrics["step3_gold_before"] = gold_before_boss
	metrics["step3_gold_after"] = gold_after_boss
	metrics["step3_tusk_count"] = int(world.call("GetBossGoldenTuskCount"))
	metrics["step3_boss_kills"] = int(world.call("GetBossDefeatCountForDemo", "east_tusk_sovereign"))
	print("[E2E-GUEST] Step 3 Co-op 0G Reward: gold %d->%d tusk=%d kills=%d" % [gold_before_boss, gold_after_boss, metrics["step3_tusk_count"], metrics["step3_boss_kills"]])

	# STEP 4: North Uncharted Canyon — Personal Reject -> Party Guest Install!
	await _wait_flag("host_step4_ready_personal", 20.0)
	world.call("LoadRegionImmediate", "north_uncharted", "Default", false)
	await _wait_frames(8)
	_place_player(world, Vector3(1.5, 2.60, -11.4), Vector3(-1, 0, 0))
	await _wait_frames(6)

	# 4A: Attempt [F] install while Personal scope active -> expect Host rejection!
	world.call("TryInteractNearest")
	var t_rej := Time.get_ticks_msec()
	while Time.get_ticks_msec() - t_rej < 5000:
		await process_frame
		if int(world.call("GetWaystoneRejectCount")) >= 1:
			break
	metrics["step4_personal_reject_count"] = int(world.call("GetWaystoneRejectCount"))
	metrics["step4_personal_reject_msg"] = str(world.call("GetLastWaystoneRejectMessage"))
	print("[E2E-GUEST] Step 4A Personal Reject: count=%d msg='%s'" % [metrics["step4_personal_reject_count"], metrics["step4_personal_reject_msg"]])
	_write_flag("guest_step4_personal_tested", {})

	# 4B: Host switched to Party scope -> Guest presses [F] -> installs Waystone for BOTH!
	await _wait_flag("host_step4_party_enabled", 15.0)
	world.call("TryInteractNearest")
	await _wait_flag("host_step4_capture_now", 15.0)
	metrics["step4_waystone_unlocked"] = bool(world.call("IsWaystoneUnlockedForDemo", "ws_north_uncharted"))
	metrics["step4_fog_after_unlock"] = bool(world.call("IsRegionInUnchartedFog", "north_uncharted"))
	print("[E2E-GUEST] Step 4B Party Waystone Sync: unlocked=%s fog_after=%s" % [str(metrics["step4_waystone_unlocked"]), str(metrics["step4_fog_after_unlock"])])
	await _capture_raw("n5_waystone_guest.png")
	world.call("OpenWorldMapForWaystoneTravel")
	await _wait_frames(6)
	await _capture_raw("n5_map_guest.png")
	world.get("MapOverlay").call("SetOpen", false)
	await _wait_flag("host_step4_done", 15.0)

	# STEP 5: Verify Guest Save Isolation (manual [F5] blocked!) -> Clean Leave!
	var save_blocked := not bool(world.call("SaveHostWorldManual"))
	metrics["step5_guest_save_blocked"] = save_blocked
	world.call("LeaveENetSessionForDemo")
	await _wait_frames(6)
	metrics["step5_role_after_leave"] = str(world.call("GetPartyRoleName"))
	_write_flag("guest_step5_left", {})
	_write_json(BASE_DIR + "/e2e_guest_metrics.json", metrics)
	print("[E2E-GUEST] ALL STEPS COMPLETE! save_blocked=%s role=%s" % [str(save_blocked), metrics["step5_role_after_leave"]])

# =========================================================================
# MODE C1: 30FPS LIVE 2P CO-OP SHOWCASE RECORDING — HOST (fixed-fps 30, ~22s)
# =========================================================================
func _run_host_record(world: Node) -> void:
	world.set("SaveSlotName", "enet_host_rec")
	world.set("AutoSaveEnabled", true)
	world.call("SetHostPlayerNameForDemo", "호스트 개척자")
	world.call("SelectCharacterClass", 0, false) # Paladin
	world.call("ApplyTimePresetByIndex", 1)
	world.call("SetHostWaystoneScopeForDemo", 1) # Party
	_place_player(world, Vector3(-1.4, 0.10, 3.0), Vector3(1, 0, 0))
	await _wait_frames(8)

	print("[ENET-REC] Starting 30fps ~22s LIVE 2P ENet Co-op Showcase -> %s" % REC_DIR)
	_recording = true

	# Beat 1 (0.0s -> 3.6s): Host opens [P] -> opens ENet room -> Guest joins live via LAN beacon (1/4 -> 2/4)!
	world.call("OpenHostSessionOverlay")
	await _wait_frames(18) # 0.6s
	world.call("StartENetHostForDemo", GAME_PORT, BEACON_PORT, INVITE_CODE)
	_write_flag("rec_host_ready", {"code": INVITE_CODE})
	var join_guard := 0
	while join_guard < 120:
		await _wait_frames(1)
		join_guard += 1
		if int(world.call("GetActivePartyCount")) >= 2 and int(world.call("GetVisibleRemoteAvatarCount")) >= 1:
			break
	await _wait_frames(42) # 1.4s showcasing 2/4 live room in [P]!
	world.get("HostOverlay").call("SetOpen", false)

	# Beat 2 (3.6s -> 9.4s): Capital Plaza — Archer Guest walks & fires [Q] Volley while Paladin casts [Q] Whirlwind!
	_write_flag("rec_step2_go", {})
	await _wait_frames(54) # 1.8s watching Guest Archer walk smoothly across plaza!
	var caster: Node = world.get("SkillCaster")
	caster.call("ResetCooldowns")
	caster.call("TryCast", 1) # Paladin [Q] Whirlwind alongside Archer [Q] Volley!
	await _wait_frames(96) # 3.2s showcasing both 2.5D sprites, VFX, nametags & Party HUD!

	# Beat 3 (8.6s -> 15.2s): East Frontier — World Boss 2P Co-op Telegraph -> BREAK! -> 0G Byproduct Defeat!
	world.call("LoadRegionImmediate", "east_frontier", "Default", false)
	await _wait_frames(4)
	_place_player(world, Vector3(9.4, 0.15, -7.4), Vector3(1, 0, 0))
	var boss := _find_boss(world, "east_tusk_sovereign")
	if boss != null:
		boss.global_position = Vector3(11.8, 0.15, -7.8)
		boss.call("ForceTelegraphForShowcase", 1, Vector3(9.4, 0.15, -7.4))
	_write_flag("rec_step3_ready", {})
	await _wait_flag("rec_guest_step3_ready", 18.0)
	await _wait_frames(24) # 0.8s showing Boss telegraph + both heroes flanking!

	if boss != null:
		boss.call("TakeHit", 160, Vector3(9.4, 0.15, -7.4), Color(1.0, 0.88, 0.42, 1.0), false)
	caster.call("ResetCooldowns")
	caster.call("TryCast", 1)
	_write_flag("rec_step3_attack", {})
	await _wait_frames(66) # 2.2s showcasing co-op arrows + Whirlwind -> BREAK! spinning star!

	if boss != null and not bool(boss.get("IsDefeated")):
		boss.call("TakeHit", 1200, Vector3(9.4, 0.15, -7.4), Color(1.0, 0.90, 0.40, 1.0), false)
	await _wait_frames(54) # 1.8s showcasing defeat burst + y=2.95m Golden Tusk popup + 0G!

	# Beat 4 (15.2s -> 20.6s): North Uncharted Canyon — Guest installs Party Waystone -> Sky Beam + 1.2s Fog Clear!
	world.call("LoadRegionImmediate", "north_uncharted", "Default", false)
	await _wait_frames(4)
	_place_player(world, Vector3(-1.7, 2.60, -11.3), Vector3(1, 0, 0))
	_write_flag("rec_step4_ready", {})
	await _wait_flag("rec_guest_step4_ready", 40.0)
	await _wait_frames(30) # 1.0s thick Uncharted Fog!
	_write_flag("rec_step4_install", {})
	await _wait_frames(114) # 3.8s live rising obelisk + towering cyan sky-beam + 1.2s Uncharted Fog clearing!

	# Beat 5 (20.2s -> 23.0s): Guest clean disconnect -> avatar vanishes, Party HUD hides, [P] shows 1/4!
	_write_flag("rec_step5_leave", {})
	await _wait_frames(42) # 1.4s watching clean disconnect toast, avatar removal & Party HUD auto-hide!
	world.call("OpenHostSessionOverlay")
	await _wait_frames(45) # 1.5s closing shot on [P] 1/4 + saved co-op progress!

	_recording = false
	print("[ENET-REC] Finished recording %d frames (%.2fs)!" % [_frame_idx, float(_frame_idx) / 30.0])

# =========================================================================
# MODE C2: 30FPS LIVE 2P CO-OP SHOWCASE RECORDING — GUEST (real-time ENet)
# =========================================================================
func _run_guest_record(world: Node) -> void:
	world.set("SaveSlotName", "enet_guest_sentinel")
	world.set("AutoSaveEnabled", false)
	world.call("SelectCharacterClass", 2, false) # Archer
	world.call("ApplyTimePresetByIndex", 1)
	_place_player(world, Vector3(3.4, 0.10, 3.2), Vector3(-1, 0, 0))
	await _wait_frames(6)

	await _wait_flag("rec_host_ready", 90.0)
	world.call("JoinENetByCodeForDemo", INVITE_CODE, "아처 여행자", "", BEACON_PORT)
	var t0 := Time.get_ticks_msec()
	while Time.get_ticks_msec() - t0 < 20000:
		await process_frame
		if bool(world.call("IsPartyHandshakeComplete")):
			break

	await _wait_flag("rec_step2_go", 90.0)
	var player: Node3D = world.get("Player")
	player.set("ScriptedMoveInput", Vector2(-1.0, 0.0))
	await _wait_seconds(0.68)
	player.set("ScriptedMoveInput", Vector2.ZERO)
	var caster: Node = world.get("SkillCaster")
	await _wait_seconds(0.8)
	caster.call("ResetCooldowns")
	caster.call("TryCast", 1) # Archer [Q] 3-Arrow Volley synced right alongside Host Whirlwind!
	await _wait_seconds(1.4)
	caster.call("ResetCooldowns")
	caster.call("TryCast", 1)

	await _wait_flag("rec_step3_ready", 90.0)
	world.call("LoadRegionImmediate", "east_frontier", "Default", false)
	await _wait_frames(6)
	_place_player(world, Vector3(14.0, 0.15, -7.4), Vector3(-1, 0, 0))
	_write_flag("rec_guest_step3_ready", {})

	await _wait_flag("rec_step3_attack", 90.0)
	caster.call("ResetCooldowns")
	caster.call("TryCast", 1)
	await _wait_seconds(0.55)
	caster.call("ResetCooldowns")
	caster.call("TryBasicAttack")

	await _wait_flag("rec_step4_ready", 90.0)
	world.call("LoadRegionImmediate", "north_uncharted", "Default", false)
	await _wait_frames(6)
	_place_player(world, Vector3(1.5, 2.60, -11.4), Vector3(-1, 0, 0))
	_write_flag("rec_guest_step4_ready", {})

	await _wait_flag("rec_step4_install", 90.0)
	world.call("TryInteractNearest") # Guest activates Party Waystone!

	await _wait_flag("rec_step5_leave", 90.0)
	world.call("LeaveENetSessionForDemo")
	await _wait_seconds(0.6)
	print("[ENET-REC-GUEST] Clean exit.")
