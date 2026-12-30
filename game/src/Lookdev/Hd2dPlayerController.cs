#nullable enable
using System;
using Fronteris.Classes;
using Godot;

namespace Fronteris.Lookdev;

public partial class Hd2dPlayerController : CharacterBody3D
{
    public const int RowIdle = 0;
    public const int RowWalk = 1;
    public const int RowDash = 2;
    public const int RowAction = 3;

    public event Action<string, int>? OnAnimHitFrame;
    public event Action<string>? OnAnimStarted;

    [ExportGroup("Node References")]
    [Export] public Sprite3D? CharacterSprite { get; set; }
    [Export] public OmniLight3D? PlayerLantern { get; set; }
    [Export] public Decal? ContactShadow { get; set; }

    [ExportGroup("Movement")]
    [Export] public float WalkSpeed { get; set; } = 3.4f;
    [Export] public float SprintSpeed { get; set; } = 5.6f;
    [Export] public float Acceleration { get; set; } = 22.0f;
    [Export] public float JumpVelocity { get; set; } = 5.4f;
    [Export] public float Gravity { get; set; } = 16.0f;

    [ExportGroup("Stepped Pixel-Art Animation")]
    [Export] public float BaseSpriteScaleY { get; set; } = 1.18f; // Fixed quarter-view foreshortening compensation only
    [Export] public float BaseLanternEnergy { get; set; } = 0.95f;
    [Export] public float IdleFps { get; set; } = 6.0f;
    [Export] public float WalkFps { get; set; } = 10.0f;
    [Export] public float RunFps { get; set; } = 12.0f;
    [Export] public float DashFps { get; set; } = 12.0f;
    [Export] public float ActionFps { get; set; } = 12.0f;

    public bool LanternEnabled { get; private set; } = true;
    public bool InputLocked { get; set; }
    public Vector2 ScriptedMoveInput { get; set; }
    public Vector3 FacingDirection { get; private set; } = Vector3.Right;
    public bool IsFacingRight { get; private set; } = true;
    public bool IsDashing => _dashTimeRemaining > 0.0f;
    public CharacterRenderMode RenderMode { get; private set; } = CharacterRenderMode.PartRig;
    public string RenderModeName => RenderMode.ToString();
    public bool UsingFullSheetAnims => RenderMode == CharacterRenderMode.FullSheetAnims;
    public bool UsingPartsRig => RenderMode == CharacterRenderMode.PartRig;
    public bool HasActiveNormalMap => _activeFullClip?.HasNormalMap ?? false;
    public ShaderMaterial? ActiveSpriteShaderMaterial => _spriteShaderMaterial;
    public Sprite3D? PixelBlobShadow => _pixelBlobShadow;
    public Hd2dPixelCharacterRig? PixelRig => _pixelRig;
    public CharacterAnimPlayer AnimPlayer => _animPlayer;
    public CharacterClassData CurrentClass { get; private set; } = CharacterClassCatalog.Default;

    public bool IsInActionPose => RenderMode switch
    {
        CharacterRenderMode.FullSheetAnims => _animPlayer.IsPlayingOneShotAction,
        CharacterRenderMode.PartRig => _pixelRig?.IsActionActive ?? false,
        _ => _actionTimeRemaining > 0.0f,
    };

    public string CurrentAnimName => RenderMode switch
    {
        CharacterRenderMode.FullSheetAnims => _animPlayer.CurrentAnimName,
        CharacterRenderMode.PartRig => _pixelRig?.CurrentDisplayAnimName ?? CharacterAnimKeys.Idle,
        _ => _currentRow switch
        {
            RowWalk => CharacterAnimKeys.Walk,
            RowDash => CharacterAnimKeys.Dash,
            RowAction => CharacterAnimKeys.Attack1,
            _ => CharacterAnimKeys.Idle,
        },
    };

    public int CurrentAnimFrame => RenderMode switch
    {
        CharacterRenderMode.FullSheetAnims => _animPlayer.CurrentFrame,
        CharacterRenderMode.PartRig => _pixelRig?.CurrentDisplayFrameIndex ?? 0,
        _ => _currentCol,
    };

    public int CurrentAnimFrameCount => RenderMode switch
    {
        CharacterRenderMode.FullSheetAnims => _animPlayer.CurrentFrameCount,
        CharacterRenderMode.PartRig => _pixelRig?.CurrentDisplayFrameCount ?? 1,
        _ => CurrentClass.SheetCols,
    };

    private readonly CharacterAnimPlayer _animPlayer = new();
    private Hd2dPixelCharacterRig? _pixelRig;
    private LoadedClassAnimSet? _loadedAnimSet;
    private LoadedClassAnimClip? _activeFullClip;
    private ShaderMaterial? _spriteShaderMaterial;
    private Sprite3D? _pixelBlobShadow;
    private bool _activeDefaultFacingRight;
    private float _lastGroundY;

    private Texture2D? _dustTexture;
    private float _lanternPresetScale = 1.0f;
    private float _lanternOffsetX = 0.36f;
    private float _flickerTime;
    private float _stepTimer;
    private int _currentRow = RowIdle;
    private int _currentCol;
    private bool _wasOnFloor = true;
    private bool _wasJumpKeyPressed;
    private Vector3 _dashVelocity;
    private float _dashTimeRemaining;
    private float _actionTimeRemaining;
    private float _actionTotalDuration = 0.30f;
    private float _flashTimeRemaining;
    private Color _flashModulate = Colors.White;
    private float _hitstopRemaining;
    private float _dustCooldown;

