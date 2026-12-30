#nullable enable
using System;
using Fronteris.Lookdev;
using Godot;

namespace Fronteris.World;

/// <summary>
/// Hot-swappable field monster with separated logic/collision and WorldSpriteVisual.
/// Supports patrol roam, J/Q/E/R combat hits, knockback, damage popups, HP bar, resource drop, and respawn.
/// </summary>
public partial class FieldMonsterUnit : CharacterBody3D, IDamageableTarget, IWorldStateRestorable
{
    [Export] public string MonsterId { get; set; } = "plains_slime";
    [Export] public string DisplayName { get; set; } = "들판 슬라임";
    [Export] public int MaxHp { get; set; } = 180;
    [Export] public float PatrolRadius { get; set; } = 2.0f;
    [Export] public float MoveSpeed { get; set; } = 1.25f;
    [Export] public string DropResourceId { get; set; } = WorldProgressState.ResourceSlimeGel;
    [Export] public string DropResourceLabel { get; set; } = "슬라임 젤";
    [Export] public int DropAmount { get; set; } = 1;
    [Export] public string SecondaryDropResourceId { get; set; } = string.Empty;
    [Export] public string SecondaryDropResourceLabel { get; set; } = string.Empty;
    [Export] public int SecondaryDropAmount { get; set; } = 0;
    [Export] public float RespawnDelaySeconds { get; set; } = 14.0f;
    [Export] public float PixelSizeOverride { get; set; } = 0.0128f;
    [Export] public Color PlaceholderColor { get; set; } = new Color(0.28f, 0.78f, 0.56f, 1.0f);
    [Export] public float StaggerDuration { get; set; } = 0.90f;
    [Export] public float StaggerIconHeight { get; set; } = 1.18f;

    private static readonly Color StaggerTintColor = new(0.86f, 0.78f, 0.60f, 1.0f);

    public int CurrentHp { get; private set; }
    public bool IsDefeated { get; private set; }
    public bool IsNetworkClientControlled { get; set; }
    public int TotalHitsReceived { get; private set; }
    public WorldSpriteVisual? Visual => _visual;
    public bool IsStaggered => _cc.IsStaggered;
    public CrowdControlType ActiveCrowdControl => _cc.ActiveType;
    public bool IsAiPaused => IsDefeated || _cc.IsActionLocked;
    public bool IsStaggerIconVisible => _staggerIcon != null && _staggerIcon.Visible;
    public float CurrentVisualTiltDegrees => _visual != null ? Mathf.RadToDeg(_visual.Rotation.Z) : 0.0f;

    private readonly CrowdControlController _cc = new();
    private WorldSpriteVisual? _visual;
    private Sprite3D? _staggerIcon;
    private float _staggerIconTimer;
    private int _staggerIconFrame;
    private Label3D? _hpLabel;
    private CollisionShape3D? _collider;
    private WorldTransitionManager? _manager;
    private WorldProgressState? _progress;
    private Font? _popupFont;

    private Vector3 _homePos;
    private Vector3 _patrolTarget;
    private float _idleWaitTimer = 1.2f;
    private Vector3 _knockbackVel;
    private float _hitPauseRemaining;
    private float _respawnRemaining;
    private float _shakeRemaining;
    private float _shakeStepTimer;
    private int _shakeStep;

    // Host/Guest multiplayer sync state
    private int _hitSeq;
    private int _lastHitDamage;
    private string _lastHitAccentHex = "FFFFFF";
    private Vector3 _lastHitFromPos;
    private bool _lastHitWasStagger;
    private Vector3 _netTargetPos;
    private bool _hasNetTargetPos;
    private int _lastAppliedHitSeq;
    private bool _facingRight;

    public Vector3 GetTargetWorldPosition() => GlobalPosition;
    public ulong GetTargetInstanceId() => GetInstanceId();

