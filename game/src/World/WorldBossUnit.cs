#nullable enable
using System;
using System.Collections.Generic;
using Fronteris.Lookdev;
using Fronteris.Vfx;
using Godot;

namespace Fronteris.World;

public enum WorldBossKind
{
    EastTuskSovereign = 0, // 동부 대지 뿔멧돼지 군주 (Charge + GroundSlam)
    NorthMossWarden = 1,   // 북부 고대 이끼 룬 수호자 (RuneNova + 3x RunePillars)
}

/// <summary>
/// Regional World Boss entity with:
///   - External 192x192+ hot-swappable 2.5D pixel sprite & normal map (game/assets/sprites/bosses/&lt;boss_id&gt;/)
///   - Crisp pixel ground telegraph patterns (linear Charge, circular GroundSlam, RuneNova, 3x RunePillars)
///   - Break Gauge -> 2.5s Visual Stagger CC (body recoil tilt, jitter, amber tint, LARGE spinning star icon,
///     pattern cancel, 1.5x damage taken, ZERO "[경직]" text!)
///   - Rare boss crafting material drop + Gold/EXP + Guild Quest kill registration + Rematch Respawn
/// </summary>
public partial class WorldBossUnit : CharacterBody3D, IDamageableTarget, IWorldStateRestorable
{
    public const string BossGroup = "world_bosses";
    public const float BreakDurationSeconds = 2.5f;

    [Export] public WorldBossKind BossKind { get; set; } = WorldBossKind.EastTuskSovereign;
    [Export] public string BossId { get; set; } = QuestCatalog.BossEastTuskSovereignId;
    [Export] public string DisplayName { get; set; } = "대지 뿔멧돼지 군주";
    [Export] public string TitleTag { get; set; } = "동부 개척지의 지배자";
    [Export] public int BossLevel { get; set; } = 4;
    [Export] public int MaxHp { get; set; } = 1200;
    [Export] public float MaxBreakGauge { get; set; } = 100.0f;
    [Export] public float AggroRadius { get; set; } = 12.8f;
    [Export] public float LeashRadius { get; set; } = 16.5f;
    [Export] public float MoveSpeed { get; set; } = 2.35f;
    [Export] public string RareMaterialId { get; set; } = WorldProgressState.ResourceBossGoldenTusk;
    [Export] public string BonusMaterialId { get; set; } = WorldProgressState.ResourceHide;
    [Export] public int BonusMaterialAmount { get; set; } = 2;
    [Export] public float RespawnDelaySeconds { get; set; } = 36.0f;
    [Export] public float StaggerIconHeight { get; set; } = 3.05f;
    [Export] public Color StaggerTintColor { get; set; } = new Color(0.96f, 0.80f, 0.44f, 1.0f);

    public int CurrentHp { get; private set; }
    public float CurrentBreakGauge { get; private set; }
    public bool IsDefeated { get; private set; }
    public bool IsEngaged { get; private set; }
    public bool IsNetworkClientControlled { get; set; }
    public bool IsBroken => _cc.IsStaggered;
    public bool IsStaggerIconVisible => _staggerIcon != null && _staggerIcon.Visible;
    public bool IsTelegraphActive => _telegraphMeshes.Count > 0;
    public float BreakRemainingSeconds => _cc.RemainingSeconds;
    public WorldSpriteVisual? Visual => _visual;

    private enum BossActionState
    {
        Idle,
        Chase,
        Telegraph,
        ExecutingPattern,
        Recover,
    }

    private WorldTransitionManager? _manager;
    private WorldProgressState? _progress;
    private WorldSpriteVisual? _visual;
    private CollisionShape3D? _collider;
    private Sprite3D? _staggerIcon;
    private Font? _popupFont;
    private readonly CrowdControlController _cc = new();
    private readonly List<MeshInstance3D> _telegraphMeshes = new();
    private readonly List<Vector3> _pillarTargets = new();

    private Vector3 _homePos;
    private BossActionState _state = BossActionState.Idle;
    private int _patternToggle;
    private int _activePatternId;
    private float _stateTimer;
    private float _patternCooldown = 1.6f;
    private float _respawnRemaining;
    private Vector3 _chargeDir = Vector3.Left;
    private float _staggerIconTimer;
    private int _staggerIconFrame;
    private float _hitShakeTimer;
    private int _hitShakeStep;
    private float _breathTimer;

    // Host/Guest multiplayer sync state
    private int _activeTelegraphType = -1;
    private Vector3 _activeTelegraphTargetPos;
    private int _hitSeq;
    private int _defeatSeq;
    private int _lastHitDamage;
    private string _lastHitAccentHex = "FFE066";
    private Vector3 _lastHitFromPos;
    private Vector3 _netTargetPos;
    private bool _hasNetTargetPos;
    private int _lastAppliedHitSeq;
    private int _lastAppliedTelegraphType = -1;
    private bool _facingRight;

    public Vector3 GetTargetWorldPosition() => GlobalPosition;
    public ulong GetTargetInstanceId() => GetInstanceId();

