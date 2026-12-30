#nullable enable
using System;
using Fronteris.Classes;
using Fronteris.Lookdev;
using Godot;

namespace Fronteris.World;

/// <summary>
/// Universal 3-tier hot-swap HD-2D sprite visual loader for Monsters, NPCs, and Props.
/// Strictly decoupled from entity collision/logic so replacing PNGs never breaks hitboxes or grounding:
///   Tier 1: assets/sprites/&lt;category&gt;/&lt;id&gt;/anims/anims.json + strip PNG (+ optional *_normal.png)
///   Tier 2: assets/sprites/&lt;category&gt;/&lt;id&gt;/base.png (+ optional base_normal.png + optional sprite_meta.json)
///   Tier 3: Built-in procedural pixel placeholder
/// </summary>
public partial class WorldSpriteVisual : Node3D
{
    [Export] public string EntityCategory { get; set; } = "monsters";
    [Export] public string EntityId { get; set; } = "plains_slime";
    [Export] public string DirectSpritePath { get; set; } = string.Empty;
    [Export] public int StripFrameCount { get; set; } = 1;
    [Export] public float StripFps { get; set; } = 8.0f;
    [Export] public float PixelSizeOverride { get; set; } = 0.0f;
    [Export] public Color PlaceholderColor { get; set; } = new Color(0.32f, 0.78f, 0.62f, 1.0f);
    [Export] public bool EnableContactShadow { get; set; } = true;
    [Export] public float ContactShadowPixelSize { get; set; } = 0.020f;
    [Export] public bool UnshadedEmissive { get; set; }

    public WorldVisualLoadTier ActiveTier { get; private set; } = WorldVisualLoadTier.BuiltInPlaceholder;
    public bool HasNormalMap { get; private set; }
    public WorldSpriteMeta ActiveMeta { get; private set; } = new();
    public Sprite3D? MainSprite => _sprite;
    public string ActiveAnimName => ActiveTier == WorldVisualLoadTier.FullSheetAnims ? _animPlayer.CurrentAnimName : "base";
    public CrowdControlType ActiveCrowdControl { get; private set; } = CrowdControlType.None;

    private Sprite3D? _sprite;
    private Sprite3D? _blobShadow;
    private ShaderMaterial? _shaderMat;
    private LoadedClassAnimSet? _animSet;
    private readonly CharacterAnimPlayer _animPlayer = new();
    private LoadedClassAnimClip? _activeClip;
    private bool _isFacingRight;
    private bool _isMoving;
    private float _flashRemaining;
    private float _stripTimer;
    private int _stripFrame;

    public override void _Ready()
    {
        EnsureChildren();
        ReloadVisual();
    }

    private void EnsureChildren()
    {
        if (_sprite == null || !IsInstanceValid(_sprite))
        {
            _sprite = GetNodeOrNull<Sprite3D>("Sprite3D");
            if (_sprite == null)
            {
                _sprite = new Sprite3D { Name = "Sprite3D" };
                AddChild(_sprite);
            }
        }

        if (_shaderMat == null && !UnshadedEmissive)
        {
            Shader? sh = ResourceLoader.Load<Shader>("res://assets/shaders/hd2d_pixel_sprite.gdshader");
            if (sh != null)
            {
                _shaderMat = new ShaderMaterial { Shader = sh };
                _shaderMat.SetShaderParameter("use_shader_atlas_uv", false);
                _shaderMat.SetShaderParameter("light_energy_scale", 0.92f);
                _shaderMat.SetShaderParameter("diffuse_soft_knee", 0.56f);
                _shaderMat.SetShaderParameter("diffuse_max_clamp", 0.92f);
                _shaderMat.SetShaderParameter("highlight_albedo_guard", 0.92f);
                _shaderMat.SetShaderParameter("outline_luma_threshold", 0.14f);
                _shaderMat.SetShaderParameter("outline_darkness_scale", 0.72f);
                _shaderMat.SetShaderParameter("outline_light_damp", 0.32f);
                _shaderMat.SetShaderParameter("hit_flash_amount", 0.0f);
                _shaderMat.SetShaderParameter("hit_flash_color", Colors.White);
                _shaderMat.SetShaderParameter("cc_desaturate", 0.0f);
                _shaderMat.SetShaderParameter("cc_tint_amount", 0.0f);
                _shaderMat.SetShaderParameter("cc_tint_color", new Color(0.86f, 0.78f, 0.62f, 1.0f));
            }
        }

        if (EnableContactShadow && (_blobShadow == null || !IsInstanceValid(_blobShadow)))
        {
            _blobShadow = CreateContactShadowSprite(ContactShadowPixelSize);
            AddChild(_blobShadow);
        }
    }

