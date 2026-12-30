#nullable enable
using System;
using System.Collections.Generic;
using Fronteris.Classes;
using Fronteris.Skills;
using Fronteris.Vfx;
using Fronteris.World;
using Godot;

namespace Fronteris.Lookdev;

public partial class Hd2dSkillCaster : Node3D
{
    public const float BasicAttackCooldown = 0.35f;
    public const int BasicAttackDamage = 55;
    public const int BasicCombo2Damage = 70;
    public const float SkillWindupDelay = Hd2dPixelCharacterRig.WindupDuration; // 0.08s windup for PartRig/Legacy fallback

    public event Action<SkillSlot, CompiledSkillSpec>? SkillCast;
    public event Action<SkillCastSyncEvent>? LocalSkillCastBroadcast;

    /// <summary>
    /// Optional Host-Authoritative network damage interceptor (set ONLY when Guest is joined in ENet party).
    /// Returns true if the hit was forwarded to Host via RPC (preventing local duplicate damage).
    /// </summary>
    public Func<IDamageableTarget, int, Vector3, Color, bool, bool>? InterceptNetworkDamage { get; set; }

    [Export] public Hd2dPlayerController? Player { get; set; }
    [Export] public Hd2dCameraRig? CameraRig { get; set; }
    [Export] public Node3D? VfxRoot { get; set; }
    [Export] public float BaseAttackPower { get; set; } = 100.0f;

    public bool InputLocked { get; set; }
    public CompiledSkillLoadout? Loadout { get; private set; }
    public float BasicAttackCooldownRemaining => Mathf.Max(0.0f, _basicCooldownRemaining);

    /// <summary>Diagnostics for automated verification of FullSheetAnims hitFrame synchronization.</summary>
    public int HitFrameEventsHandled { get; private set; }
    public string LastHitFrameEventTag { get; private set; } = string.Empty;
    public int LastAfterimageUsedAtlas { get; private set; }

    private readonly Dictionary<SkillSlot, float> _cooldownRemaining = new()
    {
        [SkillSlot.ActiveQ] = 0.0f,
        [SkillSlot.ActiveE] = 0.0f,
        [SkillSlot.ActiveR] = 0.0f,
    };

    private readonly List<ActiveProjectile> _projectiles = new();
    private readonly List<ActiveFlipbook> _flipbooks = new();

    private Texture2D? _texSlashArc;
    private Texture2D? _texCrimsonVortex;
    private Texture2D? _texCrescentWave;
    private Texture2D? _texAegisBarrier;
    private Texture2D? _texHitSpark;
    private Texture2D? _texBasicProj;
    private Texture2D? _texArcherArrow;
    private Shader? _solidTintShader;
    private Font? _popupFont;

    private float _basicCooldownRemaining;
    private float _hitstopRemaining;

    // Pending FullSheetAnims hitFrames contexts
    private CharacterClassData? _pendingBasicClass;
    private CompiledSkillSpec? _pendingSkillQSpec;
    private int _pendingSkillQHitIndex;
    private CompiledSkillSpec? _pendingSkillRSpec;
    private bool _pendingSkillRFired;

    private sealed class ActiveProjectile
    {
        public Node3D Root { get; init; } = null!;
        public Sprite3D Sprite { get; init; } = null!;
        public Vector3 Velocity { get; init; }
        public float LifeRemaining { get; set; }
        public float FrameTimer { get; set; }
        public int Damage { get; init; }
        public float HitRadius { get; init; }
        public bool Piercing { get; init; }
        public float HitstopSeconds { get; init; }
        public float ShakeIntensity { get; init; }
        public Color AccentColor { get; init; }
        public int FixedRow { get; init; }
        public int HealPerHit { get; init; }
        public bool IsVisualOnly { get; init; }
        public HashSet<ulong> HitTargetIds { get; } = new();
    }

    private sealed class ActiveFlipbook
    {
        public Node3D Root { get; init; } = null!;
        public Sprite3D Sprite { get; init; } = null!;
        public OmniLight3D? Light { get; init; }
        public float InitialLightEnergy { get; init; }
        public int TotalFrames { get; init; }
        public float Fps { get; init; }
        public bool Loop { get; init; }
        public float TotalDuration { get; init; }
        public float Elapsed { get; set; }
        public float FrameTimer { get; set; }
        public int CurrentFrame { get; set; }
    }

    public override void _Ready()
    {
        _texSlashArc = ResourceLoader.Load<Texture2D>("res://assets/vfx/pixel/vfx_slash_arc.png");
        _texCrimsonVortex = ResourceLoader.Load<Texture2D>("res://assets/vfx/pixel/vfx_crimson_vortex.png");
        _texCrescentWave = ResourceLoader.Load<Texture2D>("res://assets/vfx/pixel/vfx_crescent_wave.png");
        _texAegisBarrier = ResourceLoader.Load<Texture2D>("res://assets/vfx/pixel/vfx_aegis_barrier.png");
        _texHitSpark = ResourceLoader.Load<Texture2D>("res://assets/vfx/pixel/vfx_hit_spark.png");
        _texBasicProj = ResourceLoader.Load<Texture2D>("res://assets/vfx/pixel/vfx_basic_proj.png");
        _texArcherArrow = ResourceLoader.Load<Texture2D>("res://assets/vfx/vfx_archer_arrow.png");
        _solidTintShader = ResourceLoader.Load<Shader>("res://assets/shaders/sprite_solid_tint.gdshader");

        _popupFont = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 700,
        };