    public override void _Ready()
    {
        AddToGroup(SkillTargetDummy.TargetGroup);
        CurrentHp = MaxHp;
        _homePos = GlobalPosition;
        _patrolTarget = _homePos;

        _popupFont = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 700,
        };

        _collider = GetNodeOrNull<CollisionShape3D>("CollisionShape3D");
        if (_collider == null)
        {
            _collider = new CollisionShape3D
            {
                Name = "CollisionShape3D",
                Shape = new CapsuleShape3D { Radius = 0.34f, Height = 0.90f },
                Position = new Vector3(0.0f, 0.45f, 0.0f),
            };
            AddChild(_collider);
        }

        // Strict logic/visual separation: all artwork lives under VisualRoot -> WorldSpriteVisual
        Node3D? visualRoot = GetNodeOrNull<Node3D>("VisualRoot");
        if (visualRoot == null)
        {
            visualRoot = new Node3D { Name = "VisualRoot" };
            AddChild(visualRoot);
        }

        _visual = visualRoot.GetNodeOrNull<WorldSpriteVisual>("SpriteVisual");
        if (_visual == null)
        {
            _visual = new WorldSpriteVisual
            {
                Name = "SpriteVisual",
                EntityCategory = "monsters",
                EntityId = MonsterId,
                PixelSizeOverride = PixelSizeOverride,
                PlaceholderColor = PlaceholderColor,
                EnableContactShadow = true,
            };
            visualRoot.AddChild(_visual);
        }
        else
        {
            _visual.EntityCategory = "monsters";
            _visual.EntityId = MonsterId;
            _visual.PixelSizeOverride = PixelSizeOverride;
            _visual.PlaceholderColor = PlaceholderColor;
            _visual.ReloadVisual();
        }

        _staggerIcon = SkillTargetDummy.CreateOverheadStaggerIcon(StaggerIconHeight);
        AddChild(_staggerIcon);