    public void ReloadVisual()
    {
        EnsureChildren();
        if (_sprite == null) return;

        _animSet = null;
        _activeClip = null;
        _animPlayer.Clear();
        HasNormalMap = false;

        // Direct single prop / strip path mode (e.g., props/harvest_wood.png or props/campfire_lit.png)
        if (!string.IsNullOrWhiteSpace(DirectSpritePath))
        {
            Texture2D? directTex = LoadTextureResOrDisk(DirectSpritePath);
            if (directTex != null)
            {
                ActiveTier = WorldVisualLoadTier.SingleBaseSprite;
                ActiveMeta = new WorldSpriteMeta();
                ApplySingleTexture(directTex, normalTex: null, StripFrameCount, ActiveMeta);
                return;
            }
        }

        string entityDir = $"res://assets/sprites/{EntityCategory.Trim('/')}/{EntityId.Trim('/')}";
        WorldSpriteResolveResult resolved = WorldSpriteResolver.Resolve(
            entityDir,
            p => ResourceLoader.Exists(p) || FileAccess.FileExists(p),
            p => FileAccess.FileExists(p) ? FileAccess.GetFileAsString(p) : null);

        ActiveMeta = resolved.Meta;
        ActiveTier = resolved.Tier;

        if (resolved.Tier == WorldVisualLoadTier.FullSheetAnims
            && !string.IsNullOrEmpty(resolved.AnimsDirResPath)
            && ClassAnimManifestLoader.TryLoad(resolved.AnimsDirResPath, out LoadedClassAnimSet? loaded)
            && loaded != null)
        {
            _animSet = loaded;
            _animPlayer.Load(loaded);
            ConfigureSpriteGeometry(ActiveMeta, loaded.SpriteOffset);
            SyncAnimClip();
            return;
        }

        if (resolved.Tier == WorldVisualLoadTier.SingleBaseSprite && !string.IsNullOrEmpty(resolved.BaseTextureResPath))
        {
            Texture2D? baseTex = LoadTextureResOrDisk(resolved.BaseTextureResPath);
            if (baseTex != null)
            {
                Texture2D? normTex = !string.IsNullOrEmpty(resolved.BaseNormalResPath)
                    ? LoadTextureResOrDisk(resolved.BaseNormalResPath)
                    : null;
                ApplySingleTexture(baseTex, normTex, Math.Max(1, StripFrameCount), ActiveMeta);
                return;
            }
        }

        // Tier 3: Built-in procedural placeholder sprite (never fails, guarantees grounded visual)
        ActiveTier = WorldVisualLoadTier.BuiltInPlaceholder;
        Texture2D fallbackTex = BuildProceduralPlaceholder(PlaceholderColor);
        ApplySingleTexture(fallbackTex, normalTex: null, 1, ActiveMeta);
    }

    public void SetDirectSprite(string resPath, int frameCount = 1, float fps = 8.0f, bool unshadedEmissive = false)
    {
        DirectSpritePath = resPath;
        StripFrameCount = Math.Max(1, frameCount);
        StripFps = fps;
        UnshadedEmissive = unshadedEmissive;
        _stripFrame = 0;
        _stripTimer = 0.0f;
        ReloadVisual();
    }

    public void SetFacingRight(bool faceRight)
    {
        _isFacingRight = faceRight;
        if (_sprite == null) return;
        _sprite.FlipH = faceRight != ActiveMeta.DefaultFacingRight;
        _shaderMat?.SetShaderParameter("flip_h", _sprite.FlipH);
    }

    public void SetMoving(bool moving)
    {
        _isMoving = moving;
    }

    public void TriggerHitFlash(Color color, float duration = 0.09f)
    {
        _flashRemaining = Math.Max(_flashRemaining, duration);
        if (_shaderMat != null)
        {
            _shaderMat.SetShaderParameter("hit_flash_color", color);
            _shaderMat.SetShaderParameter("hit_flash_amount", 1.0f);
        }
        else if (_sprite != null)
        {
            _sprite.Modulate = color;
        }
    }

    public void PlayHurtAnim()
    {
        if (ActiveTier == WorldVisualLoadTier.FullSheetAnims)
        {
            _animPlayer.PlayOneShotAction(CharacterAnimKeys.Hurt);
            SyncAnimClip();
        }
    }