        if (Player != null)
        {
            Player.OnAnimHitFrame += HandlePlayerAnimHitFrame;
            Player.OnAnimStarted += HandlePlayerAnimStarted;
        }
    }

    public override void _ExitTree()
    {
        if (Player != null)
        {
            Player.OnAnimHitFrame -= HandlePlayerAnimHitFrame;
            Player.OnAnimStarted -= HandlePlayerAnimStarted;
        }
    }

    private void HandlePlayerAnimStarted(string animName)
    {
        if (Player == null) return;
        if (string.Equals(animName, CharacterAnimKeys.Attack2, StringComparison.OrdinalIgnoreCase))
        {
            _pendingBasicClass = Player.CurrentClass;
            _basicCooldownRemaining = BasicAttackCooldown;
            // Fallback timer only if attack_2 exists without hitFrames
            if (!Player.HasFullSheetAnimWithHitFrames(CharacterAnimKeys.Attack2))
            {
                CharacterClassData cls = Player.CurrentClass;
                Tween windup = CreateTween();
                windup.TweenInterval(SkillWindupDelay);
                windup.TweenCallback(Callable.From(() => ExecuteBasicAttackImpact(cls, isComboSecondHit: true)));
            }
        }
    }

    private void HandlePlayerAnimHitFrame(string animName, int frame)
    {
        if (Player == null || !Player.UsingFullSheetAnims) return;

        HitFrameEventsHandled++;
        LastHitFrameEventTag = $"{animName}@{frame}";

        if (string.Equals(animName, CharacterAnimKeys.Attack1, StringComparison.OrdinalIgnoreCase))
        {
            ExecuteBasicAttackImpact(_pendingBasicClass ?? Player.CurrentClass, isComboSecondHit: false, hitstopSec: 0.045f);
            return;
        }

        if (string.Equals(animName, CharacterAnimKeys.Attack2, StringComparison.OrdinalIgnoreCase))
        {
            ExecuteBasicAttackImpact(_pendingBasicClass ?? Player.CurrentClass, isComboSecondHit: true, hitstopSec: 0.045f);
            return;
        }

        if (string.Equals(animName, CharacterAnimKeys.SkillQ, StringComparison.OrdinalIgnoreCase) && _pendingSkillQSpec != null)
        {
            ExecuteSkillQSingleHitFrame(_pendingSkillQSpec, _pendingSkillQHitIndex);
            _pendingSkillQHitIndex++;
            return;
        }

        if (string.Equals(animName, CharacterAnimKeys.SkillR, StringComparison.OrdinalIgnoreCase) && _pendingSkillRSpec != null && !_pendingSkillRFired)
        {
            _pendingSkillRFired = true;
            ExecuteAegisImpact(_pendingSkillRSpec);
        }
    }

    public void SetLoadout(CompiledSkillLoadout loadout)
    {
        Loadout = loadout;
    }

    public float GetRemainingCooldown(SkillSlot slot)
    {
        return _cooldownRemaining.TryGetValue(slot, out float rem) ? Mathf.Max(0.0f, rem) : 0.0f;
    }

    public float GetMaxCooldown(SkillSlot slot)
    {
        CompiledSkillSpec? spec = Loadout?.GetBySlot(slot);
        return spec?.Cooldown ?? 0.0f;
    }

    public void ResetCooldowns()
    {
        _cooldownRemaining[SkillSlot.ActiveQ] = 0.0f;
        _cooldownRemaining[SkillSlot.ActiveE] = 0.0f;
        _cooldownRemaining[SkillSlot.ActiveR] = 0.0f;
        _basicCooldownRemaining = 0.0f;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (InputLocked)
        {
            return;
        }

        // Left mouse click in world (UI buttons consume clicks before _UnhandledInput!) -> Basic weapon attack
        if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left && mb.Pressed)
        {
            if (TryBasicAttack())
            {
                GetViewport().SetInputAsHandled();
            }
            return;
        }

        if (@event is not InputEventKey key || !key.Pressed || key.Echo)
        {
            return;
        }

        switch (key.Keycode)
        {
            case Key.J:
                if (TryBasicAttack()) GetViewport().SetInputAsHandled();
                break;
            case Key.Q:
                if (TryCast(SkillSlot.ActiveQ)) GetViewport().SetInputAsHandled();
                break;
            case Key.E:
                if (TryCast(SkillSlot.ActiveE)) GetViewport().SetInputAsHandled();
                break;
            case Key.R:
                if (TryCast(SkillSlot.ActiveR)) GetViewport().SetInputAsHandled();
                break;
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        if (_basicCooldownRemaining > 0.0f)
        {
            _basicCooldownRemaining = Mathf.Max(0.0f, _basicCooldownRemaining - dt);
        }

        SkillSlot[] slots = { SkillSlot.ActiveQ, SkillSlot.ActiveE, SkillSlot.ActiveR };
        foreach (SkillSlot slot in slots)
        {
            if (_cooldownRemaining[slot] > 0.0f)
            {
                _cooldownRemaining[slot] = Mathf.Max(0.0f, _cooldownRemaining[slot] - dt);
            }
        }

        if (_hitstopRemaining > 0.0f)
        {
            _hitstopRemaining = Mathf.Max(0.0f, _hitstopRemaining - dt);
            return;
        }

        UpdateProjectiles(dt);
        UpdateFlipbooks(dt);
    }

    /// <summary>
    /// Class-specific basic weapon attack (J / Left Click):
    /// - FullSheetAnims: triggers attack_1, allows 2-hit attack_1 -> attack_2 combo buffering during final 3 frames,
    ///   and fires impact/projectile strictly on OnAnimHitFrame events!
    /// - PartRig / LegacySheet: existing 0.08s windup synchronization preserved 100%.
    /// </summary>
    public bool TryBasicAttack()
    {
        if (Player == null) return false;

        CharacterClassData cls = Player.CurrentClass;

        if (Player.UsingFullSheetAnims)
        {
            // Allow buffering attack_2 during final 3 frames of attack_1 even if cooldown hasn't fully expired
            bool inComboWindow = Player.IsInFullSheetAttack1ComboWindow();
            if (!inComboWindow && _basicCooldownRemaining > 0.001f)
            {
                return false;
            }

            _pendingBasicClass = cls;
            BasicAttackRequestResult res = Player.RequestFullSheetBasicAttack();
            if (res == BasicAttackRequestResult.Ignored)
            {
                return false;
            }
            if (res == BasicAttackRequestResult.BufferedCombo)
            {
                return true;
            }

            _basicCooldownRemaining = BasicAttackCooldown;
            // If attack_1 has hitFrames, HandlePlayerAnimHitFrame fires the impact on exact frame; otherwise fallback 0.08s
            if (!Player.HasFullSheetAnimWithHitFrames(CharacterAnimKeys.Attack1))
            {
                Tween fallbackWindup = CreateTween();
                fallbackWindup.TweenInterval(SkillWindupDelay);
                fallbackWindup.TweenCallback(Callable.From(() => ExecuteBasicAttackImpact(cls, isComboSecondHit: false)));
            }
            return true;
        }

        // PartRig / LegacySheet fallback (exact existing 0.08s windup sync!)
        if (_basicCooldownRemaining > 0.001f)
        {
            return false;
        }

        _basicCooldownRemaining = BasicAttackCooldown;
        Player.PlayBasicAttackPose(Hd2dPixelCharacterRig.DefaultAttackDuration);

        Tween windup = CreateTween();
        windup.TweenInterval(SkillWindupDelay);
        windup.TweenCallback(Callable.From(() => ExecuteBasicAttackImpact(cls, isComboSecondHit: false)));
        return true;
    }

    private void ExecuteBasicAttackImpact(CharacterClassData cls, bool isComboSecondHit, float hitstopSec = 0.035f)
    {
        if (Player == null) return;

        int dmg = isComboSecondHit ? BasicCombo2Damage : BasicAttackDamage;
        Vector3 forward = GetFlatForward();
        EmitSkillCastSync(isComboSecondHit ? "basic2" : "basic", cls.Id, Player.GlobalPosition, forward, Player.IsFacingRight, 0, 1.4f, 1, 0.0f, 0.35f);
        if (cls.IsRangedBasicAttack)
        {
            SpawnBasicRangedProjectile(cls, forward, dmg, hitstopSec);
            return;
        }

        Vector3 strikeCenter = Player.GlobalPosition + forward * 0.92f + new Vector3(0.0f, 0.44f, 0.0f);
        Color tint = cls.Id == CharacterClassCatalog.FlameRogueId
            ? new Color(1.0f, 0.48f, 0.78f, 1.0f)
            : (isComboSecondHit ? new Color(1.0f, 0.78f, 0.34f, 1.0f) : new Color(1.0f, 0.92f, 0.58f, 1.0f));

        float slashRadius = isComboSecondHit ? 1.16f : 0.98f;
        // Primary bold golden/pink camera-tilted pixel slash arc (restored chunky impact, swept cleanly forward!)
        SpawnSlashArcFlipbook(
            Player.GlobalPosition + forward * 0.74f,
            slashRadius,
            tint,
            isComboSecondHit ? 1 : 0,
            heightY: 0.56f,
            fps: 18.0f,
            tiltDeg: -46.0f);
        // Optional subtle pixelfx flash spark layered along strike tip for extra punch
        if (cls.Id == CharacterClassCatalog.FlameRogueId || isComboSecondHit)
        {
            SpawnHitSparkFlipbook(strikeCenter, tint);
        }

        int hits = ApplyMeleeForwardDamage(Player.GlobalPosition, forward, reach: isComboSecondHit ? 2.10f : 1.95f, damage: dmg, accentColor: tint);
        if (hits > 0)
        {
            TriggerImpactJuice(hitstopSec, isComboSecondHit ? 0.08f : 0.06f);
        }
    }

    private void SpawnBasicRangedProjectile(CharacterClassData cls, Vector3 forward, int damage, float hitstopSec)
    {
        if (Player == null) return;
        bool useCrispArrow = cls.Id == CharacterClassCatalog.ArcherId && _texArcherArrow != null;
        if (!useCrispArrow && _texBasicProj == null) return;

        Vector3 muzzlePos = Player.GetWeaponMuzzleWorldPosition();
        float yaw = Mathf.Atan2(-forward.Z, forward.X);

        var root = new Node3D();
        Sprite3D spr;
        if (useCrispArrow)
        {
            // Sleek non-blooming 48x12 pixel-art arrow (silver-jade tip, thin dark-outlined wood shaft, fletching, subtle wind tail)
            spr = new Sprite3D
            {
                Texture = _texArcherArrow,
                Hframes = 1,
                Vframes = 1,
                Frame = 0,
                PixelSize = 0.0195f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                Shaded = false,
                DoubleSided = true,
                AlphaCut = SpriteBase3D.AlphaCutMode.Disabled,
                Modulate = new Color(1.04f, 1.06f, 1.04f, 1.0f),
                RotationDegrees = new Vector3(-24.0f, 0.0f, 0.0f),
            };
        }
        else
        {
            bool isFireball = cls.Id == CharacterClassCatalog.FireElementalistId;
            bool isPriestBolt = cls.Id == CharacterClassCatalog.PriestId;
            spr = new Sprite3D
            {
                Texture = _texBasicProj,
                Hframes = 4,
                Vframes = 3,
                FrameCoords = new Vector2I(0, cls.BasicProjectileRow),
                PixelSize = isFireball ? 0.023f : (isPriestBolt ? 0.022f : 0.022f),
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                Shaded = false,
                DoubleSided = true,
                AlphaCut = SpriteBase3D.AlphaCutMode.Disabled,
                Modulate = isFireball
                    ? new Color(1.16f, 1.10f, 1.04f, 1.0f)
                    : (isPriestBolt
                        ? new Color(1.16f, 1.22f, 1.28f, 1.0f)
                        : new Color(1.32f, 1.32f, 1.32f, 1.0f)),
                RotationDegrees = new Vector3(-28.0f, 0.0f, 0.0f),
            };
        }
        root.AddChild(spr);

        bool isFireElem = cls.Id == CharacterClassCatalog.FireElementalistId;
        bool isPriest = cls.Id == CharacterClassCatalog.PriestId;
        var light = new OmniLight3D
        {
            LightColor = cls.AccentColor,
            LightEnergy = useCrispArrow ? 0.45f : ((isFireElem || isPriest) ? 1.35f : 1.9f),
            OmniRange = useCrispArrow ? 1.5f : ((isFireElem || isPriest) ? 2.4f : 2.8f),
            ShadowEnabled = false,
        };
        root.AddChild(light);

        GetVfxContainer().AddChild(root);
        root.GlobalPosition = muzzlePos;
        root.Rotation = new Vector3(0.0f, yaw, 0.0f);

        SpawnHitSparkFlipbook(muzzlePos, cls.AccentColor, pixelSize: useCrispArrow ? 0.011f : 0.014f);

        float speed = cls.Id == CharacterClassCatalog.ArcherId ? 13.0f : (isPriest ? 11.4f : (isFireElem ? 11.2f : 10.2f));
        _projectiles.Add(new ActiveProjectile
        {
            Root = root,
            Sprite = spr,
            Velocity = forward * speed,
            LifeRemaining = 0.78f,
            Damage = damage,
            HitRadius = 0.34f,
            Piercing = false,
            HitstopSeconds = hitstopSec,
            ShakeIntensity = 0.055f,
            AccentColor = cls.AccentColor,
            FixedRow = useCrispArrow ? -1 : cls.BasicProjectileRow,
        });
    }

    public bool TryCast(SkillSlot slot)
    {
        if (Player == null || Loadout == null)
        {
            return false;
        }

        CompiledSkillSpec? spec = Loadout.GetBySlot(slot);
        if (spec == null || !spec.IsUnlocked)
        {
            return false;
        }

        if (GetRemainingCooldown(slot) > 0.001f)
        {
            return false;
        }

        _cooldownRemaining[slot] = spec.Cooldown;

        switch (slot)
        {
            case SkillSlot.ActiveQ:
                EmitSkillCastSync("q", Player.CurrentClass.Id, Player.GlobalPosition, GetFlatForward(), Player.IsFacingRight, (int)spec.BehaviorFlags, spec.Radius, spec.ProjectileCount, spec.MoveDistance, spec.Duration);
                ExecuteWhirlwind(spec);
                break;
            case SkillSlot.ActiveE:
                EmitSkillCastSync("e", Player.CurrentClass.Id, Player.GlobalPosition, GetFlatForward(), Player.IsFacingRight, (int)spec.BehaviorFlags, spec.Radius, spec.ProjectileCount, spec.MoveDistance, spec.Duration);
                ExecuteDash(spec);
                break;
            case SkillSlot.ActiveR:
                EmitSkillCastSync("r", Player.CurrentClass.Id, Player.GlobalPosition, GetFlatForward(), Player.IsFacingRight, (int)spec.BehaviorFlags, spec.Radius, spec.ProjectileCount, spec.MoveDistance, spec.Duration);
                ExecuteAegisGuard(spec);
                break;
        }

        SkillCast?.Invoke(slot, spec);
        return true;
    }

    private void ExecuteWhirlwind(CompiledSkillSpec spec)
    {
        if (Player == null) return;

        // Bridge: Cyclone Dash
        if ((spec.BehaviorFlags & SkillBehaviorFlags.CycloneDash) != 0 && spec.MoveDistance > 0.0f)
        {
            Color trailTint = (spec.BehaviorFlags & SkillBehaviorFlags.CrimsonVortex) != 0
                ? new Color(1.0f, 0.32f, 0.20f, 1.0f)
                : Player.CurrentClass.AccentColor;
            Player.StartDashOverride(Player.FacingDirection, spec.MoveDistance, 0.24f);
            SpawnSteppedSilhouetteAfterimages(trailTint);
        }

        // FullSheetAnims: drive multi-hit Q / Crescent wave directly from OnAnimHitFrame!
        if (Player.HasFullSheetAnimWithHitFrames(CharacterAnimKeys.SkillQ))
        {
            _pendingSkillQSpec = spec;
            _pendingSkillQHitIndex = 0;
            Player.PlayFullSheetAction(CharacterAnimKeys.SkillQ);
            Player.TriggerFlash(Player.CurrentClass.AccentColor, 0.055f);
            return;
        }

        // PartRig / LegacySheet fallback: existing 0.08s windup timing preserved!
        if ((spec.BehaviorFlags & SkillBehaviorFlags.CrescentProjectile) != 0)
        {
            Player.PlaySkillSlashPose(0.36f, slashCount: 1);
            Tween windup = CreateTween();
            windup.TweenInterval(SkillWindupDelay);
            windup.TweenCallback(Callable.From(() => FireCrescentProjectiles(spec)));
            return;
        }

        bool isCrimson = (spec.BehaviorFlags & SkillBehaviorFlags.CrimsonVortex) != 0;
        int hits = Math.Max(1, spec.HitCount);
        float interval = isCrimson ? 0.11f : 0.14f;

        Player.PlaySkillSlashPose(isCrimson ? 0.62f : 0.48f, slashCount: isCrimson ? 3 : 2);

        Tween seq = CreateTween();
        seq.TweenInterval(SkillWindupDelay);
        for (int i = 0; i < hits; i++)
        {
            int hitIdx = i;
            seq.TweenCallback(Callable.From(() => ExecuteSkillQSingleHitFrame(spec, hitIdx)));
            if (i < hits - 1)
            {
                seq.TweenInterval(interval);
            }
        }
    }

    private void ExecuteSkillQSingleHitFrame(CompiledSkillSpec spec, int hitIdx)
    {
        if (Player == null) return;

        if ((spec.BehaviorFlags & SkillBehaviorFlags.CrescentProjectile) != 0)
        {
            if (hitIdx == 0)
            {
                FireCrescentProjectiles(spec);
            }
            return;
        }

        bool isCrimson = (spec.BehaviorFlags & SkillBehaviorFlags.CrimsonVortex) != 0;
        int dmgPerHit = Mathf.RoundToInt(BaseAttackPower * spec.DamageMultiplier);

        // Archer dedicated ranged Q: synchronized 3-arrow fan volley on each skill_q hitFrame ([2, 4, 6])
        if (Player.CurrentClass.Id == CharacterClassCatalog.ArcherId)
        {
            FireArcherVolleyArrows(spec, hitIdx, dmgPerHit, isCrimson);
            return;
        }

        // Fire Elementalist dedicated ranged Q ([Q] 화염 폭풍): synchronized Firestorm eruption on skill_q hitFrames ([2, 4, 6])
        if (Player.CurrentClass.Id == CharacterClassCatalog.FireElementalistId)
        {
            FireElementalistFirestormWave(spec, hitIdx, dmgPerHit, isCrimson);
            return;
        }

        // Priest dedicated ranged Q ([Q] 성광 심판): synchronized 3-wave Holy Judgment pillars + rune circle + CC stagger on skill_q hitFrames ([2, 4, 6])
        if (Player.CurrentClass.Id == CharacterClassCatalog.PriestId)
        {
            FirePriestHolyJudgmentWave(spec, hitIdx, dmgPerHit, isCrimson);
            return;
        }

        Color accentCol = isCrimson
            ? new Color(1.0f, 0.44f, 0.18f, 1.0f)
            : (Player.CurrentClass.Id == CharacterClassCatalog.FlameRogueId
                ? new Color(1.0f, 0.50f, 0.78f, 1.0f)
                : new Color(1.0f, 0.90f, 0.56f, 1.0f));

        Vector3 forward = GetFlatForward();
        Vector3 origin = Player.GlobalPosition;
        Vector3 vfxOrigin = origin + forward * 0.22f;
        if (isCrimson)
        {
            SpawnCrimsonVortexFlipbook(vfxOrigin, spec.Radius, hitIdx);
        }
        else
        {
            SpawnSlashArcFlipbook(vfxOrigin, spec.Radius, accentCol, hitIdx, heightY: 0.46f + (hitIdx % 2) * 0.10f);
        }

        int hitCount = ApplyAoEDamage(origin, spec.Radius, dmgPerHit, accentCol, isStagger: false, triggerHitstop: hitIdx == 0);
        if (isCrimson && hitCount > 0 && spec.HealPerHit > 0)
        {
            SpawnPlayerHealPopup(spec.HealPerHit * hitCount);
        }
    }

    private void FireArcherVolleyArrows(CompiledSkillSpec spec, int hitIdx, int dmgPerHit, bool isCrimson)
    {
        if (Player == null) return;
        bool useCrispArrow = _texArcherArrow != null;
        if (!useCrispArrow && _texBasicProj == null) return;

        CharacterClassData cls = Player.CurrentClass;
        Vector3 forward = GetFlatForward();
        Vector3 muzzlePos = Player.GetWeaponMuzzleWorldPosition();
        Color tint = isCrimson
            ? new Color(1.0f, 0.44f, 0.22f, 1.0f)
            : new Color(0.62f, 0.98f, 0.72f, 1.0f);

        SpawnHitSparkFlipbook(muzzlePos, tint, pixelSize: 0.013f);

        int arrowCount = Math.Max(3, spec.ProjectileCount + 2);
        float fanStepDeg = hitIdx == 1 ? 11.5f : 15.0f;
        float startDeg = -(arrowCount - 1) * fanStepDeg * 0.5f;
        float speed = 13.6f;

        for (int i = 0; i < arrowCount; i++)
        {
            float angleRad = Mathf.DegToRad(startDeg + i * fanStepDeg);
            Vector3 dir = forward.Rotated(Vector3.Up, angleRad).Normalized();
            float yaw = Mathf.Atan2(-dir.Z, dir.X);

            var root = new Node3D();
            Sprite3D spr = useCrispArrow
                ? new Sprite3D
                {
                    Texture = _texArcherArrow,
                    Hframes = 1,
                    Vframes = 1,
                    Frame = 0,
                    PixelSize = 0.0195f,
                    TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                    Shaded = false,
                    DoubleSided = true,
                    AlphaCut = SpriteBase3D.AlphaCutMode.Disabled,
                    Modulate = isCrimson
                        ? new Color(1.12f, 0.72f, 0.56f, 1.0f)
                        : new Color(1.04f, 1.08f, 1.04f, 1.0f),
                    RotationDegrees = new Vector3(-24.0f, 0.0f, 0.0f),
                }
                : new Sprite3D
                {
                    Texture = _texBasicProj,
                    Hframes = 4,
                    Vframes = 3,
                    FrameCoords = new Vector2I(0, cls.BasicProjectileRow),
                    PixelSize = 0.018f,
                    TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                    Shaded = false,
                    DoubleSided = true,
                    AlphaCut = SpriteBase3D.AlphaCutMode.Disabled,
                    Modulate = isCrimson
                        ? new Color(1.18f, 0.76f, 0.58f, 1.0f)
                        : new Color(1.04f, 1.12f, 1.06f, 1.0f),
                    RotationDegrees = new Vector3(-26.0f, 0.0f, 0.0f),
                };
            root.AddChild(spr);

            // Subtle non-blooming light on center arrow only so 3 fanned arrows never fuse into a green rod!
            if (i == arrowCount / 2)
            {
                var light = new OmniLight3D
                {
                    LightColor = tint,
                    LightEnergy = 0.52f,
                    OmniRange = 1.65f,
                    ShadowEnabled = false,
                };
                root.AddChild(light);
            }

            GetVfxContainer().AddChild(root);
            // Tiny longitudinal stagger (0.00 / 0.16 / 0.32m) so 3 fanned arrows visually read as sleek separate shafts
            // and trigger cleanly staggered popup slots on single-target multi-hits!
            float leadOffset = 0.12f + i * 0.14f;
            root.GlobalPosition = muzzlePos + dir * leadOffset;
            root.Rotation = new Vector3(0.0f, yaw, 0.0f);

            _projectiles.Add(new ActiveProjectile
            {
                Root = root,
                Sprite = spr,
                Velocity = dir * speed,
                LifeRemaining = 0.72f,
                Damage = dmgPerHit,
                HitRadius = 0.36f,
                Piercing = true,
                HitstopSeconds = hitIdx == 0 && i == arrowCount / 2 ? 0.032f : 0.0f,
                ShakeIntensity = hitIdx == 0 && i == arrowCount / 2 ? 0.05f : 0.025f,
                AccentColor = tint,
                FixedRow = useCrispArrow ? -1 : cls.BasicProjectileRow,
                HealPerHit = isCrimson ? spec.HealPerHit : 0,
            });
        }
    }

    private void FireElementalistFirestormWave(CompiledSkillSpec spec, int hitIdx, int dmgPerHit, bool isCrimson)
    {
        if (Player == null) return;

        Vector3 forward = GetFlatForward();
        Vector3 right = new Vector3(-forward.Z, 0.0f, forward.X).Normalized();
        Vector3 origin = Player.GlobalPosition;
        Vector3 blastCenter = origin + forward * 2.35f;

        // Soft-lock Firestorm epicenter onto the closest forward target within ranged reach (0.8m..3.8m)
        float bestDist = float.MaxValue;
        Vector2 fFlat = new Vector2(forward.X, forward.Z).Normalized();
        foreach (Node node in GetTree().GetNodesInGroup(SkillTargetDummy.TargetGroup))
        {
            if (node is not IDamageableTarget target) continue;
            Vector3 tPos = target.GetTargetWorldPosition();
            Vector2 dFlat = new Vector2(tPos.X - origin.X, tPos.Z - origin.Z);
            float dist = dFlat.Length();
            if (dist < 0.65f || dist > 3.85f) continue;
            if (dFlat.Normalized().Dot(fFlat) >= 0.35f && dist < bestDist)
            {
                bestDist = dist;
                blastCenter = new Vector3(tPos.X, origin.Y, tPos.Z);
            }
        }

        Color fireAccent = isCrimson
            ? new Color(1.0f, 0.38f, 0.18f, 1.0f)
            : new Color(1.0f, 0.56f, 0.20f, 1.0f);
        float aoeRadius = MathF.Max(1.85f, spec.Radius);

        // Clean additive pixelfx + crisp pixel vortex layering (ZERO dark twilight fringes!)
        if (hitIdx == 0)
        {
            // Grimoire muzzle cast spark
            SpawnHitSparkFlipbook(Player.GetWeaponMuzzleWorldPosition(), fireAccent, pixelSize: 0.012f);

            // Fiery additive summoning rune circle flat on ground under the Firestorm epicenter
            PixelfxLibrary.SpawnOneShot(
                GetVfxContainer(),
                "env",
                "portal_rune_circle",
                blastCenter + new Vector3(0.0f, 0.06f, 0.0f),
                pixelSize: 0.021f,
                tint: new Color(1.0f, 0.54f, 0.18f, 0.86f),
                billboard: false,
                rotationDegrees: new Vector3(-90.0f, 0.0f, 0.0f),
                fadeOut: true);

            // Centerpiece spinning pixel fire tornado (additive BlendMode.Add -> zero dark edges!)
            PixelfxLibrary.SpawnOneShot(
                GetVfxContainer(),
                "combat",
                "firestorm_tornado",
                blastCenter + new Vector3(0.0f, 0.96f, 0.0f),
                pixelSize: 0.0145f,
                tint: new Color(1.0f, 0.92f, 0.78f, 0.96f),
                billboard: true,
                fadeOut: true);

            SpawnCrimsonVortexFlipbook(blastCenter, aoeRadius * 0.88f, hitIdx);
            SpawnEphemeralLight(blastCenter + new Vector3(0.0f, 0.90f, 0.0f), fireAccent, 2.4f, 4.2f, 0.65f);
        }
        else if (hitIdx == 1)
        {
            // Twin flanking additive flame pillars erupting left & right of the Firestorm core
            PixelfxLibrary.SpawnOneShot(
                GetVfxContainer(),
                "combat",
                "flame_pillar",
                blastCenter - right * 0.72f + new Vector3(0.0f, 0.88f, 0.0f),
                pixelSize: 0.0085f,
                tint: new Color(1.0f, 0.88f, 0.72f, 0.94f),
                billboard: true,
                fadeOut: true);
            PixelfxLibrary.SpawnOneShot(
                GetVfxContainer(),
                "combat",
                "flame_pillar",
                blastCenter + right * 0.72f + new Vector3(0.0f, 0.88f, 0.0f),
                pixelSize: 0.0085f,
                tint: new Color(1.0f, 0.88f, 0.72f, 0.94f),
                billboard: true,
                flipH: true,
                fadeOut: true);

            SpawnCrimsonVortexFlipbook(blastCenter, aoeRadius * 0.95f, hitIdx);
            SpawnEphemeralLight(blastCenter + new Vector3(0.0f, 0.95f, 0.0f), fireAccent, 2.2f, 4.2f, 0.55f);
        }
        else
        {
            // Climax central flame pillar + additive crimson-gold shockwave ring!
            PixelfxLibrary.SpawnOneShot(
                GetVfxContainer(),
                "combat",
                "flame_pillar",
                blastCenter + new Vector3(0.0f, 1.02f, 0.0f),
                pixelSize: 0.0102f,
                tint: new Color(1.0f, 0.94f, 0.80f, 0.98f),
                billboard: true,
                fadeOut: true);
            PixelfxLibrary.SpawnOneShot(
                GetVfxContainer(),
                "combat",
                "spin_slash_crimson",
                blastCenter + new Vector3(0.0f, 0.44f, 0.0f),
                pixelSize: 0.0155f,
                tint: new Color(1.0f, 0.74f, 0.34f, 0.92f),
                billboard: false,
                rotationDegrees: new Vector3(-62.0f, 0.0f, 0.0f),
                fadeOut: true);

            SpawnCrimsonVortexFlipbook(blastCenter, aoeRadius, hitIdx);
            SpawnEphemeralLight(blastCenter + new Vector3(0.0f, 1.05f, 0.0f), fireAccent, 2.8f, 4.6f, 0.55f);
        }

        int hitCount = ApplyAoEDamage(blastCenter, aoeRadius, dmgPerHit, fireAccent, isStagger: hitIdx == 2, triggerHitstop: hitIdx == 0);
        if (isCrimson && hitCount > 0 && spec.HealPerHit > 0)
        {
            SpawnPlayerHealPopup(spec.HealPerHit * hitCount);
        }
    }

    private void FirePriestHolyJudgmentWave(CompiledSkillSpec spec, int hitIdx, int dmgPerHit, bool isCrimson)
    {
        if (Player == null) return;

        Vector3 forward = GetFlatForward();
        Vector3 right = new Vector3(-forward.Z, 0.0f, forward.X).Normalized();
        Vector3 origin = Player.GlobalPosition;
        Vector3 blastCenter = origin + forward * 2.35f;

        // Soft-lock Holy Judgment epicenter onto the closest forward target within ranged reach (0.65m..3.95m)
        float bestDist = float.MaxValue;
        Vector2 fFlat = new Vector2(forward.X, forward.Z).Normalized();
        foreach (Node node in GetTree().GetNodesInGroup(SkillTargetDummy.TargetGroup))
        {
            if (node is not IDamageableTarget target) continue;
            Vector3 tPos = target.GetTargetWorldPosition();
            Vector2 dFlat = new Vector2(tPos.X - origin.X, tPos.Z - origin.Z);
            float dist = dFlat.Length();
            if (dist < 0.65f || dist > 3.95f) continue;
            if (dFlat.Normalized().Dot(fFlat) >= 0.35f && dist < bestDist)
            {
                bestDist = dist;
                blastCenter = new Vector3(tPos.X, origin.Y, tPos.Z);
            }
        }

        Color holyAccent = isCrimson
            ? new Color(1.0f, 0.72f, 0.42f, 1.0f)
            : new Color(0.68f, 0.90f, 1.0f, 1.0f);
        float aoeRadius = MathF.Max(1.90f, spec.Radius);

        // Clean additive pixelfx Holy Judgment layering (BlendMode.Add -> zero dark twilight edges or smoke!)
        if (hitIdx == 0)
        {
            // Golden staff-tip cast spark
            SpawnHitSparkFlipbook(Player.GetWeaponMuzzleWorldPosition(), holyAccent, pixelSize: 0.012f);

            // Radiant sky-gold sacred rune circle flat on ground under the Holy Judgment mark
            PixelfxLibrary.SpawnOneShot(
                GetVfxContainer(),
                "env",
                "portal_rune_circle",
                blastCenter + new Vector3(0.0f, 0.06f, 0.0f),
                pixelSize: 0.022f,
                tint: new Color(0.74f, 0.92f, 1.0f, 0.90f),
                billboard: false,
                rotationDegrees: new Vector3(-90.0f, 0.0f, 0.0f),
                fadeOut: true);

            // Descending heavenly pixel holy pillar (shafts + sun iris + floor sigil + drifting white feathers!)
            PixelfxLibrary.SpawnOneShot(
                GetVfxContainer(),
                "combat",
                "holy_judgment_pillar",
                blastCenter + new Vector3(0.0f, 1.30f, 0.0f),
                pixelSize: 0.0125f,
                tint: new Color(0.96f, 0.98f, 1.0f, 0.98f),
                billboard: true,
                fadeOut: true);

            SpawnEphemeralLight(blastCenter + new Vector3(0.0f, 1.05f, 0.0f), holyAccent, 2.3f, 4.2f, 0.65f);
        }
        else if (hitIdx == 1)
        {
            // Twin flanking descending heavenly pillars + sacred seal shimmer at center
            PixelfxLibrary.SpawnOneShot(
                GetVfxContainer(),
                "combat",
                "holy_judgment_pillar",
                blastCenter - right * 0.78f + new Vector3(0.0f, 1.20f, 0.0f),
                pixelSize: 0.0102f,
                tint: new Color(0.92f, 0.96f, 1.0f, 0.94f),
                billboard: true,
                fadeOut: true);
            PixelfxLibrary.SpawnOneShot(
                GetVfxContainer(),
                "combat",
                "holy_judgment_pillar",
                blastCenter + right * 0.78f + new Vector3(0.0f, 1.20f, 0.0f),
                pixelSize: 0.0102f,
                tint: new Color(0.92f, 0.96f, 1.0f, 0.94f),
                billboard: true,
                flipH: true,
                fadeOut: true);
            PixelfxLibrary.SpawnOneShot(
                GetVfxContainer(),
                "combat",
                "divine_shield",
                blastCenter + new Vector3(0.0f, 0.58f, 0.0f),
                pixelSize: 0.016f,
                tint: new Color(0.84f, 0.94f, 1.0f, 0.86f),
                billboard: true,
                fadeOut: true);

            SpawnEphemeralLight(blastCenter + new Vector3(0.0f, 1.05f, 0.0f), holyAccent, 2.1f, 4.2f, 0.55f);
        }
        else
        {
            // Wave 3 Climax: grand central Holy Judgment pillar + radiant sunburst + celestial shockwave ring + Visual CC Stagger!
            PixelfxLibrary.SpawnOneShot(
                GetVfxContainer(),
                "combat",
                "holy_judgment_pillar",
                blastCenter + new Vector3(0.0f, 1.42f, 0.0f),
                pixelSize: 0.0138f,
                tint: new Color(1.0f, 0.98f, 0.92f, 1.0f),
                billboard: true,
                fadeOut: true);
            PixelfxLibrary.SpawnOneShot(
                GetVfxContainer(),
                "combat",
                "holy_sunburst",
                blastCenter + new Vector3(0.0f, 0.72f, 0.0f),
                pixelSize: 0.0135f,
                tint: new Color(1.0f, 0.96f, 0.88f, 0.94f),
                billboard: true,
                fadeOut: true);
            PixelfxLibrary.SpawnOneShot(
                GetVfxContainer(),
                "combat",
                "spin_slash_gold",
                blastCenter + new Vector3(0.0f, 0.34f, 0.0f),
                pixelSize: 0.0155f,
                tint: new Color(0.84f, 0.95f, 1.0f, 0.90f),
                billboard: false,
                rotationDegrees: new Vector3(-66.0f, 0.0f, 0.0f),
                fadeOut: true);

            SpawnEphemeralLight(blastCenter + new Vector3(0.0f, 1.15f, 0.0f), new Color(1.0f, 0.95f, 0.76f, 1.0f), 2.6f, 4.6f, 0.55f);
        }

        int hitCount = ApplyAoEDamage(blastCenter, aoeRadius, dmgPerHit, holyAccent, isStagger: hitIdx == 2, triggerHitstop: hitIdx == 0);
        if (isCrimson && hitCount > 0 && spec.HealPerHit > 0)
        {
            SpawnPlayerHealPopup(spec.HealPerHit * hitCount);
        }
    }

    private void FireCrescentProjectiles(CompiledSkillSpec spec)
    {
        if (Player == null || _texCrescentWave == null) return;

        int count = Math.Max(1, spec.ProjectileCount);
        int damage = Mathf.RoundToInt(BaseAttackPower * spec.DamageMultiplier);
        Vector3 forward = GetFlatForward();

        float fanStepDeg = count == 2 ? 22.0f : 20.0f;
        float startDeg = -(count - 1) * fanStepDeg * 0.5f;

        Vector3 spawnOrigin = Player.GetWeaponMuzzleWorldPosition();
        Color violetLightCol = new Color(0.76f, 0.38f, 1.0f, 1.0f);

        SpawnSlashArcFlipbook(Player.GlobalPosition + forward * 0.35f, 1.30f, new Color(0.84f, 0.56f, 1.0f, 1.0f), 0, heightY: 0.48f);

        for (int i = 0; i < count; i++)
        {
            float angleRad = Mathf.DegToRad(startDeg + i * fanStepDeg);
            Vector3 dir = forward.Rotated(Vector3.Up, angleRad).Normalized();

            var root = new Node3D();
            var spr = new Sprite3D
            {
                Texture = _texCrescentWave,
                Hframes = 4,
                Vframes = 1,
                Frame = 0,
                PixelSize = 0.022f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                Shaded = false,
                DoubleSided = true,
                AlphaCut = SpriteBase3D.AlphaCutMode.Disabled,
                Modulate = new Color(1.30f, 1.24f, 1.38f, 1.0f),
                RotationDegrees = new Vector3(-56.0f, 0.0f, 0.0f),
            };
            root.AddChild(spr);

            var light = new OmniLight3D
            {
                LightColor = violetLightCol,
                LightEnergy = 2.4f,
                OmniRange = 3.6f,
                ShadowEnabled = false,
            };
            root.AddChild(light);

            GetVfxContainer().AddChild(root);
            root.GlobalPosition = spawnOrigin + dir * 0.25f;
            float yaw = Mathf.Atan2(-dir.Z, dir.X);
            root.Rotation = new Vector3(0.0f, yaw, 0.0f);

            _projectiles.Add(new ActiveProjectile
            {
                Root = root,
                Sprite = spr,
                Velocity = dir * 10.5f,
                LifeRemaining = 0.72f,
                Damage = damage,
                HitRadius = 0.36f,
                Piercing = true,
                HitstopSeconds = 0.045f,
                ShakeIntensity = 0.08f,
                AccentColor = new Color(0.92f, 0.62f, 1.0f, 1.0f),
                FixedRow = -1,
            });
        }
    }

    private void ExecuteDash(CompiledSkillSpec spec)
    {
        if (Player == null) return;

        Vector3 dir = Player.FacingDirection;
        // Compact, semi-transparent pixelfx foot puff (0.415x = 58.5% shrunk, alpha 0.50 -> smooth fade) matching 128x128 texel density!
        PixelfxLibrary.SpawnOneShot(
            GetVfxContainer(),
            "combat",
            "dash_burst",
            Player.GlobalPosition + new Vector3(0.0f, 0.16f, 0.0f) - dir.Normalized() * 0.20f,
            pixelSize: 0.0056f,
            tint: new Color(0.95f, 0.96f, 1.0f, 0.50f),
            billboard: true,
            fadeOut: true);
        Player.StartDashOverride(dir, spec.MoveDistance, 0.28f);
        SpawnSteppedSilhouetteAfterimages(Player.CurrentClass.AccentColor);
    }

    private void ExecuteAegisGuard(CompiledSkillSpec spec)
    {
        if (Player == null) return;

        // FullSheetAnims: drive Aegis Guard impact directly from skill_r hitFrames!
        if (Player.HasFullSheetAnimWithHitFrames(CharacterAnimKeys.SkillR))
        {
            _pendingSkillRSpec = spec;
            _pendingSkillRFired = false;
            Player.PlayFullSheetAction(CharacterAnimKeys.SkillR);
            return;
        }

        // PartRig / LegacySheet fallback: existing 0.08s windup sync preserved!
        Player.PlayGuardPose(Mathf.Min(0.85f, spec.Duration));
        Tween windup = CreateTween();
        windup.TweenInterval(SkillWindupDelay);
        windup.TweenCallback(Callable.From(() => ExecuteAegisImpact(spec)));
    }

    private void ExecuteAegisImpact(CompiledSkillSpec spec)
    {
        if (Player == null) return;

        int mainDamage = Mathf.RoundToInt(BaseAttackPower * spec.DamageMultiplier);
        Color goldCol = new Color(1.0f, 0.86f, 0.38f, 1.0f);
        Vector3 origin = Player.GlobalPosition;

        SpawnAegisPixelBarrierVfx(spec.Radius, spec.Duration, goldCol);
        ApplyAoEDamage(origin, spec.Radius, mainDamage, goldCol, isStagger: true, triggerHitstop: true);

        if ((spec.BehaviorFlags & SkillBehaviorFlags.ThornsBurst) != 0 && spec.BonusBurstMultiplier > 0.0f)
        {
            int burstDmg = Mathf.RoundToInt(BaseAttackPower * spec.BonusBurstMultiplier);
            Tween burstTw = CreateTween();
            burstTw.TweenInterval(0.16f);
            burstTw.TweenCallback(Callable.From(() =>
            {
                if (Player == null) return;
                Vector3 pos = Player.GlobalPosition;
                SpawnAegisGroundRing(pos, spec.Radius * 1.18f, 0.48f, new Color(1.45f, 1.38f, 0.95f, 1.0f), attachToPlayer: false);
                ApplyAoEDamage(pos, spec.Radius * 1.18f, burstDmg, new Color(1.0f, 0.95f, 0.65f, 1.0f), isStagger: false, triggerHitstop: false);
            }));
        }

        if ((spec.BehaviorFlags & SkillBehaviorFlags.CounterSlash) != 0)
        {
            CompiledSkillSpec? specQ = Loadout?.ActiveQ;
            float counterMult = MathF.Max(1.35f, (specQ?.DamageMultiplier ?? 1.0f) * 1.25f);
            float counterRadius = MathF.Max(spec.Radius, specQ?.Radius ?? 2.0f);
            int counterDmg = Mathf.RoundToInt(BaseAttackPower * counterMult);

            Tween chainTw = CreateTween();
            chainTw.TweenInterval(0.24f);
            chainTw.TweenCallback(Callable.From(() =>
            {
                if (Player == null) return;
                Player.PlaySkillSlashPose(0.32f, slashCount: 1);
            }));
            chainTw.TweenInterval(SkillWindupDelay);
            chainTw.TweenCallback(Callable.From(() =>
            {
                if (Player == null) return;
                Vector3 pos = Player.GlobalPosition;
                SpawnSlashArcFlipbook(pos + GetFlatForward() * 0.25f, counterRadius, new Color(1.40f, 1.18f, 0.50f, 1.0f), 0, heightY: 0.48f);
                ApplyAoEDamage(pos, counterRadius, counterDmg, new Color(1.0f, 0.90f, 0.42f, 1.0f), isStagger: false, triggerHitstop: true);
            }));
        }
    }

    private void UpdateProjectiles(float dt)
    {
        if (_projectiles.Count == 0)
        {
            return;
        }

        Godot.Collections.Array<Node> targets = GetTree().GetNodesInGroup(SkillTargetDummy.TargetGroup);
        const float projFps = 13.0f;
        const float frameStep = 1.0f / projFps;

        for (int i = _projectiles.Count - 1; i >= 0; i--)
        {
            ActiveProjectile proj = _projectiles[i];
            proj.LifeRemaining -= dt;
            if (proj.LifeRemaining <= 0.0f || !IsInstanceValid(proj.Root))
            {
                if (IsInstanceValid(proj.Root))
                {
                    proj.Root.QueueFree();
                }
                _projectiles.RemoveAt(i);
                continue;
            }

            proj.Root.GlobalPosition += proj.Velocity * dt;
            if (proj.Sprite.Hframes > 1)
            {
                proj.FrameTimer += dt;
                if (proj.FrameTimer >= frameStep)
                {
                    proj.FrameTimer -= frameStep;
                    if (proj.FixedRow >= 0)
                    {
                        int nextCol = (proj.Sprite.FrameCoords.X + 1) % proj.Sprite.Hframes;
                        proj.Sprite.FrameCoords = new Vector2I(nextCol, proj.FixedRow);
                    }
                    else
                    {
                        proj.Sprite.Frame = (proj.Sprite.Frame + 1) % proj.Sprite.Hframes;
                    }
                }
            }

            Vector3 pPos = proj.Root.GlobalPosition;
            bool hitAnyThisFrame = false;
            bool shouldDestroy = false;

            if (!proj.IsVisualOnly)
            {
                foreach (Node node in targets)
                {
                    if (node is not IDamageableTarget target) continue;
                    ulong id = target.GetTargetInstanceId();
                    if (proj.HitTargetIds.Contains(id)) continue;

                    Vector3 targetPos = target.GetTargetWorldPosition();
                    Vector2 dFlat = new Vector2(targetPos.X - pPos.X, targetPos.Z - pPos.Z);
                    if (dFlat.Length() <= proj.HitRadius + 0.42f)
                    {
                        proj.HitTargetIds.Add(id);
                        DispatchTargetHit(target, proj.Damage, pPos, proj.AccentColor, isStagger: false);
                        SpawnHitSparkFlipbook(targetPos + new Vector3(0.0f, 0.72f, 0.0f), proj.AccentColor);
                        if (proj.HealPerHit > 0)
                        {
                            SpawnPlayerHealPopup(proj.HealPerHit);
                        }
                        hitAnyThisFrame = true;
                        if (!proj.Piercing)
                        {
                            shouldDestroy = true;
                            break;
                        }
                    }
                }
            }

            if (hitAnyThisFrame)
            {
                TriggerImpactJuice(proj.HitstopSeconds, proj.ShakeIntensity);
            }

            if (shouldDestroy)
            {
                if (IsInstanceValid(proj.Root))
                {
                    proj.Root.QueueFree();
                }
                _projectiles.RemoveAt(i);
            }
        }
    }

    private void UpdateFlipbooks(float dt)
    {
        for (int i = _flipbooks.Count - 1; i >= 0; i--)
        {
            ActiveFlipbook fb = _flipbooks[i];
            if (!IsInstanceValid(fb.Root) || !IsInstanceValid(fb.Sprite))
            {
                _flipbooks.RemoveAt(i);
                continue;
            }

            fb.Elapsed += dt;
            if (fb.Elapsed >= fb.TotalDuration)
            {
                fb.Root.QueueFree();
                _flipbooks.RemoveAt(i);
                continue;
            }

            if (fb.Light != null)
            {
                float remainRatio = 1.0f - (fb.Elapsed / fb.TotalDuration);
                fb.Light.LightEnergy = fb.InitialLightEnergy * remainRatio;
            }

            float step = 1.0f / Mathf.Max(1.0f, fb.Fps);
            fb.FrameTimer += dt;
            if (fb.FrameTimer >= step)
            {
                int inc = (int)(fb.FrameTimer / step);
                fb.FrameTimer -= inc * step;
                if (fb.Loop)
                {
                    fb.CurrentFrame = (fb.CurrentFrame + inc) % fb.TotalFrames;
                }
                else
                {
                    fb.CurrentFrame = Mathf.Min(fb.TotalFrames - 1, fb.CurrentFrame + inc);
                }
                fb.Sprite.Frame = fb.CurrentFrame;
            }
        }
    }

    private int ApplyMeleeForwardDamage(Vector3 origin, Vector3 forward, float reach, int damage, Color accentColor)
    {
        int hits = 0;
        Vector2 fFlat = new Vector2(forward.X, forward.Z).Normalized();
        Godot.Collections.Array<Node> targets = GetTree().GetNodesInGroup(SkillTargetDummy.TargetGroup);
        foreach (Node node in targets)
        {
            if (node is not IDamageableTarget target) continue;
            Vector3 targetPos = target.GetTargetWorldPosition();
            Vector2 delta = new Vector2(targetPos.X - origin.X, targetPos.Z - origin.Z);
            float dist = delta.Length();
            if (dist > reach + 0.42f) continue;

            float forwardDot = dist > 0.05f ? delta.Normalized().Dot(fFlat) : 1.0f;
            if (dist <= 0.85f || forwardDot >= 0.15f)
            {
                DispatchTargetHit(target, damage, origin, accentColor, isStagger: false);
                SpawnHitSparkFlipbook(targetPos + new Vector3(0.0f, 0.72f, 0.0f), accentColor);
                hits++;
            }
        }
        return hits;
    }

    private int ApplyAoEDamage(Vector3 origin, float radius, int damage, Color accentColor, bool isStagger, bool triggerHitstop)
    {
        int hits = 0;
        Godot.Collections.Array<Node> targets = GetTree().GetNodesInGroup(SkillTargetDummy.TargetGroup);
        foreach (Node node in targets)
        {
            if (node is not IDamageableTarget target) continue;
            Vector3 targetPos = target.GetTargetWorldPosition();
            Vector2 dFlat = new Vector2(targetPos.X - origin.X, targetPos.Z - origin.Z);
            if (dFlat.Length() <= radius + 0.44f)
            {
                DispatchTargetHit(target, damage, origin, accentColor, isStagger);
                SpawnHitSparkFlipbook(targetPos + new Vector3(0.0f, 0.72f, 0.0f), accentColor);
                hits++;
            }
        }

        if (hits > 0 && triggerHitstop)
        {
            TriggerImpactJuice(0.045f, isStagger ? 0.11f : 0.085f);
        }
        return hits;
    }

    private void DispatchTargetHit(IDamageableTarget target, int damage, Vector3 fromPos, Color accentColor, bool isStagger)
    {
        if (InterceptNetworkDamage != null && InterceptNetworkDamage(target, damage, fromPos, accentColor, isStagger))
        {
            return;
        }
        target.TakeHit(damage, fromPos, accentColor, isStagger);
    }

    private void EmitSkillCastSync(
        string castKind,
        string classId,
        Vector3 origin,
        Vector3 forward,
        bool facingRight,
        int behaviorFlags,
        float radius,
        int projectileCount,
        float moveDistance,
        float duration)
    {
        LocalSkillCastBroadcast?.Invoke(new SkillCastSyncEvent
        {
            ClassId = classId,
            CastKind = castKind,
            Origin = new Vec3Dto(origin.X, origin.Y, origin.Z),
            Forward = new Vec3Dto(forward.X, forward.Y, forward.Z),
            FacingRight = facingRight,
            BehaviorFlags = behaviorFlags,
            Radius = radius,
            ProjectileCount = projectileCount,
            MoveDistance = moveDistance,
            Duration = duration,
        });
    }

    /// <summary>
    /// Visual-only remote party member skill VFX playback (zero duplicate damage!).
    /// Mirrors class-specific pixel slashes, arrows, firestorm tornadoes, holy pillars, dash puffs & aegis rings.
    /// </summary>
    public void PlayRemoteSkillVfx(SkillCastSyncEvent evt)
    {
        Vector3 origin = new(evt.Origin.X, evt.Origin.Y, evt.Origin.Z);
        Vector3 fwd = new(evt.Forward.X, 0.0f, evt.Forward.Z);
        if (fwd.LengthSquared() < 0.001f) fwd = evt.FacingRight ? Vector3.Right : Vector3.Left;
        fwd = fwd.Normalized();

        CharacterClassData cls = CharacterClassCatalog.Default;
        foreach (CharacterClassData c in CharacterClassCatalog.All)
        {
            if (string.Equals(c.Id, evt.ClassId, StringComparison.OrdinalIgnoreCase))
            {
                cls = c;
                break;
            }
        }

        if (evt.CastKind == "e")
        {
            PixelfxLibrary.SpawnOneShot(
                GetVfxContainer(),
                "combat",
                "dash_burst",
                origin + new Vector3(0.0f, 0.16f, 0.0f) - fwd * 0.20f,
                pixelSize: 0.0056f,
                tint: new Color(0.95f, 0.96f, 1.0f, 0.55f),
                billboard: true,
                fadeOut: true);
            return;
        }

        if (evt.CastKind == "r")
        {
            SpawnAegisGroundRing(origin, MathF.Max(1.6f, evt.Radius), MathF.Min(1.2f, MathF.Max(0.45f, evt.Duration)), new Color(1.36f, 1.26f, 0.88f, 1.0f), attachToPlayer: false);
            PixelfxLibrary.SpawnOneShot(GetVfxContainer(), "combat", "divine_shield", origin + new Vector3(0.0f, 0.74f, 0.0f), pixelSize: 0.0155f, tint: new Color(1.0f, 0.94f, 0.72f, 0.72f), billboard: true, fadeOut: true);
            return;
        }

        if (evt.CastKind == "basic" || evt.CastKind == "basic2")
        {
            if (cls.IsRangedBasicAttack)
            {
                SpawnRemoteVisualProjectile(cls, origin + fwd * 0.45f + new Vector3(0.0f, 0.62f, 0.0f), fwd, 12.6f, cls.AccentColor);
            }
            else
            {
                Color tint = cls.Id == CharacterClassCatalog.FlameRogueId
                    ? new Color(1.0f, 0.48f, 0.78f, 1.0f)
                    : new Color(1.0f, 0.92f, 0.58f, 1.0f);
                SpawnSlashArcFlipbook(origin + fwd * 0.72f, evt.CastKind == "basic2" ? 1.15f : 0.98f, tint, evt.CastKind == "basic2" ? 1 : 0, heightY: 0.56f, fps: 18.0f, tiltDeg: -46.0f);
            }
            return;
        }

        // CastKind == "q"
        float rad = MathF.Max(1.8f, evt.Radius);
        if (cls.Id == CharacterClassCatalog.ArcherId)
        {
            Color tint = new(0.62f, 0.98f, 0.72f, 1.0f);
            int arrows = Math.Max(3, evt.ProjectileCount + 2);
            float stepDeg = 14.0f;
            float startDeg = -(arrows - 1) * stepDeg * 0.5f;
            Vector3 muzzle = origin + fwd * 0.45f + new Vector3(0.0f, 0.62f, 0.0f);
            SpawnHitSparkFlipbook(muzzle, tint, pixelSize: 0.013f);
            for (int i = 0; i < arrows; i++)
            {
                Vector3 dir = fwd.Rotated(Vector3.Up, Mathf.DegToRad(startDeg + i * stepDeg)).Normalized();
                SpawnRemoteVisualProjectile(cls, muzzle + dir * (0.12f + i * 0.12f), dir, 13.4f, tint);
            }
        }
        else if (cls.Id == CharacterClassCatalog.FireElementalistId)
        {
            Vector3 blastCenter = origin + fwd * 2.25f;
            Color fireAccent = new(1.0f, 0.54f, 0.18f, 1.0f);
            PixelfxLibrary.SpawnOneShot(GetVfxContainer(), "env", "portal_rune_circle", blastCenter + new Vector3(0.0f, 0.06f, 0.0f), pixelSize: 0.021f, tint: new Color(1.0f, 0.54f, 0.18f, 0.86f), billboard: false, rotationDegrees: new Vector3(-90.0f, 0.0f, 0.0f), fadeOut: true);
            PixelfxLibrary.SpawnOneShot(GetVfxContainer(), "combat", "firestorm_tornado", blastCenter + new Vector3(0.0f, 0.96f, 0.0f), pixelSize: 0.0145f, tint: new Color(1.0f, 0.92f, 0.78f, 0.96f), billboard: true, fadeOut: true);
            SpawnCrimsonVortexFlipbook(blastCenter, rad * 0.90f, 0);
            SpawnEphemeralLight(blastCenter + new Vector3(0.0f, 0.95f, 0.0f), fireAccent, 2.4f, 4.2f, 0.65f);
        }
        else if (cls.Id == CharacterClassCatalog.PriestId)
        {
            Vector3 blastCenter = origin + fwd * 2.25f;
            PixelfxLibrary.SpawnOneShot(GetVfxContainer(), "env", "portal_rune_circle", blastCenter + new Vector3(0.0f, 0.06f, 0.0f), pixelSize: 0.022f, tint: new Color(0.74f, 0.92f, 1.0f, 0.90f), billboard: false, rotationDegrees: new Vector3(-90.0f, 0.0f, 0.0f), fadeOut: true);
            PixelfxLibrary.SpawnOneShot(GetVfxContainer(), "combat", "holy_judgment_pillar", blastCenter + new Vector3(0.0f, 1.32f, 0.0f), pixelSize: 0.0128f, tint: new Color(0.96f, 0.98f, 1.0f, 0.98f), billboard: true, fadeOut: true);
        }
        else
        {
            bool isCrimson = ((SkillBehaviorFlags)evt.BehaviorFlags & SkillBehaviorFlags.CrimsonVortex) != 0;
            if (isCrimson) SpawnCrimsonVortexFlipbook(origin + fwd * 0.22f, rad, 0);
            else SpawnSlashArcFlipbook(origin + fwd * 0.22f, rad, cls.AccentColor, 0, heightY: 0.50f);
        }
    }

    private void SpawnRemoteVisualProjectile(CharacterClassData cls, Vector3 startPos, Vector3 dir, float speed, Color accent)
    {
        bool useCrispArrow = cls.Id == CharacterClassCatalog.ArcherId && _texArcherArrow != null;
        if (!useCrispArrow && _texBasicProj == null) return;

        var root = new Node3D();
        Sprite3D spr = useCrispArrow
            ? new Sprite3D
            {
                Texture = _texArcherArrow,
                Hframes = 1, Vframes = 1, Frame = 0,
                PixelSize = 0.0195f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                Shaded = false, DoubleSided = true,
                AlphaCut = SpriteBase3D.AlphaCutMode.Disabled,
                Modulate = new Color(1.04f, 1.08f, 1.04f, 1.0f),
                RotationDegrees = new Vector3(-24.0f, 0.0f, 0.0f),
            }
            : new Sprite3D
            {
                Texture = _texBasicProj,
                Hframes = 4, Vframes = 3,
                FrameCoords = new Vector2I(0, cls.BasicProjectileRow),
                PixelSize = 0.022f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                Shaded = false, DoubleSided = true,
                AlphaCut = SpriteBase3D.AlphaCutMode.Disabled,
                Modulate = new Color(1.18f, 1.14f, 1.08f, 1.0f),
                RotationDegrees = new Vector3(-26.0f, 0.0f, 0.0f),
            };
        root.AddChild(spr);
        GetVfxContainer().AddChild(root);
        root.GlobalPosition = startPos;
        root.Rotation = new Vector3(0.0f, Mathf.Atan2(-dir.Z, dir.X), 0.0f);

        _projectiles.Add(new ActiveProjectile
        {
            Root = root,
            Sprite = spr,
            Velocity = dir * speed,
            LifeRemaining = 0.68f,
            Damage = 0,
            HitRadius = 0.2f,
            Piercing = true,
            AccentColor = accent,
            FixedRow = useCrispArrow ? -1 : cls.BasicProjectileRow,
            IsVisualOnly = true,
        });
    }

    private void TriggerImpactJuice(float hitstopSeconds, float shakeIntensity)
    {
        _hitstopRemaining = Mathf.Max(_hitstopRemaining, hitstopSeconds);
        Player?.TriggerHitstop(hitstopSeconds);
        CameraRig?.AddShake(shakeIntensity, 0.14f);
    }

    private Vector3 GetFlatForward()
    {
        if (Player == null) return Vector3.Right;
        Vector3 fwd = new Vector3(Player.FacingDirection.X, 0.0f, Player.FacingDirection.Z);
        if (fwd.LengthSquared() < 0.001f)
        {
            fwd = Player.IsFacingRight ? Vector3.Right : Vector3.Left;
        }
        return fwd.Normalized();
    }

    private void SpawnSlashArcFlipbook(Vector3 origin, float radius, Color tint, int hitIdx, float heightY = 0.52f, float fps = 15.0f, float tiltDeg = -52.0f)
    {
        if (_texSlashArc == null) return;

        float pixelSize = (radius * 2.25f) / 96.0f;
        var root = new Node3D
        {
            Position = origin + new Vector3(0.0f, heightY, 0.0f),
            RotationDegrees = new Vector3(0.0f, hitIdx * 115.0f, 0.0f),
        };

        // Bold, high-contrast camera-tilted pixel slash arc (restored chunky impact!)
        var spr = new Sprite3D
        {
            Texture = _texSlashArc,
            Hframes = 6,
            Vframes = 1,
            Frame = 0,
            PixelSize = pixelSize,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            Shaded = false,
            DoubleSided = true,
            Modulate = new Color(tint.R * 1.38f, tint.G * 1.34f, tint.B * 1.26f, 1.0f),
            RotationDegrees = new Vector3(tiltDeg, 0.0f, 0.0f),
        };
        root.AddChild(spr);

        var light = new OmniLight3D
        {
            LightColor = tint,
            LightEnergy = 2.7f,
            OmniRange = radius * 2.0f,
            ShadowEnabled = false,
        };
        root.AddChild(light);

        GetVfxContainer().AddChild(root);
        _flipbooks.Add(new ActiveFlipbook
        {
            Root = root,
            Sprite = spr,
            Light = light,
            InitialLightEnergy = 2.7f,
            TotalFrames = 6,
            Fps = fps,
            Loop = false,
            TotalDuration = 6.0f / fps,
        });
    }

    private void SpawnCrimsonVortexFlipbook(Vector3 origin, float radius, int hitIdx)
    {
        if (_texCrimsonVortex == null) return;

        float pixelSize = (radius * 2.25f) / 128.0f;
        var root = new Node3D
        {
            Position = origin + new Vector3(0.0f, 0.36f + (hitIdx % 3) * 0.14f, 0.0f),
            RotationDegrees = new Vector3(0.0f, hitIdx * 68.0f, 0.0f),
        };

        // Bold camera-tilted crimson flame vortex (restored chunky impact!)
        var groundSpr = new Sprite3D
        {
            Texture = _texCrimsonVortex,
            Hframes = 6,
            Vframes = 1,
            Frame = 0,
            PixelSize = pixelSize,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            Shaded = false,
            DoubleSided = true,
            Modulate = new Color(1.42f, 1.18f, 1.05f, 1.0f),
            RotationDegrees = new Vector3(-58.0f, 0.0f, 0.0f),
        };
        root.AddChild(groundSpr);

        var fireLight = new OmniLight3D
        {
            LightColor = new Color(1.0f, 0.34f, 0.14f, 1.0f),
            LightEnergy = 3.4f,
            OmniRange = radius * 2.2f,
            ShadowEnabled = false,
        };
        root.AddChild(fireLight);

        GetVfxContainer().AddChild(root);
        _flipbooks.Add(new ActiveFlipbook
        {
            Root = root,
            Sprite = groundSpr,
            Light = fireLight,
            InitialLightEnergy = 3.4f,
            TotalFrames = 6,
            Fps = 14.0f,
            Loop = false,
            TotalDuration = 6.0f / 14.0f,
        });
    }

    private void SpawnAegisPixelBarrierVfx(float radius, float duration, Color goldCol)
    {
        if (Player == null) return;

        // Primary bold golden Aegis rune circle + upright golden barrier (restored!)
        if (_texAegisBarrier != null)
        {
            SpawnAegisGroundRing(Vector3.Zero, radius, duration, new Color(1.36f, 1.26f, 0.88f, 1.0f), attachToPlayer: true);

            float pillarPx = (radius * 1.18f) / 128.0f;
            var pillarRoot = new Node3D { Position = new Vector3(0.0f, 0.86f, -0.08f) };
            var pillarSpr = new Sprite3D
            {
                Texture = _texAegisBarrier,
                Hframes = 6,
                Vframes = 1,
                Frame = 0,
                PixelSize = pillarPx,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                Shaded = false,
                DoubleSided = true,
                Modulate = new Color(1.38f, 1.24f, 0.72f, 0.86f),
            };
            pillarRoot.AddChild(pillarSpr);

            var light = new OmniLight3D
            {
                LightColor = goldCol,
                LightEnergy = 3.1f,
                OmniRange = radius * 2.2f,
                ShadowEnabled = false,
            };
            pillarRoot.AddChild(light);

            Player.AddChild(pillarRoot);
            _flipbooks.Add(new ActiveFlipbook
            {
                Root = pillarRoot,
                Sprite = pillarSpr,
                Light = light,
                InitialLightEnergy = 3.1f,
                TotalFrames = 6,
                Fps = 10.0f,
                Loop = true,
                TotalDuration = duration,
            });
        }

        // Layer subtle pixelfx divine_shield inner shimmer as accent burst
        if (PixelfxLibrary.TryGet("combat", "divine_shield", out LoadedPixelfxClip? pfxShield) && pfxShield != null)
        {
            var shieldRoot = new Node3D { Position = new Vector3(0.0f, 0.74f, 0.04f) };
            var spr = new Sprite3D();
            PixelfxLibrary.ConfigureSprite3D(spr, pfxShield, pixelSize: 0.0155f, modulate: new Color(1.0f, 0.94f, 0.72f, 0.58f), billboard: true);
            shieldRoot.AddChild(spr);
            Player.AddChild(shieldRoot);

            _flipbooks.Add(new ActiveFlipbook
            {
                Root = shieldRoot,
                Sprite = spr,
                Light = null,
                InitialLightEnergy = 0.0f,
                TotalFrames = pfxShield.Meta.FrameCount,
                Fps = pfxShield.Meta.Fps,
                Loop = true,
                TotalDuration = duration,
            });
        }
    }

    private void SpawnAegisGroundRing(Vector3 pos, float radius, float duration, Color modulate, bool attachToPlayer)
    {
        if (_texAegisBarrier == null) return;

        float pixelSize = (radius * 2.10f) / 128.0f;
        var root = new Node3D
        {
            Position = attachToPlayer ? new Vector3(0.0f, 0.08f, 0.0f) : pos + new Vector3(0.0f, 0.10f, 0.0f),
        };

        var spr = new Sprite3D
        {
            Texture = _texAegisBarrier,
            Hframes = 6,
            Vframes = 1,
            Frame = 0,
            PixelSize = pixelSize,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            Shaded = false,
            DoubleSided = true,
            Modulate = modulate,
            RotationDegrees = new Vector3(-90.0f, 0.0f, 0.0f),
        };
        root.AddChild(spr);

        Node parent = attachToPlayer && Player != null ? Player : GetVfxContainer();
        parent.AddChild(root);

        _flipbooks.Add(new ActiveFlipbook
        {
            Root = root,
            Sprite = spr,
            Light = null,
            InitialLightEnergy = 0.0f,
            TotalFrames = 6,
            Fps = 10.0f,
            Loop = duration > 0.65f,
            TotalDuration = duration,
        });
    }

    private void SpawnHitSparkFlipbook(Vector3 worldPos, Color tint, float pixelSize = 0.022f)
    {
        if (PixelfxLibrary.TryGet("combat", "hit_spark", out LoadedPixelfxClip? pfxSpark) && pfxSpark != null)
        {
            PixelfxLibrary.SpawnOneShot(GetVfxContainer(), "combat", "hit_spark", worldPos, pixelSize: 0.0155f, tint: new Color(1.0f, 0.95f, 0.80f, 1.0f), billboard: true);
            SpawnEphemeralLight(worldPos, tint, 2.5f, 2.8f, 0.24f);
            return;
        }
        if (_texHitSpark == null) return;

        var root = new Node3D { Position = worldPos };
        var spr = new Sprite3D
        {
            Texture = _texHitSpark,
            Hframes = 4,
            Vframes = 1,
            Frame = 0,
            PixelSize = pixelSize,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            Shaded = false,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            Modulate = new Color(
                Mathf.Lerp(1.35f, tint.R * 1.45f, 0.55f),
                Mathf.Lerp(1.35f, tint.G * 1.45f, 0.55f),
                Mathf.Lerp(1.35f, tint.B * 1.45f, 0.55f),
                1.0f),
        };
        root.AddChild(spr);

        var light = new OmniLight3D
        {
            LightColor = tint,
            LightEnergy = 2.4f,
            OmniRange = 2.6f,
            ShadowEnabled = false,
        };
        root.AddChild(light);

        GetVfxContainer().AddChild(root);
        _flipbooks.Add(new ActiveFlipbook
        {
            Root = root,
            Sprite = spr,
            Light = light,
            InitialLightEnergy = 2.4f,
            TotalFrames = 4,
            Fps = 15.0f,
            Loop = false,
            TotalDuration = 4.0f / 15.0f,
        });
    }

    private void SpawnSteppedSilhouetteAfterimages(Color silhouetteColor)
    {
        Tween tw = CreateTween();
        for (int i = 0; i < 3; i++)
        {
            tw.TweenCallback(Callable.From(() => SpawnSingleSilhouetteAfterimage(silhouetteColor)));
            if (i < 2)
            {
                tw.TweenInterval(0.06f);
            }
        }
    }

    private void SpawnSingleSilhouetteAfterimage(Color silhouetteColor)
    {
        if (Player?.CharacterSprite == null) return;

        Sprite3D src = Player.CharacterSprite;
        if (!Player.TryCaptureAfterimageFrame(out Texture2D? frozenTex, out bool useSingleQuad) || frozenTex == null)
        {
            return;
        }

        bool isAtlas = frozenTex is AtlasTexture;
        LastAfterimageUsedAtlas = isAtlas ? 1 : 0;

        var ghost = new Sprite3D
        {
            Texture = frozenTex,
            Hframes = useSingleQuad ? 1 : src.Hframes,
            Vframes = useSingleQuad ? 1 : src.Vframes,
            FrameCoords = useSingleQuad ? Vector2I.Zero : src.FrameCoords,
            FlipH = src.FlipH,
            Offset = src.Offset,
            PixelSize = src.PixelSize,
            Shaded = false,
            AlphaCut = SpriteBase3D.AlphaCutMode.Disabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            TopLevel = true,
        };

        // For AtlasTexture, Sprite3D builds mesh UVs for the exact frame Region; bind underlying strip texture to shader sampler!
        Texture2D shaderAlbedo = frozenTex is AtlasTexture atlasTex && atlasTex.Atlas != null
            ? atlasTex.Atlas
            : frozenTex;

        ShaderMaterial? silMat = null;
        if (_solidTintShader != null)
        {
            silMat = new ShaderMaterial { Shader = _solidTintShader };
            silMat.SetShaderParameter("albedo_tex", shaderAlbedo);
            silMat.SetShaderParameter("tint_color", new Color(silhouetteColor.R, silhouetteColor.G, silhouetteColor.B, 0.75f));
            silMat.SetShaderParameter("emission_boost", 1.55f);
            ghost.MaterialOverride = silMat;
        }
        else
        {
            ghost.Modulate = new Color(silhouetteColor.R, silhouetteColor.G, silhouetteColor.B, 0.75f);
        }

        GetVfxContainer().AddChild(ghost);
        ghost.GlobalTransform = src.GlobalTransform;

        // Stepped discrete retro alpha decay: 0.75 -> 0.45 -> 0.20 -> free!
        Tween tw = ghost.CreateTween();
        tw.TweenInterval(0.09f);
        tw.TweenCallback(Callable.From(() => SetGhostAlpha(ghost, silMat, silhouetteColor, 0.45f)));
        tw.TweenInterval(0.09f);
        tw.TweenCallback(Callable.From(() => SetGhostAlpha(ghost, silMat, silhouetteColor, 0.20f)));
        tw.TweenInterval(0.09f);
        tw.TweenCallback(Callable.From(() => ghost.QueueFree()));
    }

    private static void SetGhostAlpha(Sprite3D ghost, ShaderMaterial? mat, Color col, float alpha)
    {
        if (!IsInstanceValid(ghost)) return;
        if (mat != null)
        {
            mat.SetShaderParameter("tint_color", new Color(col.R, col.G, col.B, alpha));
        }
        else
        {
            ghost.Modulate = new Color(col.R, col.G, col.B, alpha);
        }
    }

    private void SpawnPlayerHealPopup(int healAmount)
    {
        if (Player == null) return;

        var lbl = new Label3D
        {
            Text = $"+{healAmount} HP",
            Font = _popupFont,
            FontSize = 34,
            OutlineSize = 9,
            Modulate = new Color(0.42f, 1.0f, 0.56f, 1.0f),
            OutlineModulate = new Color(0.04f, 0.12f, 0.06f, 0.95f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            PixelSize = 0.008f,
            TopLevel = true,
        };
        GetVfxContainer().AddChild(lbl);
        Vector3 startPos = Player.GlobalPosition + new Vector3(0.0f, 1.35f, 0.0f);
        lbl.GlobalPosition = startPos;

        Tween tw = CreateTween();
        tw.SetParallel(true);
        tw.TweenProperty(lbl, "global_position", startPos + new Vector3(0.0f, 0.72f, 0.0f), 0.72f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tw.TweenProperty(lbl, "modulate:a", 0.0f, 0.40f).SetDelay(0.32f);
        tw.Chain().TweenCallback(Callable.From(() => lbl.QueueFree()));
    }

    private void SpawnEphemeralLight(Vector3 worldPos, Color col, float energy, float range, float duration)
    {
        var light = new OmniLight3D
        {
            LightColor = col,
            LightEnergy = energy,
            OmniRange = range,
            ShadowEnabled = false,
            TopLevel = true,
        };
        GetVfxContainer().AddChild(light);
        light.GlobalPosition = worldPos;
        Tween tw = light.CreateTween();
        tw.TweenProperty(light, "light_energy", 0.0f, duration);
        tw.TweenCallback(Callable.From(() => light.QueueFree()));
    }

    private Node3D GetVfxContainer() => VfxRoot ?? this;
}