        _hpLabel = new Label3D
        {
            Name = "HpBarLabel",
            Font = _popupFont,
            FontSize = 22,
            OutlineSize = 6,
            PixelSize = 0.0065f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            Position = new Vector3(0.0f, 1.46f, 0.0f),
            Modulate = new Color(1.0f, 0.94f, 0.86f, 0.94f),
            OutlineModulate = new Color(0.06f, 0.05f, 0.09f, 0.95f),
            Visible = false,
        };
        AddChild(_hpLabel);
        UpdateHpLabel();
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
            _respawnRemaining -= dt;
            if (_respawnRemaining <= 0.0f)
            {
                Respawn();
            }
            return;
        }

        if (_cc.IsActive)
        {
            bool ccEnded = _cc.Update(dt);
            if (!ccEnded && _cc.IsActive)
            {
                StaggerVisualSample vis = _cc.EvaluateStaggerVisual();
                if (_visual != null)
                {
                    _visual.Position = new Vector3(vis.OffsetX, 0.0f, 0.0f);
                    _visual.Rotation = new Vector3(0.0f, 0.0f, vis.TiltRadians);
                    _visual.Scale = new Vector3(vis.ScaleX, vis.ScaleY, 1.0f);
                    _visual.SetCrowdControlTint(vis.TintDesaturate, StaggerTintColor, vis.TintAmount);
                }
                if (_staggerIcon != null)
                {
                    _staggerIcon.Visible = true;
                    _staggerIconTimer += dt;
                    if (_staggerIconTimer >= 0.10f)
                    {
                        _staggerIconTimer -= 0.10f;
                        _staggerIconFrame = (_staggerIconFrame + 1) % 6;
                        _staggerIcon.Frame = _staggerIconFrame;
                    }
                }
            }
            else
            {
                ClearCrowdControlVisual();
            }
        }
        else if (_shakeRemaining > 0.0f && _visual != null)
        {
            _shakeRemaining = Mathf.Max(0.0f, _shakeRemaining - dt);
            _shakeStepTimer -= dt;
            if (_shakeStepTimer <= 0.0f)
            {
                _shakeStepTimer = 0.032f;
                _shakeStep++;
                float sign = (_shakeStep % 2 == 0) ? 1.0f : -1.0f;
                _visual.Position = new Vector3(sign * 0.060f, 0.0f, 0.0f);
            }
            if (_shakeRemaining <= 0.0f)
            {
                _visual.Position = Vector3.Zero;
            }
        }

        Vector3 vel = Velocity;
        if (!IsOnFloor())
        {
            vel.Y -= 16.0f * dt;
        }
        else
        {
            vel.Y = 0.0f;
        }

        if (_knockbackVel.LengthSquared() > 0.01f)
        {
            vel.X = _knockbackVel.X;
            vel.Z = _knockbackVel.Z;
            _knockbackVel = _knockbackVel.MoveToward(Vector3.Zero, 18.0f * dt);
            _visual?.SetMoving(false);
        }
        else if (_cc.IsActionLocked)
        {
            // AI completely paused while Crowd Controlled (patrol/roam timers frozen!)
            vel.X = 0.0f;
            vel.Z = 0.0f;
            _visual?.SetMoving(false);
        }
        else if (_hitPauseRemaining > 0.0f)
        {
            _hitPauseRemaining -= dt;
            vel.X = 0.0f;
            vel.Z = 0.0f;
            _visual?.SetMoving(false);
        }
        else
        {
            UpdatePatrol(dt, ref vel);
        }

        Velocity = vel;
        MoveAndSlide();
    }

    private void ClearCrowdControlVisual()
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

    private void UpdatePatrol(float dt, ref Vector3 vel)
    {
        if (_idleWaitTimer > 0.0f)
        {
            _idleWaitTimer -= dt;
            vel.X = 0.0f;
            vel.Z = 0.0f;
            _visual?.SetMoving(false);
            if (_idleWaitTimer <= 0.0f)
            {
                float angle = (float)GD.RandRange(0.0, Mathf.Tau);
                float r = (float)GD.RandRange(0.55, PatrolRadius);
                _patrolTarget = _homePos + new Vector3(Mathf.Cos(angle) * r, 0.0f, Mathf.Sin(angle) * r);
            }
            return;
        }

        Vector3 diff = new Vector3(_patrolTarget.X - GlobalPosition.X, 0.0f, _patrolTarget.Z - GlobalPosition.Z);
        if (diff.Length() <= 0.25f)
        {
            _idleWaitTimer = (float)GD.RandRange(1.4, 2.8);
            vel.X = 0.0f;
            vel.Z = 0.0f;
            _visual?.SetMoving(false);
            return;
        }

        Vector3 dir = diff.Normalized();
        vel.X = dir.X * MoveSpeed;
        vel.Z = dir.Z * MoveSpeed;
        _visual?.SetMoving(true);
        if (Mathf.Abs(dir.X) > 0.05f)
        {
            _facingRight = dir.X > 0.0f;
            _visual?.SetFacingRight(_facingRight);
        }
    }

    public void TakeHit(int damage, Vector3 hitFromWorldPos, Color accentColor, bool isStagger = false)
    {
        if (IsDefeated || IsNetworkClientControlled) return;

        TotalHitsReceived++;
        CurrentHp = Mathf.Max(0, CurrentHp - damage);

        Vector3 away = new Vector3(GlobalPosition.X - hitFromWorldPos.X, 0.0f, GlobalPosition.Z - hitFromWorldPos.Z);
        if (away.LengthSquared() > 0.001f)
        {
            _knockbackVel = away.Normalized() * (isStagger ? 3.8f : 2.6f);
        }

        if (isStagger)
        {
            float recoilDirX = away.LengthSquared() > 0.001f ? away.X : 1.0f;
            _cc.Apply(CrowdControlType.Stagger, StaggerDuration, recoilDirX);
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
                _visual.Position = new Vector3(initVis.OffsetX, 0.0f, 0.0f);
                _visual.Rotation = new Vector3(0.0f, 0.0f, initVis.TiltRadians);
                _visual.Scale = new Vector3(initVis.ScaleX, initVis.ScaleY, 1.0f);
            }
        }
        else
        {
            _shakeRemaining = 0.15f;
            _hitPauseRemaining = 0.20f;
            _visual?.TriggerHitFlash(Colors.White, 0.07f);
            if (!_cc.IsActive)
            {
                _visual?.PlayHurtAnim();
            }
        }

        UpdateHpLabel();
        // Pure numeric damage popup (zero "[경직]" text!) with live screen-space collision-free stacking
        Vector3 freePos = SkillTargetDummy.FindCollisionFreePopupPosition(GlobalPosition, hitFromWorldPos, GetViewport()?.GetCamera3D());
        float awayDir = away.LengthSquared() > 0.01f ? Mathf.Sign(away.X) : 1.0f;
        SpawnPopup($"{damage}", accentColor, freePos - GlobalPosition, 0.0f, registerCollisionFree: true);

        _hitSeq++;
        _lastHitDamage = damage;
        _lastHitAccentHex = accentColor.ToHtml(false);
        _lastHitFromPos = hitFromWorldPos;
        _lastHitWasStagger = isStagger;

        if (CurrentHp <= 0)
        {
            OnDefeated(awayDir);
        }
        else if (_manager?.NetworkManager?.IsNetworkHost == true)
        {
            _manager.NetworkManager.BroadcastHostMonsterSnapshot(BuildNetworkSnapshot(_manager.GetCurrentRegionId()), reliable: true);
        }
    }

    private void OnDefeated(float awayDir)
    {
        IsDefeated = true;
        _cc.Clear();
        ClearCrowdControlVisual();
        _respawnRemaining = RespawnDelaySeconds;
        RemoveFromGroup(SkillTargetDummy.TargetGroup);

        if (_collider != null) _collider.Disabled = true;
        if (_visual != null) _visual.Visible = false;
        if (_hpLabel != null) _hpLabel.Visible = false;

        if (_progress != null)
        {
            // Strict 0G Byproduct Economy: monsters NEVER drop gold or direct EXP/Contribution!
            string primaryName = string.IsNullOrWhiteSpace(DropResourceLabel)
                ? WorldProgressState.GetResourceDisplayName(DropResourceId)
                : DropResourceLabel;
            string secondaryName = string.IsNullOrWhiteSpace(SecondaryDropResourceLabel)
                ? WorldProgressState.GetResourceDisplayName(SecondaryDropResourceId)
                : SecondaryDropResourceLabel;

            _progress.RecordMonsterByproductDrop(DropResourceId, DropAmount, SecondaryDropResourceId, SecondaryDropAmount);

            string lootTxt = !string.IsNullOrWhiteSpace(SecondaryDropResourceId) && SecondaryDropAmount > 0
                ? $"+{DropAmount} {primaryName}  ·  +{SecondaryDropAmount} {secondaryName}"
                : $"+{DropAmount} {primaryName}";
            SpawnPopup(lootTxt, new Color(0.76f, 1.0f, 0.78f, 1.0f), new Vector3(awayDir * 0.45f, 2.78f, 0.0f), 0.14f);

            _manager?.ShowToast($"{DisplayName} 처치 — 부산물 획득: {lootTxt}", 2.4f);

            if (_manager?.NetworkManager?.IsNetworkHost == true)
            {
                string regId = _manager.GetCurrentRegionId();
                _manager.NetworkManager.BroadcastHostMonsterSnapshot(BuildNetworkSnapshot(regId), reliable: true);
                _manager.NetworkManager.BroadcastHostByproductShare(new ByproductShareEvent
                {
                    RegionId = regId,
                    EnemyDisplayName = DisplayName,
                    IsBoss = false,
                    PrimaryResourceId = DropResourceId,
                    PrimaryAmount = DropAmount,
                    SecondaryResourceId = SecondaryDropResourceId,
                    SecondaryAmount = SecondaryDropAmount,
                    PopupPos = new Vec3Dto(GlobalPosition.X, GlobalPosition.Y, GlobalPosition.Z),
                });
            }
        }
    }

    public MonsterSyncSnapshot BuildNetworkSnapshot(string regionId)
    {
        return new MonsterSyncSnapshot
        {
            MonsterKey = Name.ToString(),
            MonsterId = MonsterId,
            RegionId = regionId,
            Position = new Vec3Dto(GlobalPosition.X, GlobalPosition.Y, GlobalPosition.Z),
            FacingRight = _facingRight,
            Hp = CurrentHp,
            MaxHp = MaxHp,
            IsStaggered = IsStaggered,
            StaggerRemaining = _cc.RemainingSeconds,
            IsDefeated = IsDefeated,
            HitSeq = _hitSeq,
            LastHitDamage = _lastHitDamage,
            LastHitAccentHex = _lastHitAccentHex,
            LastHitFromPos = new Vec3Dto(_lastHitFromPos.X, _lastHitFromPos.Y, _lastHitFromPos.Z),
            LastHitWasStagger = _lastHitWasStagger,
        };
    }

    public void ApplyNetworkSnapshot(MonsterSyncSnapshot snap)
    {
        IsNetworkClientControlled = true;
        CurrentHp = Mathf.Clamp(snap.Hp, 0, Math.Max(1, snap.MaxHp));
        Vector3 targetPos = new(snap.Position.X, snap.Position.Y, snap.Position.Z);
        _netTargetPos = targetPos;
        if (!_hasNetTargetPos || GlobalPosition.DistanceTo(targetPos) > 4.0f)
        {
            GlobalPosition = targetPos;
            _hasNetTargetPos = true;
        }
        _facingRight = snap.FacingRight;
        _visual?.SetFacingRight(snap.FacingRight);

        if (snap.IsDefeated && !IsDefeated)
        {
            IsDefeated = true;
            _cc.Clear();
            ClearCrowdControlVisual();
            RemoveFromGroup(SkillTargetDummy.TargetGroup);
            if (_collider != null) _collider.Disabled = true;
            if (_visual != null) _visual.Visible = false;
            if (_hpLabel != null) _hpLabel.Visible = false;
        }
        else if (!snap.IsDefeated && IsDefeated)
        {
            Respawn();
            IsNetworkClientControlled = true;
        }

        if (snap.HitSeq > _lastAppliedHitSeq && snap.LastHitDamage > 0)
        {
            _lastAppliedHitSeq = snap.HitSeq;
            Vector3 fromPos = new(snap.LastHitFromPos.X, snap.LastHitFromPos.Y, snap.LastHitFromPos.Z);
            Color popCol = Color.FromHtml(string.IsNullOrWhiteSpace(snap.LastHitAccentHex) ? "FFFFFF" : snap.LastHitAccentHex);
            Vector3 freePos = SkillTargetDummy.FindCollisionFreePopupPosition(GlobalPosition, fromPos, GetViewport()?.GetCamera3D());
            SpawnPopup($"{snap.LastHitDamage}", popCol, freePos - GlobalPosition, 0.0f, registerCollisionFree: true);
            _shakeRemaining = 0.14f;
            _visual?.TriggerHitFlash(Colors.White, 0.07f);
        }

        if (snap.IsStaggered && !_cc.IsActive && !IsDefeated)
        {
            Vector3 away = new(GlobalPosition.X - snap.LastHitFromPos.X, 0.0f, GlobalPosition.Z - snap.LastHitFromPos.Z);
            _cc.Apply(CrowdControlType.Stagger, MathF.Max(0.25f, snap.StaggerRemaining), away.LengthSquared() > 0.001f ? away.X : 1.0f);
            if (_staggerIcon != null) _staggerIcon.Visible = true;
            _visual?.SetCrowdControlState(CrowdControlType.Stagger);
        }
        else if (!snap.IsStaggered && _cc.IsActive)
        {
            _cc.Clear();
            ClearCrowdControlVisual();
        }

        UpdateHpLabel();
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
            bool ended = _cc.Update(dt);
            if (!ended && _cc.IsActive)
            {
                StaggerVisualSample vis = _cc.EvaluateStaggerVisual();
                if (_visual != null)
                {
                    _visual.Position = new Vector3(vis.OffsetX, 0.0f, 0.0f);
                    _visual.Rotation = new Vector3(0.0f, 0.0f, vis.TiltRadians);
                    _visual.Scale = new Vector3(vis.ScaleX, vis.ScaleY, 1.0f);
                    _visual.SetCrowdControlTint(vis.TintDesaturate, StaggerTintColor, vis.TintAmount);
                }
                if (_staggerIcon != null)
                {
                    _staggerIcon.Visible = true;
                    _staggerIconTimer += dt;
                    if (_staggerIconTimer >= 0.10f)
                    {
                        _staggerIconTimer -= 0.10f;
                        _staggerIconFrame = (_staggerIconFrame + 1) % 6;
                        _staggerIcon.Frame = _staggerIconFrame;
                    }
                }
            }
            else
            {
                ClearCrowdControlVisual();
            }
        }
        else if (_shakeRemaining > 0.0f && _visual != null)
        {
            _shakeRemaining = Mathf.Max(0.0f, _shakeRemaining - dt);
            _shakeStep++;
            _visual.Position = new Vector3((_shakeStep % 2 == 0 ? 1.0f : -1.0f) * 0.06f, 0.0f, 0.0f);
            if (_shakeRemaining <= 0.0f) _visual.Position = Vector3.Zero;
        }
    }

    private void Respawn()
    {
        IsDefeated = false;
        _cc.Clear();
        ClearCrowdControlVisual();
        CurrentHp = MaxHp;
        GlobalPosition = _homePos;
        _patrolTarget = _homePos;
        _idleWaitTimer = 1.0f;
        AddToGroup(SkillTargetDummy.TargetGroup);

        if (_collider != null) _collider.Disabled = false;
        if (_visual != null) _visual.Visible = true;
        UpdateHpLabel();
    }

    private void UpdateHpLabel()
    {
        if (_hpLabel == null) return;
        if (CurrentHp >= MaxHp)
        {
            _hpLabel.Visible = false;
            return;
        }
        _hpLabel.Visible = true;
        int filled = Mathf.Clamp((int)Mathf.Ceil((CurrentHp / (float)MaxHp) * 6.0f), 0, 6);
        string bar = new string('█', filled) + new string('░', 6 - filled);
        _hpLabel.Text = $"{DisplayName}\n{bar} {CurrentHp}/{MaxHp}";
    }

    private void SpawnPopup(string text, Color color, Vector3 offset, float delaySec, bool registerCollisionFree = false)
    {
        int epoch = _manager?.MapTransitionEpoch ?? 0;
        var popup = new Label3D
        {
            Text = text,
            Font = _popupFont,
            FontSize = 31,
            OutlineSize = 10,
            Modulate = color,
            OutlineModulate = new Color(0.04f, 0.03f, 0.06f, 0.98f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            PixelSize = 0.0072f,
            TopLevel = true,
            Visible = delaySec <= 0.001f,
        };
        AddChild(popup);
        Vector3 startPos = GlobalPosition + offset;
        popup.GlobalPosition = startPos;
        if (registerCollisionFree)
        {
            SkillTargetDummy.RegisterLivePopup(popup);
        }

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
        tw.TweenProperty(popup, "global_position", startPos + new Vector3(0.0f, 0.76f, 0.0f), 0.76f)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tw.Parallel().TweenProperty(popup, "modulate:a", 0.0f, 0.40f).SetDelay(0.36f);
        tw.TweenCallback(Callable.From(() => { if (IsInstanceValid(popup)) popup.QueueFree(); }));
    }
}