    public override void _Ready()
    {
        AddToGroup(SkillTargetDummy.TargetGroup);
        AddToGroup(BossGroup);
        CurrentHp = MaxHp;
        _homePos = GlobalPosition;

        _popupFont = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 800,
        };

        _collider = new CollisionShape3D
        {
            Name = "BossCollisionShape",
            Shape = new CapsuleShape3D { Radius = 0.92f, Height = 2.3f },
            Position = new Vector3(0.0f, 1.15f, 0.0f),
        };
        AddChild(_collider);

        var visualRoot = new Node3D { Name = "VisualRoot" };
        AddChild(visualRoot);

        _visual = new WorldSpriteVisual
        {
            Name = "BossSpriteVisual",
            EntityCategory = "bosses",
            EntityId = BossId,
            EnableContactShadow = true,
            ContactShadowPixelSize = 0.044f,
            PlaceholderColor = BossKind == WorldBossKind.EastTuskSovereign
                ? new Color(0.56f, 0.36f, 0.24f)
                : new Color(0.32f, 0.62f, 0.68f),
        };
        visualRoot.AddChild(_visual);

        // Large spinning overhead pixel star icon for 2.5s Break Stagger CC (ZERO "[경직]" text!)
        _staggerIcon = SkillTargetDummy.CreateOverheadStaggerIcon(StaggerIconHeight);
        _staggerIcon.PixelSize = 0.024f; // Bigger iconic pixel star for monumental World Boss!
        AddChild(_staggerIcon);

