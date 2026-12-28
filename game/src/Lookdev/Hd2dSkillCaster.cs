#nullable enable
using System;
using System.Collections.Generic;
using Fronteris.Skills;
using Godot;

namespace Fronteris.Lookdev;

public partial class Hd2dSkillCaster : Node3D
{
    public event Action<SkillSlot, CompiledSkillSpec>? SkillCast;

    [Export] public Hd2dPlayerController? Player { get; set; }
    [Export] public Hd2dCameraRig? CameraRig { get; set; }
    [Export] public Node3D? VfxRoot { get; set; }
    [Export] public float BaseAttackPower { get; set; } = 100.0f;

    public bool InputLocked { get; set; }
    public CompiledSkillLoadout? Loadout { get; private set; }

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
    private Shader? _solidTintShader;
    private Font? _popupFont;

    private float _hitstopRemaining;

    private sealed class ActiveProjectile
    {
        public Node3D Root { get; init; } = null!;
        public Sprite3D Sprite { get; init; } = null!;
        public Vector3 Velocity { get; init; }
        public float LifeRemaining { get; set; }
        public float FrameTimer { get; set; }
        public int Damage { get; init; }
        public float HitRadius { get; init; }
        public Color AccentColor { get; init; }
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
        _solidTintShader = ResourceLoader.Load<Shader>("res://assets/shaders/sprite_solid_tint.gdshader");

        _popupFont = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 700,
        };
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
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (InputLocked || @event is not InputEventKey key || !key.Pressed || key.Echo)
        {
            return;
        }

        switch (key.Keycode)
        {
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

        // Always tick cooldowns so nothing ever freezes permanently
        SkillSlot[] slots = { SkillSlot.ActiveQ, SkillSlot.ActiveE, SkillSlot.ActiveR };
        foreach (SkillSlot slot in slots)
        {
            if (_cooldownRemaining[slot] > 0.0f)
            {
                _cooldownRemaining[slot] = Mathf.Max(0.0f, _cooldownRemaining[slot] - dt);
            }
        }

        // Safe brief hitstop pause on projectiles & flipbooks (strictly bounded countdown)
        if (_hitstopRemaining > 0.0f)
        {
            _hitstopRemaining = Mathf.Max(0.0f, _hitstopRemaining - dt);
            return;
        }

        UpdateProjectiles(dt);
        UpdateFlipbooks(dt);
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
                ExecuteWhirlwind(spec);
                break;
            case SkillSlot.ActiveE:
                ExecuteDash(spec);
                break;
            case SkillSlot.ActiveR:
                ExecuteAegisGuard(spec);
                break;
        }