    public override void _Ready()
    {
        FloorMaxAngle = Mathf.DegToRad(52.0f);
        FloorSnapLength = 0.35f;
        FloorConstantSpeed = true;
        _lastGroundY = GlobalPosition.Y;

        _dustTexture = ResourceLoader.Load<Texture2D>("res://assets/vfx/pixel/vfx_pixel_dust.png");
        InitializePixelSpriteShader();
        EnsurePixelBlobShadow();

        _animPlayer.OnAnimHitFrame += HandleAnimHitFrame;
        _animPlayer.OnAnimStarted += HandleAnimStarted;

        EnsurePixelRig();

        if (PlayerLantern != null)
        {
            _lanternOffsetX = Mathf.Abs(PlayerLantern.Position.X);
            if (_lanternOffsetX < 0.05f)
            {
                _lanternOffsetX = 0.36f;
            }
            PlayerLantern.Visible = LanternEnabled;
        }

        ApplyCharacterClass(CharacterClassCatalog.Default, flash: false);
    }

    public override void _ExitTree()
    {
        _animPlayer.OnAnimHitFrame -= HandleAnimHitFrame;
        _animPlayer.OnAnimStarted -= HandleAnimStarted;
    }

    private void HandleAnimHitFrame(string animName, int frame)
    {
        OnAnimHitFrame?.Invoke(animName, frame);
    }

    private void HandleAnimStarted(string animName)
    {
        if (RenderMode == CharacterRenderMode.FullSheetAnims)
        {
            SyncFullSheetSprite();
        }
        OnAnimStarted?.Invoke(animName);
    }

    private void EnsurePixelRig()
    {
        if (_pixelRig != null && IsInstanceValid(_pixelRig))
        {
            return;
        }

        _pixelRig = GetNodeOrNull<Hd2dPixelCharacterRig>("PixelCharacterRig");
        if (_pixelRig == null)
        {
            _pixelRig = new Hd2dPixelCharacterRig { Name = "PixelCharacterRig" };
            AddChild(_pixelRig);
        }
        _pixelRig.EnsureHierarchy();
    }

    /// <summary>
    /// 3-tier automatic rendering priority on class load:
    /// 1) FullSheetAnims (anims/anims.json + at least idle strip PNG)
    /// 2) PartRig fallback (parts/ + SubViewport 2D rig)
    /// 3) LegacySheet fallback (4x4 sheet.png)
    /// </summary>
    public void ApplyCharacterClass(CharacterClassData classData, bool flash = true)
    {
        EnsurePixelRig();
        CurrentClass = classData;
        _loadedAnimSet = null;
        _activeFullClip = null;
        _animPlayer.Clear();

        if (CharacterSprite != null)
        {
            CharacterSprite.MaterialOverride = _spriteShaderMaterial;
        }

        // Priority 1: FullSheetAnims (anims/anims.json + valid idle strip PNG)
        if (ClassAnimManifestLoader.TryLoad(classData.AnimsDirPath, out LoadedClassAnimSet? animSet) && animSet != null)
        {
            RenderMode = CharacterRenderMode.FullSheetAnims;
            _loadedAnimSet = animSet;
            _activeDefaultFacingRight = animSet.Manifest.DefaultFacingRight;

            // Bypass SubViewport updates completely when rendering full-body sprite strips directly
            if (_pixelRig != null)
            {
                _pixelRig.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
            }

            _animPlayer.Load(animSet);
            ConfigureBaseSprite3D(classData.PixelSize, animSet.SpriteOffset);
            SyncFullSheetSprite();
        }
        // Priority 2: PartRig fallback (SubViewport 2D parts rig)
        else if (_pixelRig != null && _pixelRig.LoadClassParts(classData))
        {
            RenderMode = CharacterRenderMode.PartRig;
            _activeDefaultFacingRight = classData.DefaultFacingRight;
            _pixelRig.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;

            ConfigureBaseSprite3D(classData.PixelSize, classData.SpriteOffset);
            if (CharacterSprite != null)
            {
                Texture2D rigTex = _pixelRig.GetTexture();
                CharacterSprite.Texture = rigTex;
                CharacterSprite.Hframes = 1;
                CharacterSprite.Vframes = 1;
                CharacterSprite.Frame = 0;
                SyncSpriteShaderUniforms(rigTex, normalTex: null, hframes: 1, vframes: 1, frameIndex: 0);
            }
        }
        // Priority 3: LegacySheet fallback (4x4 sheet.png)
        else
        {
            RenderMode = CharacterRenderMode.LegacySheet;
            _activeDefaultFacingRight = classData.DefaultFacingRight;
            if (_pixelRig != null)
            {
                _pixelRig.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
            }

            ConfigureBaseSprite3D(classData.PixelSize, classData.SpriteOffset);
            if (CharacterSprite != null)
            {
                Texture2D? tex = ResourceLoader.Load<Texture2D>(classData.SpriteSheetPath);
                if (tex != null)
                {
                    CharacterSprite.Texture = tex;
                }
                CharacterSprite.Hframes = classData.SheetCols;
                CharacterSprite.Vframes = classData.SheetRows;
                CharacterSprite.FrameCoords = new Vector2I(_currentCol % classData.SheetCols, _currentRow);
                SyncSpriteShaderUniforms(
                    tex,
                    normalTex: null,
                    hframes: classData.SheetCols,
                    vframes: classData.SheetRows,
                    frameIndex: _currentRow * classData.SheetCols + (_currentCol % classData.SheetCols));
            }
        }

        if (PlayerLantern != null)
        {
            PlayerLantern.LightColor = classData.AuraLightColor;
        }

        ApplyFacingVisual(IsFacingRight);

        if (flash)
        {
            TriggerFlash(classData.AccentColor, 0.07f);
            SpawnPixelDust(GlobalPosition, 1);
        }
    }