        // Subtle boss presence aura light
        AddChild(new OmniLight3D
        {
            Name = "BossPresenceLight",
            Position = new Vector3(0.0f, 1.65f, 0.45f),
            LightColor = BossKind == WorldBossKind.EastTuskSovereign
                ? new Color(1.0f, 0.68f, 0.28f)
                : new Color(0.36f, 0.90f, 1.0f),
            LightEnergy = 2.2f,
            OmniRange = 7.5f,
            ShadowEnabled = false,
        });
    }

    public void BindAndRestore(WorldTransitionManager manager, WorldProgressState progress)
    {
        _manager = manager;
        _progress = progress;
        IsNetworkClientControlled = manager.IsGuestSession;
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        if (IsNetworkClientControlled)
        {
            ProcessNetworkClientVisuals(dt);
            return;
        }

        if (IsDefeated)
        {
            IsEngaged = false;
            _respawnRemaining -= dt;
            if (_respawnRemaining <= 0.0f)
            {
                RespawnForRematch();
            }
            return;
        }

        // 1) Break Stagger CC takes absolute priority (freezes AI, cancels telegraphs, animates recoil & star icon!)
        if (_cc.IsActive)
        {
            bool ccEnded = _cc.Update(dt);
            if (!ccEnded && _cc.IsActive)
            {
                StaggerVisualSample vis = _cc.EvaluateStaggerVisual();
                if (_visual != null)
                {
                    _visual.Position = new Vector3(vis.OffsetX * 1.45f, 0.0f, 0.0f);
                    _visual.Rotation = new Vector3(0.0f, 0.0f, vis.TiltRadians * 1.10f);
                    _visual.Scale = new Vector3(vis.ScaleX, vis.ScaleY, 1.0f);
                    _visual.SetCrowdControlTint(vis.TintDesaturate, StaggerTintColor, vis.TintAmount);
                }
                if (_staggerIcon != null)
                {
                    _staggerIcon.Visible = true;
                    _staggerIconTimer += dt;
                    if (_staggerIconTimer >= 0.09f)
                    {
                        _staggerIconTimer -= 0.09f;
                        _staggerIconFrame = (_staggerIconFrame + 1) % 6;
                        _staggerIcon.Frame = _staggerIconFrame;
                    }
                }
            }
            else
            {
                ClearBreakVisual();
                CurrentBreakGauge = 0.0f;
                _state = BossActionState.Recover;
                _stateTimer = 0.55f;
            }

            Velocity = new Vector3(0.0f, IsOnFloor() ? 0.0f : Velocity.Y - 16.0f * dt, 0.0f);
            MoveAndSlide();
            return;
        }

        // Normal micro-hit shake or subtle stepped heavy boss breathing
        if (_hitShakeTimer > 0.0f && _visual != null)
        {
            _hitShakeTimer = Mathf.Max(0.0f, _hitShakeTimer - dt);
            _hitShakeStep++;
            _visual.Position = new Vector3((_hitShakeStep % 2 == 0 ? 1.0f : -1.0f) * 0.07f, 0.0f, 0.0f);
            if (_hitShakeTimer <= 0.0f) _visual.Position = Vector3.Zero;
        }
        else if (_visual != null)
        {
            _breathTimer += dt;
            float step = Mathf.Floor(_breathTimer * 4.0f) / 4.0f;
            float sy = (Mathf.Sin(step * 3.0f) > 0.0f) ? 1.02f : 1.0f;
            _visual.Scale = new Vector3(1.0f, sy, 1.0f);
        }

        // 2) Boss Combat State Machine & Telegraph Patterns
        Hd2dPlayerController? player = _manager?.Player;
        Vector3 vel = new Vector3(0.0f, IsOnFloor() ? 0.0f : Velocity.Y - 16.0f * dt, 0.0f);

        if (player == null || !IsInstanceValid(player))
        {
            IsEngaged = false;
            ClearTelegraphs();
            Velocity = vel;
            MoveAndSlide();
            return;
        }

        Vector3 toPlayer = new Vector3(player.GlobalPosition.X - GlobalPosition.X, 0.0f, player.GlobalPosition.Z - GlobalPosition.Z);
        float distPlayer = toPlayer.Length();
        float distHome = new Vector2(GlobalPosition.X - _homePos.X, GlobalPosition.Z - _homePos.Z).Length();

        if (distPlayer <= AggroRadius) IsEngaged = true;
        else if (distPlayer > LeashRadius + 2.0f) IsEngaged = false;

        if (!IsEngaged)
        {
            ClearTelegraphs();
            _state = BossActionState.Idle;
            if (distHome > 0.8f)
            {
                Vector3 back = new Vector3(_homePos.X - GlobalPosition.X, 0.0f, _homePos.Z - GlobalPosition.Z).Normalized();
                vel.X = back.X * MoveSpeed * 0.8f;
                vel.Z = back.Z * MoveSpeed * 0.8f;
                _facingRight = back.X > 0.0f;
                _visual?.SetFacingRight(_facingRight);
            }
            Velocity = vel;
            MoveAndSlide();
            return;
        }

        if (Mathf.Abs(toPlayer.X) > 0.12f && _state != BossActionState.ExecutingPattern)
        {
            _facingRight = toPlayer.X > 0.0f;
            _visual?.SetFacingRight(_facingRight);
        }

        switch (_state)
        {
            case BossActionState.Idle:
            case BossActionState.Chase:
                _patternCooldown -= dt;
                if (distPlayer > 3.1f && distHome < LeashRadius)
                {
                    Vector3 dir = toPlayer.Normalized();
                    vel.X = dir.X * MoveSpeed;
                    vel.Z = dir.Z * MoveSpeed;
                }
                if (_patternCooldown <= 0.0f && distPlayer <= 9.8f)
                {
                    BeginNextPattern(player.GlobalPosition);
                }
                break;

            case BossActionState.Telegraph:
                _stateTimer -= dt;
                PulseTelegraphs(dt);
                if (_stateTimer <= 0.0f)
                {
                    ExecuteActivePattern();
                }
                break;

            case BossActionState.ExecutingPattern:
                _stateTimer -= dt;
                if (BossKind == WorldBossKind.EastTuskSovereign && _activePatternId == 0)
                {
                    // High-speed Charge lunge!
                    vel.X = _chargeDir.X * 9.8f;
                    vel.Z = _chargeDir.Z * 9.8f;
                }
                if (_stateTimer <= 0.0f)
                {
                    _state = BossActionState.Recover;
                    _stateTimer = 0.85f;
                    _patternCooldown = 2.15f;
                }
                break;

            case BossActionState.Recover:
                _stateTimer -= dt;
                if (_stateTimer <= 0.0f) _state = BossActionState.Chase;
                break;
        }

        Velocity = vel;
        MoveAndSlide();
    }

    public void ForceTelegraphForShowcase(int patternIndex, Vector3 targetWorldPos)
    {
        if (IsDefeated) RespawnForRematch();
        _cc.Clear();
        ClearBreakVisual();
        IsEngaged = true;
        _activePatternId = patternIndex % 2;
        StartPatternTelegraph(_activePatternId, targetWorldPos);
    }

    public void ForceBreakForShowcase(Vector3 attackerWorldPos)
    {
        if (IsDefeated) RespawnForRematch();
        IsEngaged = true;
        CurrentBreakGauge = MaxBreakGauge;
        TriggerBreakStagger(attackerWorldPos);
    }

    private void BeginNextPattern(Vector3 playerWorldPos)
    {
        _activePatternId = _patternToggle % 2;
        _patternToggle++;
        StartPatternTelegraph(_activePatternId, playerWorldPos);
    }

    private void StartPatternTelegraph(int patternId, Vector3 playerWorldPos)
    {
        ClearTelegraphs();
        _pillarTargets.Clear();
        _state = BossActionState.Telegraph;
        _activeTelegraphType = patternId;
        _activeTelegraphTargetPos = playerWorldPos;

        Vector3 dir = new Vector3(playerWorldPos.X - GlobalPosition.X, 0.0f, playerWorldPos.Z - GlobalPosition.Z);
        _chargeDir = dir.LengthSquared() > 0.01f ? dir.Normalized() : Vector3.Left;
        _visual?.SetFacingRight(_chargeDir.X > 0.0f);

        if (BossKind == WorldBossKind.EastTuskSovereign)
        {
            if (patternId == 0)
            {
                // Pattern 1: Linear Red-Amber Charge Lane (0.85s)
                _stateTimer = 0.85f;
                SpawnRectTelegraph(GlobalPosition + _chargeDir * 3.1f, _chargeDir, 2.2f, 6.2f, new Color(1.0f, 0.34f, 0.16f, 0.78f));
            }
            else
            {
                // Pattern 2: Expanding Circular Ground Slam Ring (0.95s)
                _stateTimer = 0.95f;
                SpawnCircleTelegraph(GlobalPosition, 3.6f, new Color(1.0f, 0.42f, 0.16f, 0.80f));
            }
        }
        else
        {
            if (patternId == 0)
            {
                // Pattern 1: Large Cyan-Jade Ancient Rune Nova Ring (1.0s)
                _stateTimer = 1.00f;
                SpawnCircleTelegraph(GlobalPosition, 4.5f, new Color(0.28f, 0.88f, 1.0f, 0.82f));
            }
            else
            {
                // Pattern 2: 3 Staggered Rune Pillar Warning Circles around player (0.85s)
                _stateTimer = 0.85f;
                Vector3[] offsets = { Vector3.Zero, new Vector3(-2.1f, 0.0f, 1.3f), new Vector3(2.0f, 0.0f, -1.2f) };
                foreach (Vector3 off in offsets)
                {
                    Vector3 pt = new Vector3(playerWorldPos.X + off.X, GlobalPosition.Y, playerWorldPos.Z + off.Z);
                    _pillarTargets.Add(pt);
                    SpawnCircleTelegraph(pt, 1.55f, new Color(0.36f, 0.92f, 1.0f, 0.82f));
                }
            }
        }

        if (!IsNetworkClientControlled && _manager?.NetworkManager?.IsNetworkHost == true)
        {
            _manager.NetworkManager.BroadcastHostBossSnapshot(BuildNetworkSnapshot(_manager.GetCurrentRegionId()), reliable: true);
        }
    }

    private void ExecuteActivePattern()
    {
        ClearTelegraphs();
        _state = BossActionState.ExecutingPattern;

        if (BossKind == WorldBossKind.EastTuskSovereign)
        {
            if (_activePatternId == 0)
            {
                _stateTimer = 0.52f;
                PixelfxLibrary.SpawnOneShot(this, "combat", "dash_burst", GlobalPosition + new Vector3(0.0f, 0.4f, 0.0f), pixelSize: 0.022f, billboard: true);
                _manager?.CameraRig?.AddShake(0.10f, 0.18f);
            }
            else
            {
                _stateTimer = 0.40f;
                PixelfxLibrary.SpawnOneShot(this, "combat", "flame_pillar", GlobalPosition + new Vector3(0.0f, 0.9f, 0.0f), pixelSize: 0.030f, billboard: true);
                PixelfxLibrary.SpawnOneShot(this, "combat", "dash_burst", GlobalPosition + new Vector3(0.0f, 0.2f, 0.0f), pixelSize: 0.028f, billboard: true);
                _manager?.CameraRig?.AddShake(0.14f, 0.22f);
            }
        }
        else
        {
            if (_activePatternId == 0)
            {
                _stateTimer = 0.48f;
                PixelfxLibrary.SpawnOneShot(this, "combat", "holy_sunburst", GlobalPosition + new Vector3(0.0f, 1.1f, 0.0f), pixelSize: 0.034f, billboard: true);
                _manager?.CameraRig?.AddShake(0.14f, 0.22f);
            }
            else
            {
                _stateTimer = 0.50f;
                foreach (Vector3 pt in _pillarTargets)
                {
                    PixelfxLibrary.SpawnOneShot(this, "combat", "holy_judgment_pillar", pt + new Vector3(0.0f, 1.5f, 0.0f), pixelSize: 0.026f, billboard: true);
                }
                _manager?.CameraRig?.AddShake(0.11f, 0.18f);
            }
        }
    }

    public void TakeHit(int damage, Vector3 hitFromWorldPos, Color accentColor, bool isStagger = false)
    {
        if (IsDefeated || IsNetworkClientControlled) return;
        IsEngaged = true;

        int finalDamage = IsBroken ? Mathf.RoundToInt(damage * 1.5f) : damage;
        CurrentHp = Mathf.Max(0, CurrentHp - finalDamage);

        // Build Break Gauge -> triggers 2.5s Visual Stagger Break CC!
        if (!IsBroken)
        {
            float breakGain = (isStagger || damage >= 85) ? 38.0f : 18.0f;
            CurrentBreakGauge = Mathf.Min(MaxBreakGauge, CurrentBreakGauge + breakGain);
            if (CurrentBreakGauge >= MaxBreakGauge)
            {
                TriggerBreakStagger(hitFromWorldPos);
            }
            else
            {
                _hitShakeTimer = 0.12f;
                _visual?.TriggerHitFlash(Colors.White, 0.07f);
            }
        }
        else
        {
            _visual?.TriggerHitFlash(new Color(1.0f, 0.94f, 0.72f), 0.06f);
        }

        // Pure numeric damage popup ONLY (ZERO "[경직]" text!)
        Vector3 freePos = SkillTargetDummy.FindCollisionFreePopupPosition(GlobalPosition + new Vector3(0.0f, 0.65f, 0.0f), hitFromWorldPos, GetViewport()?.GetCamera3D());
        Color popColor = IsBroken ? new Color(1.0f, 0.88f, 0.34f, 1.0f) : accentColor;
        SpawnPopup($"{finalDamage}", popColor, freePos - GlobalPosition, 0.0f, registerCollisionFree: true);

        _hitSeq++;
        _lastHitDamage = finalDamage;
        _lastHitAccentHex = popColor.ToHtml(false);
        _lastHitFromPos = hitFromWorldPos;

        if (CurrentHp <= 0)
        {
            OnDefeated();
        }
        else if (_manager?.NetworkManager?.IsNetworkHost == true)
        {
            _manager.NetworkManager.BroadcastHostBossSnapshot(BuildNetworkSnapshot(_manager.GetCurrentRegionId()), reliable: true);
        }
    }

    private void TriggerBreakStagger(Vector3 hitFromWorldPos)
    {
        ClearTelegraphs();
        Vector3 away = new Vector3(GlobalPosition.X - hitFromWorldPos.X, 0.0f, GlobalPosition.Z - hitFromWorldPos.Z);
        float dirX = away.LengthSquared() > 0.001f ? away.X : 1.0f;

        _cc.Apply(CrowdControlType.Stagger, BreakDurationSeconds, dirX);
        _staggerIconTimer = 0.0f;
        _staggerIconFrame = 0;
        if (_staggerIcon != null)
        {
            _staggerIcon.Frame = 0;
            _staggerIcon.Visible = true;
        }
        _visual?.TriggerHitFlash(Colors.White, CrowdControlController.DefaultHitFlashSeconds);
        _visual?.SetCrowdControlState(CrowdControlType.Stagger);
        StaggerVisualSample initVis = _cc.EvaluateStaggerVisual();
        if (_visual != null)
        {
            _visual.Position = new Vector3(initVis.OffsetX * 1.45f, 0.0f, 0.0f);
            _visual.Rotation = new Vector3(0.0f, 0.0f, initVis.TiltRadians * 1.10f);
            _visual.Scale = new Vector3(initVis.ScaleX, initVis.ScaleY, 1.0f);
        }
        _manager?.CameraRig?.AddShake(0.16f, 0.24f);
        PixelfxLibrary.SpawnOneShot(this, "combat", "hit_spark", GlobalPosition + new Vector3(0.0f, 1.6f, 0.0f), pixelSize: 0.028f, billboard: true);
    }

    private void ClearBreakVisual()
    {
        if (_visual != null)
        {
            _visual.Position = Vector3.Zero;
            _visual.Rotation = Vector3.Zero;
            _visual.Scale = Vector3.One;
            _visual.SetCrowdControlTint(0.0f, StaggerTintColor, 0.0f);
            _visual.SetCrowdControlState(CrowdControlType.None);
        }
        if (_staggerIcon != null)
        {
            _staggerIcon.Visible = false;
            _staggerIcon.Frame = 0;
        }
    }

    private void OnDefeated()
    {
        IsDefeated = true;
        IsEngaged = false;
        ClearTelegraphs();
        _cc.Clear();
        ClearBreakVisual();
        _respawnRemaining = RespawnDelaySeconds;
        RemoveFromGroup(SkillTargetDummy.TargetGroup);

        if (_collider != null) _collider.Disabled = true;
        if (_visual != null) _visual.Visible = false;

        PixelfxLibrary.SpawnOneShot(this, "combat", "holy_sunburst", GlobalPosition + new Vector3(0.0f, 1.3f, 0.0f), pixelSize: 0.032f, billboard: true);

        if (_progress != null)
        {
            // Strict 0G Byproduct Economy: World Bosses drop rare & bonus byproducts ONLY (0G, 0 direct contribution)!
            _progress.RecordBossDefeat(BossId, RareMaterialId, BonusMaterialId, BonusMaterialAmount, out bool firstClear);
            string matName = WorldProgressState.GetResourceDisplayName(RareMaterialId);
            string bonusTxt = !string.IsNullOrWhiteSpace(BonusMaterialId) && BonusMaterialAmount > 0
                ? $"  ·  +{BonusMaterialAmount} {WorldProgressState.GetResourceDisplayName(BonusMaterialId)}"
                : "";
            // Phase 1 UI Fix #1: Clear sweet-spot Y offset (+2.95m) — cleanly above final damage hit & below top-right toast!
            SpawnPopup($"+1 {matName}{bonusTxt}", new Color(1.0f, 0.92f, 0.44f, 1.0f), new Vector3(0.0f, 2.95f, 0.0f), 0.14f);

            string firstTag = firstClear ? "최초 토벌! " : "토벌 완료! ";
            _manager?.ShowToast($"{firstTag}{DisplayName} — 부산물 획득: {matName} +1{bonusTxt}", 4.2f);
            _manager?.AutoSaveHostWorld("boss_defeat");

            _defeatSeq++;
            if (_manager?.NetworkManager?.IsNetworkHost == true)
            {
                string regId = _manager.GetCurrentRegionId();
                _manager.NetworkManager.BroadcastHostBossSnapshot(BuildNetworkSnapshot(regId), reliable: true);
                _manager.NetworkManager.BroadcastHostByproductShare(new ByproductShareEvent
                {
                    RegionId = regId,
                    EnemyDisplayName = DisplayName,
                    IsBoss = true,
                    BossId = BossId,
                    PrimaryResourceId = RareMaterialId,
                    PrimaryAmount = 1,
                    SecondaryResourceId = BonusMaterialId,
                    SecondaryAmount = BonusMaterialAmount,
                    IsFirstClear = firstClear,
                    PopupPos = new Vec3Dto(GlobalPosition.X, GlobalPosition.Y, GlobalPosition.Z),
                });
            }
        }
    }

    public BossSyncSnapshot BuildNetworkSnapshot(string regionId)
    {
        return new BossSyncSnapshot
        {
            BossId = BossId,
            RegionId = regionId,
            Position = new Vec3Dto(GlobalPosition.X, GlobalPosition.Y, GlobalPosition.Z),
            FacingRight = _facingRight,
            Hp = CurrentHp,
            MaxHp = MaxHp,
            BreakGauge = CurrentBreakGauge,
            MaxBreakGauge = MaxBreakGauge,
            IsBroken = IsBroken,
            BreakRemaining = BreakRemainingSeconds,
            IsEngaged = IsEngaged,
            IsDefeated = IsDefeated,
            ActiveTelegraphType = _activeTelegraphType,
            TelegraphTargetPos = new Vec3Dto(_activeTelegraphTargetPos.X, _activeTelegraphTargetPos.Y, _activeTelegraphTargetPos.Z),
            HitSeq = _hitSeq,
            LastHitDamage = _lastHitDamage,
            LastHitAccentHex = _lastHitAccentHex,
            LastHitFromPos = new Vec3Dto(_lastHitFromPos.X, _lastHitFromPos.Y, _lastHitFromPos.Z),
            DefeatSeq = _defeatSeq,
        };
    }

    public void ApplyNetworkSnapshot(BossSyncSnapshot snap)
    {
        IsNetworkClientControlled = true;
        CurrentHp = Mathf.Clamp(snap.Hp, 0, Math.Max(1, snap.MaxHp));
        CurrentBreakGauge = snap.BreakGauge;
        IsEngaged = snap.IsEngaged;

        Vector3 targetPos = new(snap.Position.X, snap.Position.Y, snap.Position.Z);
        _netTargetPos = targetPos;
        if (!_hasNetTargetPos || GlobalPosition.DistanceTo(targetPos) > 4.0f)
        {
            GlobalPosition = targetPos;
            _hasNetTargetPos = true;
        }
        _facingRight = snap.FacingRight;
        _visual?.SetFacingRight(snap.FacingRight);

        // Defeat / Respawn sync
        if (snap.IsDefeated && !IsDefeated)
        {
            IsDefeated = true;
            IsEngaged = false;
            ClearTelegraphs();
            _cc.Clear();
            ClearBreakVisual();
            RemoveFromGroup(SkillTargetDummy.TargetGroup);
            if (_collider != null) _collider.Disabled = true;
            if (_visual != null) _visual.Visible = false;
            PixelfxLibrary.SpawnOneShot(this, "combat", "holy_sunburst", GlobalPosition + new Vector3(0.0f, 1.3f, 0.0f), pixelSize: 0.032f, billboard: true);
        }
        else if (!snap.IsDefeated && IsDefeated)
        {
            RespawnForRematch();
            IsNetworkClientControlled = true;
        }

        // Synced damage number popup on new HitSeq (ZERO "[경직]" text!)
        if (snap.HitSeq > _lastAppliedHitSeq && snap.LastHitDamage > 0)
        {
            _lastAppliedHitSeq = snap.HitSeq;
            Vector3 fromPos = new(snap.LastHitFromPos.X, snap.LastHitFromPos.Y, snap.LastHitFromPos.Z);
            Color popCol = Color.FromHtml(string.IsNullOrWhiteSpace(snap.LastHitAccentHex) ? "FFE066" : snap.LastHitAccentHex);
            Vector3 freePos = SkillTargetDummy.FindCollisionFreePopupPosition(GlobalPosition + new Vector3(0.0f, 0.65f, 0.0f), fromPos, GetViewport()?.GetCamera3D());
            SpawnPopup($"{snap.LastHitDamage}", popCol, freePos - GlobalPosition, 0.0f, registerCollisionFree: true);
            _hitShakeTimer = 0.12f;
            _visual?.TriggerHitFlash(Colors.White, 0.07f);
        }

        // Synced 2.5s Visual Break Stagger CC (tilt, jitter, amber tint, spinning overhead star icon!)
        if (snap.IsBroken && !_cc.IsActive && !IsDefeated)
        {
            Vector3 fromPos = new(snap.LastHitFromPos.X, snap.LastHitFromPos.Y, snap.LastHitFromPos.Z);
            TriggerBreakStagger(fromPos);
        }
        else if (!snap.IsBroken && _cc.IsActive)
        {
            _cc.Clear();
            ClearBreakVisual();
        }

        // Synced ground telegraph visuals
        if (!IsDefeated && !snap.IsBroken && snap.ActiveTelegraphType >= 0)
        {
            if (_lastAppliedTelegraphType != snap.ActiveTelegraphType || _telegraphMeshes.Count == 0)
            {
                _lastAppliedTelegraphType = snap.ActiveTelegraphType;
                StartPatternTelegraph(snap.ActiveTelegraphType, new Vector3(snap.TelegraphTargetPos.X, snap.TelegraphTargetPos.Y, snap.TelegraphTargetPos.Z));
            }
        }
        else if (_telegraphMeshes.Count > 0)
        {
            _lastAppliedTelegraphType = -1;
            ClearTelegraphs();
        }
    }

    public void SpawnSyncedByproductPopup(string lootText)
    {
        SpawnPopup(lootText, new Color(1.0f, 0.92f, 0.44f, 1.0f), new Vector3(0.0f, 2.95f, 0.0f), 0.14f);
    }

    private void ProcessNetworkClientVisuals(float dt)
    {
        if (_hasNetTargetPos && !IsDefeated)
        {
            float dist = GlobalPosition.DistanceTo(_netTargetPos);
            if (dist > 4.0f) GlobalPosition = _netTargetPos;
            else if (dist > 0.005f) GlobalPosition = GlobalPosition.Lerp(_netTargetPos, 1.0f - Mathf.Exp(-14.0f * dt));
        }

        if (IsDefeated) return;

        if (_cc.IsActive)
        {
            bool ccEnded = _cc.Update(dt);
            if (!ccEnded && _cc.IsActive)
            {
                StaggerVisualSample vis = _cc.EvaluateStaggerVisual();
                if (_visual != null)
                {
                    _visual.Position = new Vector3(vis.OffsetX * 1.45f, 0.0f, 0.0f);
                    _visual.Rotation = new Vector3(0.0f, 0.0f, vis.TiltRadians * 1.10f);
                    _visual.Scale = new Vector3(vis.ScaleX, vis.ScaleY, 1.0f);
                    _visual.SetCrowdControlTint(vis.TintDesaturate, StaggerTintColor, vis.TintAmount);
                }
                if (_staggerIcon != null)
                {
                    _staggerIcon.Visible = true;
                    _staggerIconTimer += dt;
                    if (_staggerIconTimer >= 0.09f)
                    {
                        _staggerIconTimer -= 0.09f;
                        _staggerIconFrame = (_staggerIconFrame + 1) % 6;
                        _staggerIcon.Frame = _staggerIconFrame;
                    }
                }
            }
            else
            {
                ClearBreakVisual();
            }
            return;
        }

        if (_telegraphMeshes.Count > 0) PulseTelegraphs(dt);

        if (_hitShakeTimer > 0.0f && _visual != null)
        {
            _hitShakeTimer = Mathf.Max(0.0f, _hitShakeTimer - dt);
            _hitShakeStep++;
            _visual.Position = new Vector3((_hitShakeStep % 2 == 0 ? 1.0f : -1.0f) * 0.07f, 0.0f, 0.0f);
            if (_hitShakeTimer <= 0.0f) _visual.Position = Vector3.Zero;
        }
        else if (_visual != null)
        {
            _breathTimer += dt;
            float step = Mathf.Floor(_breathTimer * 4.0f) / 4.0f;
            _visual.Scale = new Vector3(1.0f, Mathf.Sin(step * 3.0f) > 0.0f ? 1.02f : 1.0f, 1.0f);
        }
    }

    public void RespawnForRematch()
    {
        IsDefeated = false;
        IsEngaged = false;
        CurrentHp = MaxHp;
        CurrentBreakGauge = 0.0f;
        _cc.Clear();
        ClearBreakVisual();
        ClearTelegraphs();
        GlobalPosition = _homePos;
        _state = BossActionState.Idle;
        _patternCooldown = 1.6f;
        AddToGroup(SkillTargetDummy.TargetGroup);
        if (_collider != null) _collider.Disabled = false;
        if (_visual != null) _visual.Visible = true;
    }

    // =========================================================================
    // CRISP PIXEL GROUND TELEGRAPH MESHES (CIRCLE RING & LINEAR CHARGE LANE)
    // =========================================================================
    private void SpawnCircleTelegraph(Vector3 worldCenter, float radius, Color col)
    {
        Texture2D tex = BuildPixelRingTexture(col);
        var mat = new StandardMaterial3D
        {
            AlbedoTexture = tex,
            AlbedoColor = Colors.White,
            EmissionEnabled = true,
            EmissionTexture = tex,
            EmissionEnergyMultiplier = 1.65f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
        };
        // Spawn inside scene tree FIRST before assigning GlobalPosition (zero !is_inside_tree() errors!)
        var mesh = new MeshInstance3D
        {
            Name = "BossCircleTelegraph",
            Mesh = new QuadMesh { Size = new Vector2(radius * 2.0f, radius * 2.0f), Orientation = PlaneMesh.OrientationEnum.Y },
            MaterialOverride = mat,
            TopLevel = true,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(mesh);
        mesh.GlobalPosition = new Vector3(worldCenter.X, worldCenter.Y + 0.09f, worldCenter.Z);
        _telegraphMeshes.Add(mesh);
    }

    private void SpawnRectTelegraph(Vector3 worldCenter, Vector3 forwardDir, float width, float length, Color col)
    {
        Texture2D tex = BuildPixelLaneTexture(col);
        var mat = new StandardMaterial3D
        {
            AlbedoTexture = tex,
            AlbedoColor = Colors.White,
            EmissionEnabled = true,
            EmissionTexture = tex,
            EmissionEnergyMultiplier = 1.75f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
        };
        float yaw = Mathf.Atan2(forwardDir.X, forwardDir.Z);
        var mesh = new MeshInstance3D
        {
            Name = "BossLaneTelegraph",
            Mesh = new QuadMesh { Size = new Vector2(width, length), Orientation = PlaneMesh.OrientationEnum.Y },
            MaterialOverride = mat,
            TopLevel = true,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(mesh);
        mesh.GlobalPosition = new Vector3(worldCenter.X, worldCenter.Y + 0.09f, worldCenter.Z);
        mesh.Rotation = new Vector3(0.0f, yaw, 0.0f);
        _telegraphMeshes.Add(mesh);
    }

    private void PulseTelegraphs(float dt)
    {
        float pulse = 0.94f + 0.06f * Mathf.Sin(Time.GetTicksMsec() * 0.022f);
        foreach (MeshInstance3D m in _telegraphMeshes)
        {
            if (IsInstanceValid(m)) m.Scale = new Vector3(pulse, 1.0f, pulse);
        }
    }

    private void ClearTelegraphs()
    {
        _activeTelegraphType = -1;
        foreach (MeshInstance3D m in _telegraphMeshes)
        {
            if (IsInstanceValid(m)) m.QueueFree();
        }
        _telegraphMeshes.Clear();
    }

    private static Texture2D BuildPixelRingTexture(Color col)
    {
        const int sz = 64;
        Image img = Image.CreateEmpty(sz, sz, false, Image.Format.Rgba8);
        float c = (sz - 1) * 0.5f;
        for (int y = 0; y < sz; y++)
        {
            for (int x = 0; x < sz; x++)
            {
                float r = new Vector2(x - c, y - c).Length() / (sz * 0.48f);
                if (r > 1.0f) continue;
                if (r >= 0.86f)
                {
                    img.SetPixel(x, y, new Color(col.R, col.G, col.B, 0.94f));
                }
                else if (r >= 0.78f && ((x + y) % 2 == 0))
                {
                    img.SetPixel(x, y, new Color(col.R, col.G, col.B, 0.55f));
                }
                else if (r <= 0.78f)
                {
                    bool check = ((x / 2 + y / 2) % 2 == 0);
                    img.SetPixel(x, y, new Color(col.R, col.G, col.B, check ? 0.28f : 0.16f));
                }
            }
        }
        return ImageTexture.CreateFromImage(img);
    }

    private static Texture2D BuildPixelLaneTexture(Color col)
    {
        const int w = 32;
        const int h = 64;
        Image img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                bool border = x <= 2 || x >= w - 3 || y <= 2 || y >= h - 3;
                if (border)
                {
                    img.SetPixel(x, y, new Color(col.R, col.G, col.B, 0.94f));
                }
                else
                {
                    // Pixel chevrons pointing forward along lane
                    int cx = Mathf.Abs(x - w / 2);
                    bool chevron = ((y + cx) % 14) < 3;
                    img.SetPixel(x, y, new Color(col.R, col.G, col.B, chevron ? 0.58f : 0.22f));
                }
            }
        }
        return ImageTexture.CreateFromImage(img);
    }

    private void SpawnPopup(string text, Color color, Vector3 offset, float delaySec, bool registerCollisionFree = false)
    {
        int epoch = _manager?.MapTransitionEpoch ?? 0;
        var popup = new Label3D
        {
            Text = text,
            Font = _popupFont,
            FontSize = 36,
            OutlineSize = 11,
            Modulate = color,
            OutlineModulate = new Color(0.04f, 0.03f, 0.06f, 0.98f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            PixelSize = 0.0080f,
            TopLevel = true,
            Visible = delaySec <= 0.001f,
        };
        AddChild(popup);
        Vector3 startPos = GlobalPosition + offset;
        popup.GlobalPosition = startPos;
        if (registerCollisionFree) SkillTargetDummy.RegisterLivePopup(popup);

        Tween tw = CreateTween();
        if (delaySec > 0.001f)
        {
            tw.TweenInterval(delaySec);
            tw.TweenCallback(Callable.From(() =>
            {
                if (!IsInstanceValid(popup)) return;
                if (_manager != null && (_manager.IsTransitioning || _manager.MapTransitionEpoch != epoch))
                {
                    popup.QueueFree();
                    return;
                }
                popup.Visible = true;
            }));
        }
        tw.TweenProperty(popup, "global_position", startPos + new Vector3(0.0f, 0.88f, 0.0f), 0.78f)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tw.Parallel().TweenProperty(popup, "modulate:a", 0.0f, 0.40f).SetDelay(0.38f);
        tw.TweenCallback(Callable.From(() => { if (IsInstanceValid(popup)) popup.QueueFree(); }));
    }
}
