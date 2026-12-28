#nullable enable
using System;
using Fronteris.Classes;
using Godot;

namespace Fronteris.Lookdev;

public enum PixelRigLocomotionState
{
    Idle = 0,
    Walk = 1,
    Run = 2,
    AirborneUp = 3,
    AirborneDown = 4,
    Dash = 5,
}

public enum PixelRigActionKind
{
    None = 0,
    BasicAttack = 1,
    SkillMultiSlash = 2,
    SkillGuard = 3,
}

/// <summary>
/// SubViewport-backed 128x128 pixel-locked 2D parts rig (body / weapon_main / weapon_sub / 2D weapon trail).
/// All poses advance strictly in stepped integer-pixel 6~12fps keyframes — ZERO 60fps smooth interpolation.
/// Renders in canonical native-left space (-X = forward, +X = backward); Sprite3D.FlipH handles facing.
/// </summary>
public partial class Hd2dPixelCharacterRig : SubViewport
{
    public const float WindupDuration = 0.08f;
    public const float ActiveStrikeDuration = 0.10f;
    public const float RecoveryDuration = 0.12f;
    public const float DefaultAttackDuration = WindupDuration + ActiveStrikeDuration + RecoveryDuration;

    public bool HasPartsLoaded { get; private set; }
    public bool IsActionActive => _actionKind != PixelRigActionKind.None && _actionElapsed < _actionDuration;
    public PixelRigActionKind CurrentActionKind => _actionKind;
    public CharacterClassData CurrentClass { get; private set; } = CharacterClassCatalog.Default;

    public string CurrentDisplayAnimName
    {
        get
        {
            if (_actionKind == PixelRigActionKind.BasicAttack) return CharacterAnimKeys.Attack1;
            if (_actionKind == PixelRigActionKind.SkillMultiSlash) return CharacterAnimKeys.SkillQ;
            if (_actionKind == PixelRigActionKind.SkillGuard) return CharacterAnimKeys.SkillR;
            return _locoState switch
            {
                PixelRigLocomotionState.Walk => CharacterAnimKeys.Walk,
                PixelRigLocomotionState.Run => CharacterAnimKeys.Run,
                PixelRigLocomotionState.Dash => CharacterAnimKeys.Dash,
                PixelRigLocomotionState.AirborneUp => CharacterAnimKeys.JumpRise,
                PixelRigLocomotionState.AirborneDown => CharacterAnimKeys.Fall,
                _ => CharacterAnimKeys.Idle,
            };
        }
    }

    public int CurrentDisplayFrameCount
    {
        get
        {
            if (_actionKind != PixelRigActionKind.None) return 4;
            return _locoState switch
            {
                PixelRigLocomotionState.Idle => 6,
                PixelRigLocomotionState.Walk or PixelRigLocomotionState.Run => 4,
                PixelRigLocomotionState.Dash => 2,
                _ => 1,
            };
        }
    }

    public int CurrentDisplayFrameIndex
    {
        get
        {
            if (_actionKind != PixelRigActionKind.None)
            {
                float ratio = _actionDuration > 0.001f ? Mathf.Clamp(_actionElapsed / _actionDuration, 0.0f, 0.999f) : 0.0f;
                return Mathf.Clamp((int)(ratio * 4.0f), 0, 3);
            }
            int count = CurrentDisplayFrameCount;
            return count > 0 ? (_locoStepIndex % count) : 0;
        }
    }

    private Node2D _rigRoot = null!;
    private Node2D _subWeaponBackPivot = null!;
    private Sprite2D _subWeaponBackSprite = null!;
    private Sprite2D _bodySprite = null!;
    private Node2D _mainWeaponPivot = null!;
    private Sprite2D _mainWeaponSprite = null!;
    private Node2D _subWeaponFrontPivot = null!;
    private Sprite2D _subWeaponFrontSprite = null!;
    private Sprite2D _weaponTrailSprite = null!;

    private Texture2D? _trailTexture;
    private bool _hierarchyBuilt;

    // Stepped locomotion clock
    private PixelRigLocomotionState _locoState = PixelRigLocomotionState.Idle;
    private float _locoStepTimer;
    private int _locoStepIndex;