    public void ReloadCurrentClass(bool flash = false)
    {
        ApplyCharacterClass(CurrentClass, flash);
    }

    private void ConfigureBaseSprite3D(float pixelSize, Vector2 offset)
    {
        if (CharacterSprite == null) return;

        CharacterSprite.PixelSize = pixelSize;
        CharacterSprite.Offset = offset;
        CharacterSprite.TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest;
        CharacterSprite.Shaded = true;
        CharacterSprite.AlphaCut = SpriteBase3D.AlphaCutMode.OpaquePrepass;
        // Fixed quarter-view compensation scale only — NEVER apply 60fps continuous squash/stretch!
        CharacterSprite.Scale = new Vector3(1.0f, BaseSpriteScaleY, 1.0f);
        CharacterSprite.Position = Vector3.Zero;
    }

    private void InitializePixelSpriteShader()
    {
        Shader? shader = ResourceLoader.Load<Shader>("res://assets/shaders/hd2d_pixel_sprite.gdshader");
        if (shader == null)
        {
            GD.PushWarning("[Hd2dPlayerController] Could not load hd2d_pixel_sprite.gdshader; falling back to default Sprite3D material.");
            return;
        }

        _spriteShaderMaterial = new ShaderMaterial { Shader = shader };
        _spriteShaderMaterial.SetShaderParameter("use_shader_atlas_uv", false);
        _spriteShaderMaterial.SetShaderParameter("light_energy_scale", 0.92f);
        _spriteShaderMaterial.SetShaderParameter("diffuse_soft_knee", 0.56f);
        _spriteShaderMaterial.SetShaderParameter("diffuse_max_clamp", 0.92f);
        _spriteShaderMaterial.SetShaderParameter("highlight_albedo_guard", 0.92f);
        _spriteShaderMaterial.SetShaderParameter("outline_luma_threshold", 0.14f);
        _spriteShaderMaterial.SetShaderParameter("outline_darkness_scale", 0.72f);
        _spriteShaderMaterial.SetShaderParameter("outline_light_damp", 0.32f);
        _spriteShaderMaterial.SetShaderParameter("hit_flash_amount", 0.0f);
        _spriteShaderMaterial.SetShaderParameter("hit_flash_color", Colors.White);
    }

    private void SyncSpriteShaderUniforms(Texture2D? albedoTex, Texture2D? normalTex, int hframes, int vframes, int frameIndex)
    {
        if (_spriteShaderMaterial == null || CharacterSprite == null) return;

        if (albedoTex != null)
        {
            _spriteShaderMaterial.SetShaderParameter("albedo_tex", albedoTex);
        }
        bool hasNormal = normalTex != null;
        _spriteShaderMaterial.SetShaderParameter("use_normal_map", hasNormal);
        if (normalTex != null)
        {
            _spriteShaderMaterial.SetShaderParameter("normal_tex", normalTex);
        }
        _spriteShaderMaterial.SetShaderParameter("hframes", Math.Max(1, hframes));
        _spriteShaderMaterial.SetShaderParameter("vframes", Math.Max(1, vframes));
        _spriteShaderMaterial.SetShaderParameter("frame_index", Math.Max(0, frameIndex));
        _spriteShaderMaterial.SetShaderParameter("flip_h", CharacterSprite.FlipH);
        CharacterSprite.MaterialOverride = _spriteShaderMaterial;
    }

    private void EnsurePixelBlobShadow()
    {
        // Hide the soft legacy Decal so our crisp 1x pixel-art contact oval grounds all 5 classes cleanly
        if (ContactShadow != null)
        {
            ContactShadow.Visible = false;
        }

        if (_pixelBlobShadow != null && IsInstanceValid(_pixelBlobShadow))
        {
            return;
        }

        const int texW = 32;
        const int texH = 16;
        Image img = Image.CreateEmpty(texW, texH, false, Image.Format.Rgba8);
        float cx = (texW - 1) * 0.5f;
        float cy = (texH - 1) * 0.5f;
        float rx = texW * 0.45f;
        float ry = texH * 0.44f;

        for (int y = 0; y < texH; y++)
        {
            for (int x = 0; x < texW; x++)
            {
                float nx = (x - cx) / rx;
                float ny = (y - cy) / ry;
                float d2 = nx * nx + ny * ny;
                if (d2 <= 0.62f)
                {
                    // Rich inner pixel oval core (deep dark navy-violet)
                    img.SetPixel(x, y, new Color(0.05f, 0.04f, 0.11f, 0.46f));
                }
                else if (d2 <= 1.0f)
                {
                    // Crisp 1-step softer outer pixel ring
                    img.SetPixel(x, y, new Color(0.06f, 0.05f, 0.13f, 0.25f));
                }
                else
                {
                    img.SetPixel(x, y, new Color(0.0f, 0.0f, 0.0f, 0.0f));
                }
            }
        }

        ImageTexture blobTex = ImageTexture.CreateFromImage(img);
        _pixelBlobShadow = new Sprite3D
        {
            Name = "PixelContactBlobShadow",
            Texture = blobTex,
            Axis = Vector3.Axis.Y,
            PixelSize = 0.022f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            Shaded = false,
            DoubleSided = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            NoDepthTest = false,
            RenderPriority = -2,
            Position = new Vector3(0.0f, 0.015f, 0.0f),
            Modulate = new Color(1.0f, 1.0f, 1.0f, 0.92f),
        };
        AddChild(_pixelBlobShadow);
    }