        SkillCast?.Invoke(slot, spec);
        return true;
    }

    private void ExecuteWhirlwind(CompiledSkillSpec spec)
    {
        if (Player == null) return;

        // Bridge: Cyclone Dash — dash forward with stepped-alpha solid silhouette afterimages!
        if ((spec.BehaviorFlags & SkillBehaviorFlags.CycloneDash) != 0 && spec.MoveDistance > 0.0f)
        {
            Color trailTint = (spec.BehaviorFlags & SkillBehaviorFlags.CrimsonVortex) != 0
                ? new Color(1.0f, 0.32f, 0.20f, 1.0f)
                : Player.CurrentClass.AccentColor;
            Player.StartDashOverride(Player.FacingDirection, spec.MoveDistance, 0.22f);
            SpawnSteppedSilhouetteAfterimages(trailTint);
        }

        // Evolution B: Eclipse Crescent Wave (2D pixel crescent flipbook projectiles!)
        if ((spec.BehaviorFlags & SkillBehaviorFlags.CrescentProjectile) != 0)
        {
            Player.PlayActionPose(0.34f);
            FireCrescentProjectiles(spec);
            return;
        }

        // Evolution A (Crimson Vortex 5-hit pixel flame + heal) vs Base Whirlwind (3-hit pixel slash arc)
        bool isCrimson = (spec.BehaviorFlags & SkillBehaviorFlags.CrimsonVortex) != 0;
        int hits = Math.Max(1, spec.HitCount);
        float interval = isCrimson ? 0.11f : 0.14f;
        int dmgPerHit = Mathf.RoundToInt(BaseAttackPower * spec.DamageMultiplier);

        Player.PlayActionPose(isCrimson ? 0.52f : 0.40f);

        Color accentCol = isCrimson
            ? new Color(1.0f, 0.44f, 0.18f, 1.0f)
            : new Color(1.0f, 0.90f, 0.56f, 1.0f);

        Tween seq = CreateTween();
        for (int i = 0; i < hits; i++)
        {
            int hitIdx = i;
            seq.TweenCallback(Callable.From(() =>
            {
                if (Player == null) return;
                Vector3 origin = Player.GlobalPosition;
                if (isCrimson)
                {
                    SpawnCrimsonVortexFlipbook(origin, spec.Radius, hitIdx);
                }
                else
                {
                    SpawnSlashArcFlipbook(origin, spec.Radius, accentCol, hitIdx);
                }
                int hitCount = ApplyAoEDamage(origin, spec.Radius, dmgPerHit, accentCol, isStagger: false, triggerHitstop: hitIdx == 0);
                if (isCrimson && hitCount > 0 && spec.HealPerHit > 0)
                {
                    SpawnPlayerHealPopup(spec.HealPerHit * hitCount);
                }
            }));
            if (i < hits - 1)
            {
                seq.TweenInterval(interval);
            }
        }
    }

    private void FireCrescentProjectiles(CompiledSkillSpec spec)
    {
        if (Player == null || _texCrescentWave == null) return;

        int count = Math.Max(1, spec.ProjectileCount);
        int damage = Mathf.RoundToInt(BaseAttackPower * spec.DamageMultiplier);
        Vector3 forward = new Vector3(Player.FacingDirection.X, 0.0f, Player.FacingDirection.Z);
        if (forward.LengthSquared() < 0.001f) forward = Vector3.Right;
        forward = forward.Normalized();

        float fanStepDeg = count == 2 ? 22.0f : 20.0f;
        float startDeg = -(count - 1) * fanStepDeg * 0.5f;

        Vector3 spawnOrigin = Player.GlobalPosition + new Vector3(0.0f, 0.48f, 0.0f);
        Color violetLightCol = new Color(0.76f, 0.38f, 1.0f, 1.0f);

        // Crisp purple-tinted pixel slash burst at caster
        SpawnSlashArcFlipbook(Player.GlobalPosition, 1.25f, new Color(0.84f, 0.56f, 1.0f, 1.0f), 0);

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
                PixelSize = 0.022f, // Crisp ~1.4m wide pixel crescent wave
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                Shaded = false,
                DoubleSided = true,
                AlphaCut = SpriteBase3D.AlphaCutMode.Disabled,
                Modulate = new Color(1.30f, 1.24f, 1.38f, 1.0f),
                // Tilted back cleanly toward the -34 deg quarter-view camera while +X points strictly forward!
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
            root.GlobalPosition = spawnOrigin + dir * 0.42f;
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
                AccentColor = new Color(0.92f, 0.62f, 1.0f, 1.0f),
            });
        }
    }

    private void ExecuteDash(CompiledSkillSpec spec)
    {
        if (Player == null) return;

        Vector3 dir = Player.FacingDirection;
        Player.StartDashOverride(dir, spec.MoveDistance, 0.22f);
        SpawnSteppedSilhouetteAfterimages(Player.CurrentClass.AccentColor);
    }

    private void ExecuteAegisGuard(CompiledSkillSpec spec)
    {
        if (Player == null) return;

        Player.PlayActionPose(0.38f);

        Vector3 origin = Player.GlobalPosition;
        int mainDamage = Mathf.RoundToInt(BaseAttackPower * spec.DamageMultiplier);
        Color goldCol = new Color(1.0f, 0.86f, 0.38f, 1.0f);

        SpawnAegisPixelBarrierVfx(spec.Radius, spec.Duration, goldCol);
        ApplyAoEDamage(origin, spec.Radius, mainDamage, goldCol, isStagger: true, triggerHitstop: true);

        // Passive: Thorns Holy Burst (second expanding golden pixel magic circle!)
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

        // Bridge: Counter Slash — auto-chain golden pixel slash arc with zero cooldown!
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
                Player.PlayActionPose(0.28f);
                Vector3 pos = Player.GlobalPosition;
                SpawnSlashArcFlipbook(pos, counterRadius, new Color(1.40f, 1.18f, 0.50f, 1.0f), 0);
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
            proj.FrameTimer += dt;
            if (proj.FrameTimer >= frameStep)
            {
                proj.FrameTimer -= frameStep;
                proj.Sprite.Frame = (proj.Sprite.Frame + 1) % proj.Sprite.Hframes;
            }

            Vector3 pPos = proj.Root.GlobalPosition;
            bool hitAnyThisFrame = false;

            foreach (Node node in targets)
            {
                if (node is not SkillTargetDummy dummy) continue;
                ulong id = dummy.GetInstanceId();
                if (proj.HitTargetIds.Contains(id)) continue;

                Vector2 dFlat = new Vector2(dummy.GlobalPosition.X - pPos.X, dummy.GlobalPosition.Z - pPos.Z);
                if (dFlat.Length() <= proj.HitRadius + 0.35f)
                {
                    proj.HitTargetIds.Add(id);
                    dummy.TakeHit(proj.Damage, pPos, proj.AccentColor, isStagger: false);
                    SpawnHitSparkFlipbook(dummy.GlobalPosition + new Vector3(0.0f, 0.72f, 0.0f), proj.AccentColor);
                    hitAnyThisFrame = true;
                }
            }

            if (hitAnyThisFrame)
            {
                TriggerImpactJuice(0.045f, 0.08f);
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

    private int ApplyAoEDamage(Vector3 origin, float radius, int damage, Color accentColor, bool isStagger, bool triggerHitstop)
    {
        int hits = 0;
        Godot.Collections.Array<Node> targets = GetTree().GetNodesInGroup(SkillTargetDummy.TargetGroup);
        foreach (Node node in targets)
        {
            if (node is not SkillTargetDummy dummy) continue;
            Vector2 dFlat = new Vector2(dummy.GlobalPosition.X - origin.X, dummy.GlobalPosition.Z - origin.Z);
            if (dFlat.Length() <= radius + 0.38f)
            {
                dummy.TakeHit(damage, origin, accentColor, isStagger);
                SpawnHitSparkFlipbook(dummy.GlobalPosition + new Vector3(0.0f, 0.72f, 0.0f), accentColor);
                hits++;
            }
        }

        if (hits > 0 && triggerHitstop)
        {
            TriggerImpactJuice(0.045f, isStagger ? 0.11f : 0.085f);
        }
        return hits;
    }

    private void TriggerImpactJuice(float hitstopSeconds, float shakeIntensity)
    {
        _hitstopRemaining = Mathf.Max(_hitstopRemaining, hitstopSeconds);
        Player?.TriggerHitstop(hitstopSeconds);
        CameraRig?.AddShake(shakeIntensity, 0.14f);
    }

    private void SpawnSlashArcFlipbook(Vector3 origin, float radius, Color tint, int hitIdx)
    {
        if (_texSlashArc == null) return;

        // 96px sprite scaled so outer pixel arc matches spec.Radius cleanly!
        float pixelSize = (radius * 2.15f) / 96.0f;
        var root = new Node3D
        {
            Position = origin + new Vector3(0.0f, 0.24f + (hitIdx % 2) * 0.14f, 0.0f),
            RotationDegrees = new Vector3(0.0f, hitIdx * 115.0f, 0.0f),
        };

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
            Modulate = new Color(tint.R * 1.25f, tint.G * 1.25f, tint.B * 1.25f, 1.0f),
            RotationDegrees = new Vector3(-80.0f, 0.0f, 0.0f),
        };
        root.AddChild(spr);

        var light = new OmniLight3D
        {
            LightColor = tint,
            LightEnergy = 2.4f,
            OmniRange = radius * 1.9f,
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
            TotalFrames = 6,
            Fps = 14.0f,
            Loop = false,
            TotalDuration = 6.0f / 14.0f,
        });
    }

    private void SpawnCrimsonVortexFlipbook(Vector3 origin, float radius, int hitIdx)
    {
        if (_texCrimsonVortex == null) return;

        float pixelSize = (radius * 2.15f) / 128.0f;
        var root = new Node3D
        {
            Position = origin + new Vector3(0.0f, 0.16f + (hitIdx % 3) * 0.14f, 0.0f),
            RotationDegrees = new Vector3(0.0f, hitIdx * 68.0f, 0.0f),
        };

        // Ground swirling pixel fire spiral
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
            Modulate = new Color(1.38f, 1.15f, 1.05f, 1.0f),
            RotationDegrees = new Vector3(-84.0f, 0.0f, 0.0f),
        };
        root.AddChild(groundSpr);

        var fireLight = new OmniLight3D
        {
            LightColor = new Color(1.0f, 0.34f, 0.14f, 1.0f),
            LightEnergy = 3.2f,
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
            InitialLightEnergy = 3.2f,
            TotalFrames = 6,
            Fps = 14.0f,
            Loop = false,
            TotalDuration = 6.0f / 14.0f,
        });
    }

    private void SpawnAegisPixelBarrierVfx(float radius, float duration, Color goldCol)
    {
        if (Player == null || _texAegisBarrier == null) return;

        // 1. Ground golden pixel magic circle attached under player
        SpawnAegisGroundRing(Vector3.Zero, radius, duration, new Color(1.32f, 1.24f, 0.88f, 1.0f), attachToPlayer: true);

        // 2. Upright pixel sacred cross pillar crest rising behind/around player!
        float pillarPx = (radius * 1.15f) / 128.0f;
        var pillarRoot = new Node3D { Position = new Vector3(0.0f, 0.85f, -0.08f) };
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
            Modulate = new Color(1.35f, 1.22f, 0.72f, 0.82f),
        };
        pillarRoot.AddChild(pillarSpr);

        var light = new OmniLight3D
        {
            LightColor = goldCol,
            LightEnergy = 3.0f,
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
            InitialLightEnergy = 3.0f,
            TotalFrames = 6,
            Fps = 10.0f,
            Loop = true,
            TotalDuration = duration,
        });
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

    private void SpawnHitSparkFlipbook(Vector3 worldPos, Color tint)
    {
        if (_texHitSpark == null) return;

        var root = new Node3D { Position = worldPos };
        var spr = new Sprite3D
        {
            Texture = _texHitSpark,
            Hframes = 4,
            Vframes = 1,
            Frame = 0,
            PixelSize = 0.022f,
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
            LightEnergy = 2.6f,
            OmniRange = 2.8f,
            ShadowEnabled = false,
        };
        root.AddChild(light);

        GetVfxContainer().AddChild(root);
        _flipbooks.Add(new ActiveFlipbook
        {
            Root = root,
            Sprite = spr,
            Light = light,
            InitialLightEnergy = 2.6f,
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
        var ghost = new Sprite3D
        {
            Texture = src.Texture,
            Hframes = src.Hframes,
            Vframes = src.Vframes,
            FrameCoords = src.FrameCoords,
            FlipH = src.FlipH,
            Offset = src.Offset,
            PixelSize = src.PixelSize,
            Shaded = false,
            AlphaCut = SpriteBase3D.AlphaCutMode.Disabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            TopLevel = true,
        };

        ShaderMaterial? silMat = null;
        if (_solidTintShader != null && src.Texture != null)
        {
            silMat = new ShaderMaterial { Shader = _solidTintShader };
            silMat.SetShaderParameter("albedo_tex", src.Texture);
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

    private Node3D GetVfxContainer() => VfxRoot ?? this;
}