    // Stepped action state
    private PixelRigActionKind _actionKind = PixelRigActionKind.None;
    private float _actionElapsed;
    private float _actionDuration = DefaultAttackDuration;
    private int _multiSlashCount = 1;
    private bool _isHitstopped;

    private readonly struct RigPose
    {
        public int BodyDx { get; init; }
        public int BodyDy { get; init; }
        public int MainDx { get; init; }
        public int MainDy { get; init; }
        public float MainRotDeg { get; init; }
        public int SubDx { get; init; }
        public int SubDy { get; init; }
        public float SubRotDeg { get; init; }
        public bool MainAboveSub { get; init; }
        public bool ShowTrail { get; init; }
        public int TrailFrame { get; init; }
        public float TrailRotDeg { get; init; }
    }

    public override void _Ready()
    {
        EnsureHierarchy();
    }

    public void EnsureHierarchy()
    {
        if (_hierarchyBuilt) return;
        _hierarchyBuilt = true;

        Size = new Vector2I(128, 128);
        TransparentBg = true;
        CanvasItemDefaultTextureFilter = DefaultCanvasItemTextureFilter.Nearest;
        RenderTargetUpdateMode = UpdateMode.Always;
        RenderTargetClearMode = ClearMode.Always;
        Disable3D = true;

        _trailTexture = ResourceLoader.Load<Texture2D>("res://assets/vfx/pixel/vfx_weapon_trail.png");

        _rigRoot = new Node2D
        {
            Name = "RigRoot",
            Position = new Vector2(64.0f, 118.0f),
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        AddChild(_rigRoot);

        _subWeaponBackPivot = new Node2D
        {
            Name = "SubWeaponBackPivot",
            ZIndex = 0,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        _rigRoot.AddChild(_subWeaponBackPivot);

        _subWeaponBackSprite = new Sprite2D
        {
            Name = "SubWeaponBackSprite",
            Centered = false,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        _subWeaponBackPivot.AddChild(_subWeaponBackSprite);

        _bodySprite = new Sprite2D
        {
            Name = "BodySprite",
            Centered = false,
            Offset = new Vector2(-64.0f, -118.0f),
            ZIndex = 1,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        _rigRoot.AddChild(_bodySprite);

        _mainWeaponPivot = new Node2D
        {
            Name = "MainWeaponPivot",
            ZIndex = 2,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        _rigRoot.AddChild(_mainWeaponPivot);

        _mainWeaponSprite = new Sprite2D
        {
            Name = "MainWeaponSprite",
            Centered = false,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        _mainWeaponPivot.AddChild(_mainWeaponSprite);

        _subWeaponFrontPivot = new Node2D
        {
            Name = "SubWeaponFrontPivot",
            ZIndex = 3,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        _rigRoot.AddChild(_subWeaponFrontPivot);

        _subWeaponFrontSprite = new Sprite2D
        {
            Name = "SubWeaponFrontSprite",
            Centered = false,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        _subWeaponFrontPivot.AddChild(_subWeaponFrontSprite);

        _weaponTrailSprite = new Sprite2D
        {
            Name = "WeaponTrailSprite",
            Texture = _trailTexture,
            Hframes = 2,
            Vframes = 1,
            Frame = 0,
            ZIndex = 5,
            Visible = false,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        _rigRoot.AddChild(_weaponTrailSprite);
    }

    public bool LoadClassParts(CharacterClassData classData)
    {
        EnsureHierarchy();
        CurrentClass = classData;

        Size = new Vector2I(classData.RigCanvasSize, classData.RigCanvasSize);
        _rigRoot.Position = new Vector2(classData.FootPivotPixel.X, classData.FootPivotPixel.Y);
        _bodySprite.Offset = new Vector2(-classData.FootPivotPixel.X, -classData.FootPivotPixel.Y);

        bool bodyExists = !string.IsNullOrEmpty(classData.PartsBodyPath) && ResourceLoader.Exists(classData.PartsBodyPath);
        if (!bodyExists)
        {
            HasPartsLoaded = false;
            return false;
        }

        Texture2D? bodyTex = ResourceLoader.Load<Texture2D>(classData.PartsBodyPath);
        if (bodyTex == null)
        {
            HasPartsLoaded = false;
            return false;
        }

        Texture2D? mainTex = !string.IsNullOrEmpty(classData.PartsMainWeaponPath) && ResourceLoader.Exists(classData.PartsMainWeaponPath)
            ? ResourceLoader.Load<Texture2D>(classData.PartsMainWeaponPath)
            : null;
        Texture2D? subTex = !string.IsNullOrEmpty(classData.PartsSubWeaponPath) && ResourceLoader.Exists(classData.PartsSubWeaponPath)
            ? ResourceLoader.Load<Texture2D>(classData.PartsSubWeaponPath)
            : null;

        _bodySprite.Texture = bodyTex;
        _mainWeaponSprite.Texture = mainTex;
        _mainWeaponSprite.Offset = new Vector2(classData.MainWeaponSpriteOffset.X, classData.MainWeaponSpriteOffset.Y);
        _mainWeaponSprite.Visible = mainTex != null;

        if (classData.SubWeaponBehindBody)
        {
            _subWeaponBackSprite.Texture = subTex;
            _subWeaponBackSprite.Offset = new Vector2(classData.SubWeaponSpriteOffset.X, classData.SubWeaponSpriteOffset.Y);
            _subWeaponBackSprite.Visible = subTex != null;
            _subWeaponFrontSprite.Texture = null;
            _subWeaponFrontSprite.Visible = false;
        }
        else
        {
            _subWeaponFrontSprite.Texture = subTex;
            _subWeaponFrontSprite.Offset = new Vector2(classData.SubWeaponSpriteOffset.X, classData.SubWeaponSpriteOffset.Y);
            _subWeaponFrontSprite.Visible = subTex != null;
            _subWeaponBackSprite.Texture = null;
            _subWeaponBackSprite.Visible = false;
        }

        _weaponTrailSprite.Modulate = new Color(
            classData.WeaponTrailColor.R * 1.25f,
            classData.WeaponTrailColor.G * 1.25f,
            classData.WeaponTrailColor.B * 1.25f,
            0.95f);
        _weaponTrailSprite.Position = new Vector2(classData.WeaponTrailOffset.X, classData.WeaponTrailOffset.Y);
        _weaponTrailSprite.Visible = false;

        HasPartsLoaded = true;
        _locoStepIndex = 0;
        _locoStepTimer = 0.0f;
        ApplyPose(EvaluateCurrentPose());
        return true;
    }

    public void SetHitstopped(bool hitstopped)
    {
        _isHitstopped = hitstopped;
    }

    public void TriggerAction(PixelRigActionKind kind, float duration = DefaultAttackDuration, int multiSlashCount = 1)
    {
        _actionKind = kind;
        _actionElapsed = 0.0f;
        _actionDuration = Mathf.Max(0.20f, duration);
        _multiSlashCount = Math.Max(1, multiSlashCount);
        ApplyPose(EvaluateCurrentPose());
    }

    public void AdvanceAnimation(float dt, PixelRigLocomotionState state)
    {
        if (!HasPartsLoaded || _isHitstopped) return;

        if (_actionKind != PixelRigActionKind.None)
        {
            _actionElapsed += dt;
            if (_actionElapsed >= _actionDuration)
            {
                _actionKind = PixelRigActionKind.None;
                _actionElapsed = 0.0f;
            }
            ApplyPose(EvaluateCurrentPose());
            return;
        }

        if (state != _locoState)
        {
            _locoState = state;
            _locoStepIndex = 0;
            _locoStepTimer = 0.0f;
            ApplyPose(EvaluateCurrentPose());
            return;
        }

        float fps = state switch
        {
            PixelRigLocomotionState.Idle => 6.0f,
            PixelRigLocomotionState.Walk => 10.0f,
            PixelRigLocomotionState.Run => 12.0f,
            PixelRigLocomotionState.Dash => 12.0f,
            _ => 8.0f,
        };

        float interval = 1.0f / fps;
        _locoStepTimer += dt;
        if (_locoStepTimer >= interval)
        {
            int steps = (int)(_locoStepTimer / interval);
            _locoStepTimer -= steps * interval;
            _locoStepIndex = (_locoStepIndex + steps) % 12;
            ApplyPose(EvaluateCurrentPose());
        }
    }

    /// <summary>Captures a frozen CPU Image snapshot of the SubViewport for solid-silhouette dash afterimages.</summary>
    public Image? CaptureSnapshotImage()
    {
        ViewportTexture? vpTex = GetTexture();
        return vpTex?.GetImage();
    }

    private RigPose EvaluateCurrentPose()
    {
        if (_actionKind != PixelRigActionKind.None)
        {
            return EvaluateActionPose();
        }
        return EvaluateLocomotionPose();
    }

    private RigPose EvaluateLocomotionPose()
    {
        string id = CurrentClass.Id;
        int f = _locoStepIndex;

        switch (_locoState)
        {
            case PixelRigLocomotionState.Idle:
            {
                // 6fps slow stepped breathing (body 1px) + continuous living companion/tail motion!
                int bodyDy = (f % 6 is 2 or 3) ? -1 : 0;
                int mainDy = (f % 6 is 3 or 4) ? -1 : 0;
                float mainRot = (f % 6) switch { 1 => -2.0f, 2 => -4.0f, 3 => -3.0f, 4 => -1.0f, _ => 0.0f };

                int subDx = 0;
                int subDy = 0;
                float subRot = 0.0f;
                if (id == CharacterClassCatalog.PriestId)
                {
                    // Dove hovers gently above outstretched hand
                    subDy = (f % 4) switch { 0 => 0, 1 => -2, 2 => -3, _ => -1 };
                    subRot = (f % 4) switch { 1 => 6.0f, 2 => 8.0f, 3 => -4.0f, _ => 0.0f };
                }
                else if (id == CharacterClassCatalog.FireElementalistId)
                {
                    // Fire spirit bobs & dances continuously
                    subDy = (f % 4) switch { 0 => 0, 1 => -3, 2 => -4, _ => -1 };
                    subDx = (f % 4 == 2) ? 1 : 0;
                    subRot = (f % 4) switch { 1 => -8.0f, 2 => 6.0f, 3 => -4.0f, _ => 2.0f };
                }
                else if (id == CharacterClassCatalog.FlameRogueId)
                {
                    // Foxfire tail swishes continuously in stepped arcs
                    subRot = (f % 6) switch { 0 => 0.0f, 1 => 5.0f, 2 => 9.0f, 3 => 5.0f, 4 => -4.0f, _ => -7.0f };
                    subDy = (f % 6 is 2 or 3) ? -1 : 0;
                }
                else
                {
                    subDy = bodyDy;
                    subRot = (f % 6 is 2 or 3) ? 2.0f : 0.0f;
                }

                return new RigPose
                {
                    BodyDy = bodyDy,
                    MainDy = mainDy,
                    MainRotDeg = mainRot,
                    SubDx = subDx,
                    SubDy = subDy,
                    SubRotDeg = subRot,
                };
            }

            case PixelRigLocomotionState.Walk:
            case PixelRigLocomotionState.Run:
            {
                bool running = _locoState == PixelRigLocomotionState.Run;
                int s = f % 4;
                int bodyDy = (s is 1 or 3) ? (running ? -2 : -1) : 0;
                int bodyDx = s switch { 0 => -1, 2 => 1, _ => 0 };
                float mainSwing = s switch
                {
                    0 => running ? -9.0f : -5.0f,
                    1 => running ? 4.0f : 2.0f,
                    2 => running ? 10.0f : 6.0f,
                    _ => running ? -4.0f : -2.0f,
                };
                int mainDx = s switch { 0 => -1, 2 => 1, _ => 0 };

                float subSwing = id == CharacterClassCatalog.FlameRogueId
                    ? (s switch { 0 => -10.0f, 1 => 4.0f, 2 => 14.0f, _ => 2.0f })
                    : (s switch { 0 => 6.0f, 1 => -3.0f, 2 => -8.0f, _ => 3.0f });
                int subDy = (id == CharacterClassCatalog.PriestId || id == CharacterClassCatalog.FireElementalistId)
                    ? (s is 1 or 3 ? -4 : -1)
                    : bodyDy;

                return new RigPose
                {
                    BodyDx = bodyDx,
                    BodyDy = bodyDy,
                    MainDx = mainDx,
                    MainDy = bodyDy,
                    MainRotDeg = mainSwing,
                    SubDx = -bodyDx,
                    SubDy = subDy,
                    SubRotDeg = subSwing,
                };
            }

            case PixelRigLocomotionState.AirborneUp:
                return new RigPose
                {
                    BodyDy = -2,
                    MainDy = -1,
                    MainRotDeg = -14.0f,
                    SubDy = 1,
                    SubRotDeg = 14.0f,
                };

            case PixelRigLocomotionState.AirborneDown:
                return new RigPose
                {
                    BodyDy = 0,
                    MainDy = -2,
                    MainRotDeg = 12.0f,
                    SubDy = -2,
                    SubRotDeg = -10.0f,
                };

            case PixelRigLocomotionState.Dash:
            {
                int pulse = f % 2;
                return new RigPose
                {
                    BodyDx = -4 - pulse,
                    BodyDy = -1,
                    MainDx = 4,
                    MainDy = -1,
                    MainRotDeg = id == CharacterClassCatalog.PaladinId ? -48.0f : -22.0f,
                    SubDx = 4 + pulse,
                    SubDy = -2,
                    SubRotDeg = id == CharacterClassCatalog.FlameRogueId ? 24.0f : 14.0f,
                };
            }

            default:
                return default;
        }
    }

    private RigPose EvaluateActionPose()
    {
        string id = CurrentClass.Id;

        if (_actionKind == PixelRigActionKind.SkillGuard)
        {
            return EvaluateGuardPose(id);
        }

        if (_actionKind == PixelRigActionKind.SkillMultiSlash && _multiSlashCount > 1)
        {
            return EvaluateMultiSlashPose(id);
        }

        // Standard 4-step attack timeline:
        // [0.00 .. 0.08s] Windup -> [0.08 .. 0.14s] Strike Peak (trail f0) -> [0.14 .. 0.18s] Follow-through (trail f1) -> [0.18 .. 0.30s] Recover
        float t = _actionElapsed;
        int phase;
        if (t < WindupDuration) phase = 0; // Windup
        else if (t < WindupDuration + ActiveStrikeDuration * 0.6f) phase = 1; // Active Peak
        else if (t < WindupDuration + ActiveStrikeDuration) phase = 2; // Active Follow-through
        else if (t < _actionDuration * 0.80f) phase = 3; // Early Recover
        else phase = 4; // Late Recover

        return EvaluateSingleClassAttack(id, phase);
    }

    private RigPose EvaluateSingleClassAttack(string id, int phase)
    {
        switch (id)
        {
            case CharacterClassCatalog.PaladinId:
                // Sword windup back (-75 deg) -> fast forward high-arc slash (+65 -> +115 deg) with sword sweeping in front of shield!
                return phase switch
                {
                    0 => new RigPose { BodyDx = 2, BodyDy = 1, MainDx = 5, MainDy = -4, MainRotDeg = -75.0f, SubDx = 2, SubDy = 0, SubRotDeg = 8.0f },
                    1 => new RigPose { BodyDx = -4, BodyDy = -1, MainDx = -18, MainDy = -6, MainRotDeg = 68.0f, SubDx = 4, SubDy = 1, SubRotDeg = 12.0f, MainAboveSub = true, ShowTrail = true, TrailFrame = 0, TrailRotDeg = 0.0f },
                    2 => new RigPose { BodyDx = -3, BodyDy = 0, MainDx = -14, MainDy = -10, MainRotDeg = 115.0f, SubDx = 3, SubDy = 0, SubRotDeg = 8.0f, MainAboveSub = true, ShowTrail = true, TrailFrame = 1, TrailRotDeg = 10.0f },
                    3 => new RigPose { BodyDx = -1, BodyDy = 0, MainDx = -6, MainDy = -3, MainRotDeg = 35.0f, SubDx = 1, SubDy = 0, SubRotDeg = 3.0f, MainAboveSub = true },
                    _ => new RigPose { BodyDx = 0, BodyDy = 0, MainDx = -2, MainDy = 0, MainRotDeg = 10.0f },
                };

            case CharacterClassCatalog.PriestId:
                // Staff raised overhead (-25 deg, y -6px) -> forward slam + white dove swoops across overhead forward!
                return phase switch
                {
                    0 => new RigPose { BodyDx = 1, BodyDy = 0, MainDx = 2, MainDy = -6, MainRotDeg = -25.0f, SubDx = 4, SubDy = -6, SubRotDeg = 14.0f },
                    1 => new RigPose { BodyDx = -3, BodyDy = -1, MainDx = -6, MainDy = 2, MainRotDeg = 28.0f, SubDx = -38, SubDy = -12, SubRotDeg = -18.0f },
                    2 => new RigPose { BodyDx = -2, BodyDy = 0, MainDx = -4, MainDy = 1, MainRotDeg = 20.0f, SubDx = -30, SubDy = -14, SubRotDeg = -12.0f },
                    3 => new RigPose { BodyDx = -1, BodyDy = 0, MainDx = -2, MainDy = 0, MainRotDeg = 8.0f, SubDx = -12, SubDy = -6, SubRotDeg = -4.0f },
                    _ => new RigPose { SubDx = -2, SubDy = -2 },
                };

            case CharacterClassCatalog.ArcherId:
                // Aim forward (+4px -> -4 in native-left) -> crisp bow recoil backward (-5px -> +5 in native-left, -12 deg upward kick)
                return phase switch
                {
                    0 => new RigPose { BodyDx = -1, BodyDy = 0, MainDx = -4, MainDy = 0, MainRotDeg = 0.0f, SubDx = -1, SubDy = 0, SubRotDeg = 4.0f },
                    1 => new RigPose { BodyDx = 2, BodyDy = -1, MainDx = 5, MainDy = -1, MainRotDeg = 12.0f, SubDx = 2, SubDy = -2, SubRotDeg = -12.0f },
                    2 => new RigPose { BodyDx = 1, BodyDy = 0, MainDx = 4, MainDy = 0, MainRotDeg = 8.0f, SubDx = 1, SubDy = -1, SubRotDeg = -6.0f },
                    3 => new RigPose { BodyDx = 0, BodyDy = 0, MainDx = 2, MainDy = 0, MainRotDeg = 3.0f },
                    _ => default,
                };

            case CharacterClassCatalog.FireElementalistId:
                // Spellbook floats & tilts (y -4px) + fire spirit surges dramatically forward past body then returns!
                return phase switch
                {
                    0 => new RigPose { BodyDx = 1, BodyDy = 0, MainDx = 0, MainDy = -4, MainRotDeg = -14.0f, SubDx = 4, SubDy = -4, SubRotDeg = -12.0f },
                    1 => new RigPose { BodyDx = -2, BodyDy = -1, MainDx = -3, MainDy = -5, MainRotDeg = 16.0f, SubDx = -46, SubDy = -8, SubRotDeg = 20.0f },
                    2 => new RigPose { BodyDx = -1, BodyDy = 0, MainDx = -2, MainDy = -4, MainRotDeg = 10.0f, SubDx = -36, SubDy = -6, SubRotDeg = 14.0f },
                    3 => new RigPose { BodyDx = 0, BodyDy = 0, MainDx = -1, MainDy = -2, MainRotDeg = 4.0f, SubDx = -14, SubDy = -2, SubRotDeg = 4.0f },
                    _ => default,
                };

            case CharacterClassCatalog.FlameRogueId:
            default:
                // Iaido draw: crouch & grip hilt -> blazing +135 deg forward katana flash + sakura smear + foxfire tail whip -> sheathe!
                return phase switch
                {
                    0 => new RigPose { BodyDx = 2, BodyDy = 3, MainDx = 3, MainDy = 2, MainRotDeg = -14.0f, SubDx = 2, SubDy = 2, SubRotDeg = -14.0f },
                    1 => new RigPose { BodyDx = -5, BodyDy = -1, MainDx = -8, MainDy = -3, MainRotDeg = 135.0f, SubDx = 4, SubDy = -4, SubRotDeg = 26.0f, MainAboveSub = true, ShowTrail = true, TrailFrame = 0, TrailRotDeg = -6.0f },
                    2 => new RigPose { BodyDx = -4, BodyDy = 0, MainDx = -6, MainDy = -2, MainRotDeg = 122.0f, SubDx = 3, SubDy = -3, SubRotDeg = 18.0f, MainAboveSub = true, ShowTrail = true, TrailFrame = 1, TrailRotDeg = 4.0f },
                    3 => new RigPose { BodyDx = -1, BodyDy = 0, MainDx = -2, MainDy = 0, MainRotDeg = 32.0f, SubDx = 1, SubDy = -1, SubRotDeg = 6.0f },
                    _ => new RigPose { BodyDx = 0, BodyDy = 0, MainRotDeg = 8.0f },
                };
        }
    }

    private RigPose EvaluateMultiSlashPose(string id)
    {
        // Windup 0.08s first, then rapid alternating 2~3 slashes across remaining duration!
        if (_actionElapsed < WindupDuration)
        {
            return EvaluateSingleClassAttack(id, 0);
        }

        float activeSpan = Mathf.Max(0.16f, _actionDuration - WindupDuration);
        float rel = _actionElapsed - WindupDuration;
        if (rel >= activeSpan * 0.86f)
        {
            return EvaluateSingleClassAttack(id, 3);
        }

        float cycleDur = (activeSpan * 0.86f) / Math.Max(2, _multiSlashCount);
        int slashIdx = (int)(rel / Mathf.Max(0.05f, cycleDur));
        float slashT = (rel % Mathf.Max(0.05f, cycleDur)) / Mathf.Max(0.05f, cycleDur);

        bool backhand = (slashIdx % 2 == 1);
        if (id == CharacterClassCatalog.PaladinId)
        {
            if (slashT < 0.25f) return EvaluateSingleClassAttack(id, 0);
            return backhand
                ? new RigPose { BodyDx = -3, BodyDy = -1, MainDx = -14, MainDy = -10, MainRotDeg = 115.0f, SubDx = 3, SubDy = 0, SubRotDeg = 10.0f, MainAboveSub = true, ShowTrail = true, TrailFrame = slashT < 0.65f ? 0 : 1, TrailRotDeg = 18.0f }
                : new RigPose { BodyDx = -4, BodyDy = -1, MainDx = -18, MainDy = -5, MainRotDeg = 65.0f, SubDx = 4, SubDy = 1, SubRotDeg = 12.0f, MainAboveSub = true, ShowTrail = true, TrailFrame = slashT < 0.65f ? 0 : 1, TrailRotDeg = -8.0f };
        }

        if (id == CharacterClassCatalog.FlameRogueId)
        {
            if (slashT < 0.22f) return EvaluateSingleClassAttack(id, 0);
            return backhand
                ? new RigPose { BodyDx = -4, BodyDy = -2, MainDx = -7, MainDy = -5, MainRotDeg = 148.0f, SubDx = 5, SubDy = -5, SubRotDeg = 30.0f, MainAboveSub = true, ShowTrail = true, TrailFrame = slashT < 0.65f ? 0 : 1, TrailRotDeg = 16.0f }
                : new RigPose { BodyDx = -5, BodyDy = -1, MainDx = -8, MainDy = -3, MainRotDeg = 135.0f, SubDx = 4, SubDy = -3, SubRotDeg = 22.0f, MainAboveSub = true, ShowTrail = true, TrailFrame = slashT < 0.65f ? 0 : 1, TrailRotDeg = -10.0f };
        }

        return EvaluateSingleClassAttack(id, slashT < 0.55f ? 1 : 2);
    }

    private RigPose EvaluateGuardPose(string id)
    {
        float t = _actionElapsed;
        bool windup = t < WindupDuration;
        bool recover = t > _actionDuration - 0.10f;

        if (id == CharacterClassCatalog.PaladinId)
        {
            // Shield thrusts forward +6px (-6 in native-left) and tilts upright -10 deg to guard!
            if (windup) return new RigPose { BodyDx = 1, BodyDy = 1, MainDx = 3, MainDy = -1, MainRotDeg = -28.0f, SubDx = -2, SubDy = 0, SubRotDeg = -4.0f };
            if (recover) return new RigPose { SubDx = -2, SubDy = 0, SubRotDeg = -4.0f };
            return new RigPose { BodyDx = -1, BodyDy = 0, MainDx = 4, MainDy = -2, MainRotDeg = -45.0f, SubDx = -6, SubDy = -1, SubRotDeg = -10.0f };
        }

        if (id == CharacterClassCatalog.PriestId)
        {
            if (windup) return new RigPose { MainDy = -4, MainRotDeg = -18.0f, SubDy = -4 };
            return new RigPose { BodyDy = -1, MainDx = -2, MainDy = -6, MainRotDeg = -24.0f, SubDx = -6, SubDy = -6, SubRotDeg = -8.0f };
        }

        if (id == CharacterClassCatalog.FlameRogueId)
        {
            if (windup) return new RigPose { BodyDy = 2, MainRotDeg = -12.0f, SubRotDeg = -12.0f };
            return new RigPose { BodyDx = -2, BodyDy = 1, MainDx = -4, MainDy = -4, MainRotDeg = 95.0f, SubDx = 3, SubDy = -3, SubRotDeg = 18.0f };
        }

        // Archer / Fire Elementalist guard stance
        if (windup) return new RigPose { BodyDx = 1, MainDy = -3, MainRotDeg = -10.0f };
        return new RigPose { BodyDx = -1, MainDx = -3, MainDy = -4, MainRotDeg = -12.0f, SubDx = -6, SubDy = -4, SubRotDeg = 10.0f };
    }

    private void ApplyPose(RigPose pose)
    {
        if (!_hierarchyBuilt) return;

        // Strictly integer-snapped pixel coordinates (Mathf.Round) so every sprite stays razor-sharp!
        float bx = Mathf.Round(pose.BodyDx);
        float by = Mathf.Round(pose.BodyDy);
        _bodySprite.Position = new Vector2(bx, by);

        Vector2 mainBase = new Vector2(CurrentClass.MainWeaponAttachOffset.X, CurrentClass.MainWeaponAttachOffset.Y);
        _mainWeaponPivot.Position = new Vector2(
            Mathf.Round(mainBase.X + bx + pose.MainDx),
            Mathf.Round(mainBase.Y + by + pose.MainDy));
        _mainWeaponPivot.RotationDegrees = Mathf.Round(pose.MainRotDeg);
        _mainWeaponPivot.ZIndex = pose.MainAboveSub ? 4 : 2;

        Vector2 subBase = new Vector2(CurrentClass.SubWeaponAttachOffset.X, CurrentClass.SubWeaponAttachOffset.Y);
        Vector2 subPos = new Vector2(
            Mathf.Round(subBase.X + bx + pose.SubDx),
            Mathf.Round(subBase.Y + by + pose.SubDy));
        float subRot = Mathf.Round(pose.SubRotDeg);

        if (CurrentClass.SubWeaponBehindBody)
        {
            _subWeaponBackPivot.Position = subPos;
            _subWeaponBackPivot.RotationDegrees = subRot;
        }
        else
        {
            _subWeaponFrontPivot.Position = subPos;
            _subWeaponFrontPivot.RotationDegrees = subRot;
        }

        _weaponTrailSprite.Visible = pose.ShowTrail && _trailTexture != null;
        if (_weaponTrailSprite.Visible)
        {
            _weaponTrailSprite.Frame = pose.TrailFrame % 2;
            _weaponTrailSprite.Position = new Vector2(
                Mathf.Round(CurrentClass.WeaponTrailOffset.X + bx),
                Mathf.Round(CurrentClass.WeaponTrailOffset.Y + by));
            _weaponTrailSprite.RotationDegrees = Mathf.Round(pose.TrailRotDeg);
        }
    }
}