    private void SyncFullSheetSprite()
    {
        if (CharacterSprite == null || RenderMode != CharacterRenderMode.FullSheetAnims) return;

        LoadedClassAnimClip? clip = _animPlayer.CurrentClip;
        if (clip == null) return;

        bool clipChanged = !ReferenceEquals(_activeFullClip, clip);
        _activeFullClip = clip;

        if (clipChanged)
        {
            // DisplayTexture is CanvasTexture(DiffuseTexture, NormalTexture) when normalFile exists, else DiffuseTexture
            CharacterSprite.Texture = clip.DisplayTexture;
            CharacterSprite.Hframes = clip.FrameCount;
            CharacterSprite.Vframes = 1;
        }

        int clampedFrame = Mathf.Clamp(_animPlayer.CurrentFrame, 0, Math.Max(0, clip.FrameCount - 1));
        if (CharacterSprite.Frame != clampedFrame)
        {
            CharacterSprite.Frame = clampedFrame;
        }

        SyncSpriteShaderUniforms(clip.DiffuseTexture, clip.NormalTexture, clip.FrameCount, 1, clampedFrame);
    }

    public void ResetForMapTransition()
    {
        Velocity = Vector3.Zero;
        _dashTimeRemaining = 0.0f;
        _dashVelocity = Vector3.Zero;
        _lastGroundY = GlobalPosition.Y;
        UpdateContactShadow();
    }

    public Vector3 GetFocusWorldPosition()
    {
        return GlobalPosition + new Vector3(0.0f, 0.56f, 0.0f);
    }

    public Vector3 GetWeaponMuzzleWorldPosition()
    {
        float forwardPx = -CurrentClass.MuzzlePixelOffset.X;
        float upPx = -CurrentClass.MuzzlePixelOffset.Y;

        float forwardMeters = forwardPx * CurrentClass.PixelSize;
        float upMeters = upPx * CurrentClass.PixelSize * BaseSpriteScaleY;

        Vector3 dir = new Vector3(FacingDirection.X, 0.0f, FacingDirection.Z);
        if (dir.LengthSquared() < 0.001f)
        {
            dir = IsFacingRight ? Vector3.Right : Vector3.Left;
        }
        dir = dir.Normalized();

        return GlobalPosition + dir * forwardMeters + new Vector3(0.0f, upMeters, 0.0f);
    }

    /// <summary>
    /// Captures a frozen afterimage frame for Dash ghosts:
    /// - FullSheetAnims: zero-copy AtlasTexture slicing the exact strip frame region (no ViewportTexture readback!)
    /// - PartRig: frozen ImageTexture snapshot from SubViewport
    /// - LegacySheet: sprite texture with current FrameCoords
    /// </summary>
    public bool TryCaptureAfterimageFrame(out Texture2D? frozenTexture, out bool useSingleQuad)
    {
        if (RenderMode == CharacterRenderMode.FullSheetAnims)
        {
            AtlasTexture? atlas = _animPlayer.CreateCurrentFrameAtlasTexture();
            if (atlas != null)
            {
                frozenTexture = atlas;
                useSingleQuad = true;
                return true;
            }
        }

        if (RenderMode == CharacterRenderMode.PartRig && _pixelRig != null)
        {
            Image? img = _pixelRig.CaptureSnapshotImage();
            if (img != null && !img.IsEmpty())
            {
                frozenTexture = ImageTexture.CreateFromImage(img);
                useSingleQuad = true;
                return true;
            }
        }

        frozenTexture = CharacterSprite?.Texture;
        useSingleQuad = false;
        return frozenTexture != null;
    }

    public Texture2D? CaptureRigSnapshotTexture()
    {
        TryCaptureAfterimageFrame(out Texture2D? tex, out _);
        return tex;
    }

    public bool HasFullSheetAnimWithHitFrames(string animName)
    {
        return RenderMode == CharacterRenderMode.FullSheetAnims && _animPlayer.HasAnimWithHitFrames(animName);
    }