    /// <summary>
    /// Hot-swap CC sprite animation hook:
    /// When a user-authored monster/NPC provides "stagger" or "hurt" in anims/anims.json,
    /// automatically switches into that clip while CC is active and returns cleanly to "idle" on exit.
    /// </summary>
    public void SetCrowdControlState(CrowdControlType ccType)
    {
        ActiveCrowdControl = ccType;
        if (ActiveTier != WorldVisualLoadTier.FullSheetAnims || _animSet == null)
        {
            return;
        }

        if (ccType == CrowdControlType.None)
        {
            _animPlayer.EndCrowdControlClip();
            SyncAnimClip();
            return;
        }

        string? key = CrowdControlController.ResolveCrowdControlAnimKey(k => _animSet.HasClip(k), ccType);
        if (!string.IsNullOrEmpty(key))
        {
            _animPlayer.StartCrowdControlClip(key, CharacterAnimKeys.Hurt);
            SyncAnimClip();
        }
    }

    /// <summary>Applies desaturated/pulsing CC visual state tone on the sprite shader without washing out 1px outlines.</summary>
    public void SetCrowdControlTint(float desaturate, Color tintColor, float tintAmount)
    {
        if (_shaderMat != null)
        {
            _shaderMat.SetShaderParameter("cc_desaturate", Mathf.Clamp(desaturate, 0.0f, 1.0f));
            _shaderMat.SetShaderParameter("cc_tint_color", tintColor);
            _shaderMat.SetShaderParameter("cc_tint_amount", Mathf.Clamp(tintAmount, 0.0f, 1.0f));
        }
        else if (_sprite != null)
        {
            _sprite.Modulate = tintAmount > 0.01f
                ? Colors.White.Lerp(tintColor, Mathf.Clamp(tintAmount, 0.0f, 0.65f))
                : Colors.White;
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        if (_flashRemaining > 0.0f)
        {
            _flashRemaining -= dt;
            if (_flashRemaining <= 0.0f)
            {
                _shaderMat?.SetShaderParameter("hit_flash_amount", 0.0f);
                if (_sprite != null && UnshadedEmissive)
                {
                    _sprite.Modulate = Colors.White;
                }
            }
        }

        if (ActiveTier == WorldVisualLoadTier.FullSheetAnims && _animSet != null)
        {
            _animPlayer.Update(dt, _isMoving, isSprinting: false, onFloor: true, velocityY: 0.0f, isDashing: false, hasAnyUserInput: _isMoving);
            SyncAnimClip();
        }
        else if (StripFrameCount > 1 && _sprite != null)
        {
            float step = 1.0f / Mathf.Max(1.0f, StripFps);
            _stripTimer += dt;
            if (_stripTimer >= step)
            {
                int inc = (int)(_stripTimer / step);
                _stripTimer -= inc * step;
                _stripFrame = (_stripFrame + inc) % StripFrameCount;
                _sprite.Frame = _stripFrame;
                _shaderMat?.SetShaderParameter("frame_index", _stripFrame);
            }
        }
    }

    private void ApplySingleTexture(Texture2D diffuse, Texture2D? normalTex, int hframes, WorldSpriteMeta meta)
    {
        if (_sprite == null) return;
        float offsetY = meta.BaselineY - (meta.FrameHeight * 0.5f);
        ConfigureSpriteGeometry(meta, new Vector2(0.0f, offsetY));

        HasNormalMap = normalTex != null && !UnshadedEmissive;
        _sprite.Texture = diffuse;
        _sprite.Hframes = Math.Max(1, hframes);
        _sprite.Vframes = 1;
        _sprite.Frame = 0;

        if (UnshadedEmissive)
        {
            _sprite.MaterialOverride = null;
            _sprite.Shaded = false;
            _sprite.AlphaCut = SpriteBase3D.AlphaCutMode.Discard;
        }
        else if (_shaderMat != null)
        {
            _shaderMat.SetShaderParameter("albedo_tex", diffuse);
            _shaderMat.SetShaderParameter("use_normal_map", normalTex != null);
            if (normalTex != null)
            {
                _shaderMat.SetShaderParameter("normal_tex", normalTex);
            }
            _shaderMat.SetShaderParameter("hframes", Math.Max(1, hframes));
            _shaderMat.SetShaderParameter("vframes", 1);
            _shaderMat.SetShaderParameter("frame_index", 0);
            _shaderMat.SetShaderParameter("flip_h", _sprite.FlipH);
            _sprite.MaterialOverride = _shaderMat;
        }
        SetFacingRight(_isFacingRight);
    }

    private void ConfigureSpriteGeometry(WorldSpriteMeta meta, Vector2 offset)
    {
        if (_sprite == null) return;
        float px = PixelSizeOverride > 0.001f ? PixelSizeOverride : meta.PixelSize;
        _sprite.PixelSize = px;
        _sprite.Offset = offset;
        _sprite.TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest;
        _sprite.Shaded = !UnshadedEmissive;
        _sprite.AlphaCut = UnshadedEmissive
            ? SpriteBase3D.AlphaCutMode.Discard
            : SpriteBase3D.AlphaCutMode.OpaquePrepass;
        _sprite.Scale = new Vector3(1.0f, meta.ScaleY, 1.0f);
        _sprite.Position = Vector3.Zero;
    }

    private void SyncAnimClip()
    {
        if (_sprite == null || _animSet == null) return;
        LoadedClassAnimClip? clip = _animPlayer.CurrentClip;
        if (clip == null) return;

        bool changed = !ReferenceEquals(_activeClip, clip);
        _activeClip = clip;
        HasNormalMap = clip.HasNormalMap;

        if (changed)
        {
            _sprite.Texture = clip.DisplayTexture;
            _sprite.Hframes = clip.FrameCount;
            _sprite.Vframes = 1;
        }

        int frame = Mathf.Clamp(_animPlayer.CurrentFrame, 0, Math.Max(0, clip.FrameCount - 1));
        if (_sprite.Frame != frame) _sprite.Frame = frame;

        if (_shaderMat != null && !UnshadedEmissive)
        {
            _shaderMat.SetShaderParameter("albedo_tex", clip.DiffuseTexture);
            _shaderMat.SetShaderParameter("use_normal_map", clip.HasNormalMap);
            if (clip.NormalTexture != null)
            {
                _shaderMat.SetShaderParameter("normal_tex", clip.NormalTexture);
            }
            _shaderMat.SetShaderParameter("hframes", clip.FrameCount);
            _shaderMat.SetShaderParameter("vframes", 1);
            _shaderMat.SetShaderParameter("frame_index", frame);
            _shaderMat.SetShaderParameter("flip_h", _sprite.FlipH);
            _sprite.MaterialOverride = _shaderMat;
        }
    }

    private static Texture2D? LoadTextureResOrDisk(string resPath)
    {
        if (ResourceLoader.Exists(resPath))
        {
            return ResourceLoader.Load<Texture2D>(resPath);
        }
        if (FileAccess.FileExists(resPath))
        {
            Image img = new Image();
            if (img.Load(ProjectSettings.GlobalizePath(resPath)) == Error.Ok && !img.IsEmpty())
            {
                return ImageTexture.CreateFromImage(img);
            }
        }
        return null;
    }

    private static Texture2D BuildProceduralPlaceholder(Color fillColor)
    {
        const int sz = 128;
        Image img = Image.CreateEmpty(sz, sz, false, Image.Format.Rgba8);
        Color dark = new Color(0.09f, 0.08f, 0.12f, 1.0f);
        Color lit = fillColor.Lightened(0.24f);
        for (int y = 52; y <= 118; y++)
        {
            for (int x = 34; x <= 94; x++)
            {
                float nx = (x - 64.0f) / 28.0f;
                float ny = (y - 88.0f) / 30.0f;
                float d2 = nx * nx + ny * ny;
                if (d2 <= 1.0f)
                {
                    bool border = d2 > 0.84f || y >= 116;
                    Color c = border ? dark : (ny < -0.15f ? lit : fillColor);
                    img.SetPixel(x, y, c);
                }
            }
        }
        // Simple pixel eyes
        for (int y = 80; y <= 88; y++)
        {
            for (int x = 52; x <= 56; x++) img.SetPixel(x, y, dark);
            for (int x = 70; x <= 74; x++) img.SetPixel(x, y, dark);
        }
        return ImageTexture.CreateFromImage(img);
    }

    private static Sprite3D CreateContactShadowSprite(float pixelSize)
    {
        const int w = 32;
        const int h = 16;
        Image img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        float cx = (w - 1) * 0.5f;
        float cy = (h - 1) * 0.5f;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float nx = (x - cx) / (w * 0.45f);
                float ny = (y - cy) / (h * 0.44f);
                float d2 = nx * nx + ny * ny;
                if (d2 <= 0.62f) img.SetPixel(x, y, new Color(0.05f, 0.04f, 0.11f, 0.46f));
                else if (d2 <= 1.0f) img.SetPixel(x, y, new Color(0.06f, 0.05f, 0.13f, 0.24f));
            }
        }

        return new Sprite3D
        {
            Name = "PixelContactShadow",
            Texture = ImageTexture.CreateFromImage(img),
            Axis = Vector3.Axis.Y,
            PixelSize = pixelSize,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            Shaded = false,
            DoubleSided = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            RenderPriority = -2,
            Position = new Vector3(0.0f, 0.015f, 0.0f),
        };
    }
}
