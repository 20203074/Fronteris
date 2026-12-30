#nullable enable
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
    [Export] public float RespawnDelaySeconds { get; set; } = 14.0f;
    [Export] public float PixelSizeOverride { get; set; } = 0.0128f;
    [Export] public Color PlaceholderColor { get; set; } = new Color(0.28f, 0.78f, 0.56f, 1.0f);

    public int CurrentHp { get; private set; }
    public bool IsDefeated { get; private set; }
    public int TotalHitsReceived { get; private set; }
    public WorldSpriteVisual? Visual => _visual;

    private WorldSpriteVisual? _visual;
    private Label3D? _hpLabel;
    private CollisionShape3D? _collider;
    private WorldTransitionManager? _manager;
    private WorldProgressState? _progress;
    private Font? _popupFont;

    private Vector3 _homePos;
    private Vector3 _patrolTarget;
    private float _idleWaitTimer = 1.2f;
    private Vector3 _knockbackVel;
    private float _staggerRemaining;
    private float _respawnRemaining;
    private float _shakeRemaining;
    private float _shakeStepTimer;
    private int _shakeStep;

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

        _hpLabel = new Label3D
        {
            Name = "HpBarLabel",
            Font = _popupFont,
            FontSize = 22,
            OutlineSize = 6,
            PixelSize = 0.0065f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            Position = new Vector3(0.0f, 1.32f, 0.0f),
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
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        if (IsDefeated)
        {
            _respawnRemaining -= dt;
            if (_respawnRemaining <= 0.0f)
            {
                Respawn();
            }
            return;
        }

        if (_shakeRemaining > 0.0f && _visual != null)
        {
            _shakeRemaining = Mathf.Max(0.0f, _shakeRemaining - dt);
            _shakeStepTimer -= dt;
            if (_shakeStepTimer <= 0.0f)
            {
                _shakeStepTimer = 0.032f;
                _shakeStep++;
                float sign = (_shakeStep % 2 == 0) ? 1.0f : -1.0f;
                _visual.Position = new Vector3(sign * 0.065f, 0.0f, 0.0f);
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
        else if (_staggerRemaining > 0.0f)
        {
            _staggerRemaining -= dt;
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
            _visual?.SetFacingRight(dir.X > 0.0f);
        }
    }

    public void TakeHit(int damage, Vector3 hitFromWorldPos, Color accentColor, bool isStagger = false)
    {
        if (IsDefeated) return;

        TotalHitsReceived++;
        CurrentHp = Mathf.Max(0, CurrentHp - damage);
        _shakeRemaining = isStagger ? 0.22f : 0.15f;
        _staggerRemaining = isStagger ? 0.55f : 0.20f;

        Vector3 away = new Vector3(GlobalPosition.X - hitFromWorldPos.X, 0.0f, GlobalPosition.Z - hitFromWorldPos.Z);
        if (away.LengthSquared() > 0.001f)
        {
            _knockbackVel = away.Normalized() * (isStagger ? 4.4f : 2.8f);
        }

        _visual?.TriggerHitFlash(Colors.White, 0.09f);
        _visual?.PlayHurtAnim();
        UpdateHpLabel();
        // Live screen-space collision-free popup placement so multi-hit volleys across adjacent monsters NEVER overlap!
        Vector3 freePos = SkillTargetDummy.FindCollisionFreePopupPosition(GlobalPosition, hitFromWorldPos, GetViewport()?.GetCamera3D());
        float awayDir = away.LengthSquared() > 0.01f ? Mathf.Sign(away.X) : 1.0f;
        string dmgText = isStagger ? $"{damage}!\n[경직]" : $"{damage}";
        SpawnPopup(dmgText, accentColor, freePos - GlobalPosition, 0.0f, registerCollisionFree: true);

        if (CurrentHp <= 0)
        {
            OnDefeated(awayDir);
        }
    }

    private void OnDefeated(float awayDir)
    {
        IsDefeated = true;
        _respawnRemaining = RespawnDelaySeconds;
        RemoveFromGroup(SkillTargetDummy.TargetGroup);

        if (_collider != null) _collider.Disabled = true;
        if (_visual != null) _visual.Visible = false;
        if (_hpLabel != null) _hpLabel.Visible = false;

        if (_progress != null && DropAmount > 0)
        {
            _progress.AddResource(DropResourceId, DropAmount);
            string resName = string.IsNullOrWhiteSpace(DropResourceLabel)
                ? WorldProgressState.GetResourceDisplayName(DropResourceId)
                : DropResourceLabel;
            // Staggered + opposite-shifted loot popup high above target so it stays clear of both damage & Paladin!
            SpawnPopup($"+{DropAmount} {resName}", new Color(0.72f, 1.0f, 0.78f, 1.0f), new Vector3(awayDir * 0.56f, 1.88f, 0.0f), 0.16f);
            _manager?.ShowToast($"{DisplayName} 처치 — {resName} +{DropAmount}");
        }
    }

    private void Respawn()
    {
        IsDefeated = false;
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