    public bool IsInFullSheetAttack1ComboWindow()
    {
        if (RenderMode != CharacterRenderMode.FullSheetAnims) return false;
        if (!string.Equals(_animPlayer.CurrentAnimName, CharacterAnimKeys.Attack1, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        int windowStart = Math.Max(0, _animPlayer.CurrentFrameCount - 3);
        return _animPlayer.CurrentFrame >= windowStart;
    }

    public BasicAttackRequestResult RequestFullSheetBasicAttack()
    {
        if (RenderMode != CharacterRenderMode.FullSheetAnims)
        {
            return BasicAttackRequestResult.Ignored;
        }

        BasicAttackRequestResult result = _animPlayer.RequestBasicAttack();
        if (result == BasicAttackRequestResult.StartedAttack1)
        {
            SyncFullSheetSprite();
        }
        return result;
    }

    public bool PlayFullSheetAction(string animName, params string[] fallbacks)
    {
        if (RenderMode != CharacterRenderMode.FullSheetAnims) return false;

        bool started = _animPlayer.PlayOneShotAction(animName, fallbacks);
        if (started)
        {
            SyncFullSheetSprite();
        }
        return started;
    }

    public void TriggerHurt()
    {
        if (RenderMode == CharacterRenderMode.FullSheetAnims)
        {
            PlayFullSheetAction(CharacterAnimKeys.Hurt);
        }
        TriggerFlash(Colors.White, 0.08f);
    }

    public void SetLanternEnabled(bool enabled)
    {
        LanternEnabled = enabled;
        if (PlayerLantern != null)
        {
            PlayerLantern.Visible = LanternEnabled;
        }
    }

    public void ToggleLantern()
    {
        SetLanternEnabled(!LanternEnabled);
    }

    public void SetLanternPresetMultiplier(float multiplier)
    {
        _lanternPresetScale = Mathf.Max(0.1f, multiplier);
    }

    public void SetFacingDirectionForDemo(Vector3 dir)
    {
        Vector3 flat = new(dir.X, 0.0f, dir.Z);
        if (flat.LengthSquared() < 0.0001f) return;
        FacingDirection = flat.Normalized();
        if (Mathf.Abs(FacingDirection.X) > 0.05f)
        {
            ApplyFacingVisual(FacingDirection.X > 0.0f);
        }
    }

    public void TriggerHitstop(float duration)
    {
        _hitstopRemaining = Mathf.Max(_hitstopRemaining, duration);
        _pixelRig?.SetHitstopped(_hitstopRemaining > 0.0f);
    }

    public void TriggerFlash(Color color, float duration = 0.06f)
    {
        _flashTimeRemaining = Mathf.Max(_flashTimeRemaining, duration);
        _flashModulate = new Color(
            Mathf.Clamp(Mathf.Lerp(1.0f, color.R, 0.55f), 0.0f, 1.0f),
            Mathf.Clamp(Mathf.Lerp(1.0f, color.G, 0.55f), 0.0f, 1.0f),
            Mathf.Clamp(Mathf.Lerp(1.0f, color.B, 0.55f), 0.0f, 1.0f),
            1.0f
        );
        if (_spriteShaderMaterial != null)
        {
            _spriteShaderMaterial.SetShaderParameter("hit_flash_color", _flashModulate);
            _spriteShaderMaterial.SetShaderParameter("hit_flash_amount", 0.85f);
        }
        else if (CharacterSprite != null)
        {
            CharacterSprite.Modulate = _flashModulate * 1.6f;
        }
    }

    public void PlayBasicAttackPose(float duration = Hd2dPixelCharacterRig.DefaultAttackDuration)
    {
        if (RenderMode == CharacterRenderMode.FullSheetAnims)
        {
            RequestFullSheetBasicAttack();
            return;
        }
        if (RenderMode == CharacterRenderMode.PartRig && _pixelRig != null)
        {
            _pixelRig.TriggerAction(PixelRigActionKind.BasicAttack, duration, multiSlashCount: 1);
            return;
        }
        PlayFallbackActionPose(duration);
    }

    public void PlaySkillSlashPose(float duration = 0.42f, int slashCount = 2)
    {
        if (RenderMode == CharacterRenderMode.FullSheetAnims)
        {
            PlayFullSheetAction(CharacterAnimKeys.SkillQ, CharacterAnimKeys.Attack1);
            TriggerFlash(CurrentClass.AccentColor, 0.055f);
            return;
        }
        if (RenderMode == CharacterRenderMode.PartRig && _pixelRig != null)
        {
            PixelRigActionKind kind = slashCount > 1
                ? PixelRigActionKind.SkillMultiSlash
                : PixelRigActionKind.BasicAttack;
            _pixelRig.TriggerAction(kind, duration, multiSlashCount: slashCount);
            TriggerFlash(CurrentClass.AccentColor, 0.055f);
            return;
        }
        PlayFallbackActionPose(duration);
    }

    public void PlayGuardPose(float duration = 0.55f)
    {
        if (RenderMode == CharacterRenderMode.FullSheetAnims)
        {
            PlayFullSheetAction(CharacterAnimKeys.SkillR, CharacterAnimKeys.Idle);
            TriggerFlash(new Color(1.0f, 0.90f, 0.48f, 1.0f), 0.06f);
            return;
        }
        if (RenderMode == CharacterRenderMode.PartRig && _pixelRig != null)
        {
            _pixelRig.TriggerAction(PixelRigActionKind.SkillGuard, duration, multiSlashCount: 1);
            TriggerFlash(new Color(1.0f, 0.90f, 0.48f, 1.0f), 0.06f);
            return;
        }
        PlayFallbackActionPose(duration);
    }

    public void PlayActionPose(float duration = 0.34f)
    {
        PlaySkillSlashPose(duration, slashCount: 1);
    }

    private void PlayFallbackActionPose(float duration)
    {
        _actionTotalDuration = Mathf.Max(0.18f, duration);
        _actionTimeRemaining = _actionTotalDuration;
        _currentRow = RowAction;
        _currentCol = 0;
        _stepTimer = 0.0f;
        ApplyFallbackFrameCoords();
        TriggerFlash(Colors.White, 0.055f);
    }

    public void StartDashOverride(Vector3 direction, float distance, float duration)
    {
        Vector3 flatDir = new Vector3(direction.X, 0.0f, direction.Z);
        if (flatDir.LengthSquared() < 0.0001f)
        {
            flatDir = FacingDirection;
        }
        flatDir = flatDir.Normalized();
        FacingDirection = flatDir;

        float safeDuration = Mathf.Max(0.06f, duration);
        // Smooth deceleration tail in final 0.08s keeps dash -> landing -> idle feeling crisp instead of abruptly chopping off!
        float decelTail = Mathf.Min(0.08f, safeDuration * 0.30f);
        float avgSpeedFactor = (safeDuration - decelTail) / safeDuration + (decelTail / safeDuration) * 0.62f;
        _dashVelocity = flatDir * (distance / (safeDuration * Mathf.Max(0.35f, avgSpeedFactor)));
        _dashTimeRemaining = safeDuration;

        if (Mathf.Abs(flatDir.X) > 0.05f)
        {
            ApplyFacingVisual(flatDir.X > 0.0f);
        }

        if (RenderMode == CharacterRenderMode.FullSheetAnims)
        {
            // Immediately reflect dash animation before afterimages capture frame
            _animPlayer.Update(0.0f, isMoving: true, isSprinting: true, onFloor: IsOnFloor(), velocityY: Velocity.Y, isDashing: true, hasAnyUserInput: true);
            SyncFullSheetSprite();
        }

        SpawnPixelDust(GlobalPosition, 2);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        // Safe non-blocking hitstop: freezes character & animation pose briefly, auto-recovers
        if (_hitstopRemaining > 0.0f)
        {
            _hitstopRemaining = Mathf.Max(0.0f, _hitstopRemaining - dt);
            _pixelRig?.SetHitstopped(_hitstopRemaining > 0.0f);
            UpdateFlash(dt);
            return;
        }
        _pixelRig?.SetHitstopped(false);

        Vector3 velocity = Velocity;

        float inputX = 0.0f;
        float inputZ = 0.0f;
        if (!InputLocked)
        {
            if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) inputX -= 1.0f;
            if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) inputX += 1.0f;
            if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) inputZ -= 1.0f;
            if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) inputZ += 1.0f;
            if (Mathf.Abs(inputX) < 0.01f && Mathf.Abs(inputZ) < 0.01f && ScriptedMoveInput.LengthSquared() > 0.001f)
            {
                inputX = ScriptedMoveInput.X;
                inputZ = ScriptedMoveInput.Y;
            }
        }

        bool hasRawMoveInput = Mathf.Abs(inputX) > 0.01f || Mathf.Abs(inputZ) > 0.01f;
        bool moveAllowed = RenderMode != CharacterRenderMode.FullSheetAnims || _animPlayer.IsMovementAllowed;

        Vector3 moveDir = moveAllowed ? new Vector3(inputX, 0.0f, inputZ) : Vector3.Zero;
        if (moveDir.LengthSquared() > 1.0f)
        {
            moveDir = moveDir.Normalized();
        }
        if (moveDir.LengthSquared() > 0.01f)
        {
            FacingDirection = moveDir.Normalized();
            if (Mathf.Abs(moveDir.X) > 0.05f)
            {
                ApplyFacingVisual(moveDir.X > 0.0f);
            }
        }

        bool isSprinting = !InputLocked && Input.IsKeyPressed(Key.Shift);
        if (_dashTimeRemaining > 0.0f)
        {
            _dashTimeRemaining = Mathf.Max(0.0f, _dashTimeRemaining - dt);
            float ease = _dashTimeRemaining < 0.08f
                ? Mathf.Lerp(0.24f, 1.0f, _dashTimeRemaining / 0.08f)
                : 1.0f;
            velocity.X = _dashVelocity.X * ease;
            velocity.Z = _dashVelocity.Z * ease;
        }
        else
        {
            float targetSpeed = isSprinting ? SprintSpeed : WalkSpeed;
            float blend = 1.0f - Mathf.Exp(-Acceleration * dt);
            velocity.X = Mathf.Lerp(velocity.X, moveDir.X * targetSpeed, blend);
            velocity.Z = Mathf.Lerp(velocity.Z, moveDir.Z * targetSpeed, blend);
        }

        bool onFloor = IsOnFloor();
        if (!onFloor)
        {
            velocity.Y -= Gravity * dt;
        }

        bool jumpKeyDown = !InputLocked && Input.IsKeyPressed(Key.Space);
        bool jumpedThisFrame = jumpKeyDown && !_wasJumpKeyPressed && onFloor && moveAllowed;
        if (jumpedThisFrame)
        {
            velocity.Y = JumpVelocity;
            SpawnPixelDust(GlobalPosition, 1);
        }
        _wasJumpKeyPressed = jumpKeyDown;

        Velocity = velocity;
        MoveAndSlide();

        bool nowOnFloor = IsOnFloor();
        if (!_wasOnFloor && nowOnFloor)
        {
            SpawnPixelDust(GlobalPosition, 2);
            if (RenderMode == CharacterRenderMode.FullSheetAnims)
            {
                _animPlayer.NotifyLanded();
            }
        }
        _wasOnFloor = nowOnFloor;

        float horizSpeed = new Vector2(Velocity.X, Velocity.Z).Length();
        bool isMoving = moveDir.LengthSquared() > 0.01f && horizSpeed > 0.25f;

        if (_dustCooldown > 0.0f)
        {
            _dustCooldown -= dt;
        }
        if (nowOnFloor && ((isMoving && isSprinting) || IsDashing) && _dustCooldown <= 0.0f)
        {
            SpawnPixelDust(GlobalPosition - FacingDirection * 0.20f, 1);
            _dustCooldown = IsDashing ? 0.08f : 0.22f;
        }

        if (RenderMode == CharacterRenderMode.FullSheetAnims)
        {
            UpdateFullSheetAnimation(dt, isMoving, isSprinting, nowOnFloor, hasRawMoveInput || jumpedThisFrame);
        }
        else if (RenderMode == CharacterRenderMode.PartRig && _pixelRig != null)
        {
            UpdatePartsRigAnimation(dt, isMoving, isSprinting, nowOnFloor);
        }
        else
        {
            UpdateFallbackSheetAnimation(dt, isMoving, isSprinting, nowOnFloor);
        }

        UpdateFlash(dt);
        UpdateLanternFlicker(dt);
        UpdateContactShadow();
    }

    private void UpdateFullSheetAnimation(float dt, bool isMoving, bool isSprinting, bool onFloor, bool hasAnyUserInput)
    {
        if (CharacterSprite != null)
        {
            // Strict fixed scale — ZERO 60fps continuous bounce/stretch!
            CharacterSprite.Scale = new Vector3(1.0f, BaseSpriteScaleY, 1.0f);
            CharacterSprite.Position = Vector3.Zero;
        }

        _animPlayer.Update(dt, isMoving, isSprinting, onFloor, Velocity.Y, IsDashing, hasAnyUserInput);
        SyncFullSheetSprite();
    }

    private void UpdatePartsRigAnimation(float dt, bool isMoving, bool isSprinting, bool onFloor)
    {
        if (CharacterSprite != null)
        {
            CharacterSprite.Scale = new Vector3(1.0f, BaseSpriteScaleY, 1.0f);
            CharacterSprite.Position = Vector3.Zero;
        }

        PixelRigLocomotionState state;
        if (IsDashing)
        {
            state = PixelRigLocomotionState.Dash;
        }
        else if (!onFloor)
        {
            state = Velocity.Y >= 0.0f
                ? PixelRigLocomotionState.AirborneUp
                : PixelRigLocomotionState.AirborneDown;
        }
        else if (isMoving)
        {
            state = isSprinting ? PixelRigLocomotionState.Run : PixelRigLocomotionState.Walk;
        }
        else
        {
            state = PixelRigLocomotionState.Idle;
        }

        _pixelRig?.AdvanceAnimation(dt, state);
    }

    private void UpdateFallbackSheetAnimation(float dt, bool isMoving, bool isSprinting, bool onFloor)
    {
        if (CharacterSprite == null)
        {
            return;
        }

        CharacterSprite.Scale = new Vector3(1.0f, BaseSpriteScaleY, 1.0f);
        CharacterSprite.Position = Vector3.Zero;

        int cols = CurrentClass.SheetCols;

        if (_actionTimeRemaining > 0.0f)
        {
            _actionTimeRemaining = Mathf.Max(0.0f, _actionTimeRemaining - dt);
            float progress = 1.0f - (_actionTimeRemaining / _actionTotalDuration);
            int frameIdx = Mathf.Clamp((int)(progress * cols), 0, cols - 1);
            _currentRow = RowAction;
            _currentCol = frameIdx;
            ApplyFallbackFrameCoords();
            return;
        }

        int targetRow;
        float fps;
        if (IsDashing)
        {
            targetRow = RowDash;
            fps = DashFps;
        }
        else if (!onFloor)
        {
            _currentRow = RowWalk;
            _currentCol = Velocity.Y >= 0.0f ? 0 : 2;
            ApplyFallbackFrameCoords();
            return;
        }
        else if (isMoving)
        {
            targetRow = RowWalk;
            fps = isSprinting ? RunFps : WalkFps;
        }
        else
        {
            targetRow = RowIdle;
            fps = IdleFps;
        }

        if (targetRow != _currentRow)
        {
            _currentRow = targetRow;
            _currentCol = 0;
            _stepTimer = 0.0f;
            ApplyFallbackFrameCoords();
            return;
        }

        float frameInterval = 1.0f / Mathf.Max(1.0f, fps);
        _stepTimer += dt;
        if (_stepTimer >= frameInterval)
        {
            int steps = (int)(_stepTimer / frameInterval);
            _stepTimer -= steps * frameInterval;
            _currentCol = (_currentCol + steps) % cols;
            ApplyFallbackFrameCoords();
        }
    }

    private void ApplyFallbackFrameCoords()
    {
        if (CharacterSprite == null || RenderMode != CharacterRenderMode.LegacySheet) return;
        CharacterSprite.FrameCoords = new Vector2I(_currentCol, _currentRow);
        _spriteShaderMaterial?.SetShaderParameter("frame_index", _currentRow * CurrentClass.SheetCols + _currentCol);
    }

    private void ApplyFacingVisual(bool faceRight)
    {
        IsFacingRight = faceRight;
        if (CharacterSprite != null)
        {
            CharacterSprite.FlipH = (faceRight != _activeDefaultFacingRight);
            _spriteShaderMaterial?.SetShaderParameter("flip_h", CharacterSprite.FlipH);
        }
        if (PlayerLantern != null)
        {
            Vector3 lpos = PlayerLantern.Position;
            lpos.X = faceRight ? _lanternOffsetX : -_lanternOffsetX;
            PlayerLantern.Position = lpos;
        }
    }

    private void UpdateFlash(float dt)
    {
        if (_flashTimeRemaining <= 0.0f) return;
        _flashTimeRemaining -= dt;
        if (_flashTimeRemaining <= 0.0f)
        {
            if (_spriteShaderMaterial != null)
            {
                _spriteShaderMaterial.SetShaderParameter("hit_flash_amount", 0.0f);
            }
            if (CharacterSprite != null)
            {
                CharacterSprite.Modulate = Colors.White;
            }
        }
    }

    private void UpdateLanternFlicker(float dt)
    {
        if (PlayerLantern == null || !LanternEnabled)
        {
            return;
        }

        _flickerTime += dt;
        float wave =
            Mathf.Sin(_flickerTime * 7.3f) * 0.055f +
            Mathf.Sin(_flickerTime * 13.7f + 1.1f) * 0.035f;
        PlayerLantern.LightEnergy = BaseLanternEnergy * _lanternPresetScale * (1.0f + wave);
    }

    private void UpdateContactShadow()
    {
        // Track actual ground height beneath the player via Physics Raycast (bridges, stairs, hills, mid-jump!)
        float groundY = IsOnFloor() ? GlobalPosition.Y : _lastGroundY;
        World3D? world3d = GetWorld3D();
        if (world3d?.DirectSpaceState != null)
        {
            Vector3 from = GlobalPosition + new Vector3(0.0f, 0.48f, 0.0f);
            Vector3 to = GlobalPosition + new Vector3(0.0f, -6.0f, 0.0f);
            PhysicsRayQueryParameters3D query = PhysicsRayQueryParameters3D.Create(from, to);
            query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
            query.CollideWithAreas = false;
            query.CollideWithBodies = true;
            Godot.Collections.Dictionary hit = world3d.DirectSpaceState.IntersectRay(query);
            if (hit.Count > 0 && hit.ContainsKey("position"))
            {
                groundY = ((Vector3)hit["position"]).Y;
            }
        }
        _lastGroundY = groundY;

        if (_pixelBlobShadow == null || !IsInstanceValid(_pixelBlobShadow))
        {
            return;
        }

        float heightAboveGround = Mathf.Max(0.0f, GlobalPosition.Y - _lastGroundY);
        float heightFactor = Mathf.Clamp(1.0f - heightAboveGround * 0.30f, 0.42f, 1.0f);
        float alphaFactor = Mathf.Clamp(0.94f - heightAboveGround * 0.38f, 0.30f, 0.94f);

        // Keep pixel blob pinned directly to the real terrain/bridge/stair surface (groundY + 0.018m)
        _pixelBlobShadow.Position = new Vector3(0.0f, (_lastGroundY - GlobalPosition.Y) + 0.018f, 0.0f);
        _pixelBlobShadow.Scale = new Vector3(heightFactor, 1.0f, heightFactor);
        _pixelBlobShadow.Modulate = new Color(1.0f, 1.0f, 1.0f, alphaFactor);
    }

    public void SpawnPixelDust(Vector3 worldPos, int count)
    {
        if (_dustTexture == null) return;
        Node parent = GetParent() ?? this;

        for (int i = 0; i < count; i++)
        {
            float offX = count == 1 ? 0.0f : (i == 0 ? -0.18f : 0.18f);
            float offZ = count == 1 ? 0.0f : (i == 0 ? 0.08f : -0.06f);
            var dust = new Sprite3D
            {
                Texture = _dustTexture,
                Hframes = 4,
                Vframes = 1,
                Frame = 0,
                PixelSize = 0.017f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                Shaded = false,
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                TopLevel = true,
                Modulate = new Color(0.95f, 0.92f, 0.85f, 0.90f),
            };
            parent.AddChild(dust);
            Vector3 start = worldPos + new Vector3(offX, 0.14f, offZ);
            dust.GlobalPosition = start;

            Tween tw = dust.CreateTween();
            for (int f = 1; f < 4; f++)
            {
                int frame = f;
                tw.TweenInterval(0.08f);
                tw.TweenCallback(Callable.From(() =>
                {
                    if (!IsInstanceValid(dust)) return;
                    dust.Frame = frame;
                    dust.GlobalPosition = start + new Vector3(offX * frame * 0.45f, frame * 0.05f, offZ);
                }));
            }
            tw.TweenInterval(0.08f);
            tw.TweenCallback(Callable.From(() => dust.QueueFree()));
        }
    }
}
