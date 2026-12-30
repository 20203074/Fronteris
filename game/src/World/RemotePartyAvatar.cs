#nullable enable
using System;
using Fronteris.Classes;
using Fronteris.Lookdev;
using Godot;

namespace Fronteris.World;

/// <summary>
/// Full HD-2D 2.5D Remote Party Member Avatar:
///   - Reuses ClassAnimManifestLoader + CharacterAnimPlayer + hd2d_pixel_sprite.gdshader + _normal.png
///     + crisp 1x pixel contact oval shadow so remote teammates render at 100% identical visual quality to the local player!
///   - Smoothly lerps position from 20Hz ENet updates (instant snap if > 4.0m)
///   - Displays crisp overhead role/name/class badge synced with [H] HUD visibility toggle.
/// </summary>
public partial class RemotePartyAvatar : Node3D
{
    public const float BaseSpriteScaleY = 1.18f;
    public const float SnapDistanceMeters = 4.0f;
    public const float LerpRate = 14.0f;

    public int PeerId { get; private set; }
    public string PlayerName { get; private set; } = string.Empty;
    public string ClassId { get; private set; } = string.Empty;
    public string RegionId { get; private set; } = WorldGraphData.RegionCapital;
    public bool IsHostMember { get; private set; }
    public bool IsFacingRight { get; private set; } = true;
    public string CurrentAnimName => _animPlayer.CurrentAnimName;
    public Vector3 TargetNetworkPosition => _targetPos;

    private Sprite3D? _sprite;
    private Sprite3D? _blobShadow;
    private Label3D? _nameTag;
    private OmniLight3D? _auraLight;
    private ShaderMaterial? _spriteShaderMaterial;
    private Font? _tagFont;

    private readonly CharacterAnimPlayer _animPlayer = new();
    private CharacterClassData _classData = CharacterClassCatalog.Default;
    private LoadedClassAnimSet? _loadedAnimSet;
    private LoadedClassAnimClip? _activeClip;
    private bool _defaultFacingRight;

    private Vector3 _targetPos;
    private bool _hasInitialPosition;
    private string _desiredLocomotionAnim = CharacterAnimKeys.Idle;
    private bool _hudVisible = true;
    private bool _regionMatchesLocal = true;

    public override void _Ready()
    {
        _tagFont = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 700,
        };

        InitializePixelSpriteShader();

        _sprite = new Sprite3D
        {
            Name = "RemoteCharacterSprite",
            PixelSize = 0.0138f,
            Offset = new Vector2(0.0f, 54.0f),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            Shaded = true,
            AlphaCut = SpriteBase3D.AlphaCutMode.OpaquePrepass,
            Scale = new Vector3(1.0f, BaseSpriteScaleY, 1.0f),
        };
        AddChild(_sprite);

        _blobShadow = CreatePixelContactShadow();
        AddChild(_blobShadow);

        _auraLight = new OmniLight3D
        {
            Name = "RemotePartyLantern",
            Position = new Vector3(0.32f, 0.85f, 0.22f),
            LightColor = new Color(1.0f, 0.82f, 0.50f),
            LightEnergy = 0.52f,
            OmniRange = 3.8f,
            OmniAttenuation = 1.45f,
            ShadowEnabled = false,
        };
        AddChild(_auraLight);

        _nameTag = new Label3D
        {
            Name = "RemoteNameTag",
            Font = _tagFont,
            FontSize = 24,
            OutlineSize = 8,
            PixelSize = 0.0064f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            Position = new Vector3(0.0f, 1.72f, 0.0f),
            OutlineModulate = new Color(0.04f, 0.05f, 0.09f, 0.96f),
        };
        AddChild(_nameTag);
    }

    public void SetupMember(PartyMemberState member, string localRegionId, bool hudVisible)
    {
        PeerId = member.PeerId;
        _hudVisible = hudVisible;
        ApplyMemberMetadata(member, localRegionId, snapPosition: true);
    }

    public void ApplyMemberMetadata(PartyMemberState member, string localRegionId, bool snapPosition)
    {
        PlayerName = string.IsNullOrWhiteSpace(member.PlayerName) ? $"파티원 {member.PeerId}" : member.PlayerName;
        IsHostMember = member.IsHost;
        RegionId = string.IsNullOrWhiteSpace(member.RegionId) ? WorldGraphData.RegionCapital : member.RegionId;
        _regionMatchesLocal = string.Equals(RegionId, localRegionId, StringComparison.OrdinalIgnoreCase);

        if (!string.Equals(ClassId, member.ClassId, StringComparison.OrdinalIgnoreCase))
        {
            ApplyClassVisual(member.ClassId);
        }

        Vector3 netPos = new(member.Position.X, member.Position.Y, member.Position.Z);
        _targetPos = netPos;
        if (snapPosition || !_hasInitialPosition || GlobalPosition.DistanceTo(netPos) > SnapDistanceMeters)
        {
            GlobalPosition = netPos;
            _hasInitialPosition = true;
        }

        ApplyFacing(member.FacingRight);
        ApplyRemoteAnimHint(member.AnimName);
        UpdateNameTag(member.AdventurerRankCode);
        Visible = _regionMatchesLocal;
        if (_nameTag != null) _nameTag.Visible = _regionMatchesLocal && _hudVisible;
    }

    public void ApplyNetworkTick(Vector3 pos, bool facingRight, string animName, string classId, string regionId, string rankCode, string localRegionId)
    {
        RegionId = string.IsNullOrWhiteSpace(regionId) ? RegionId : regionId;
        bool prevVisible = _regionMatchesLocal;
        _regionMatchesLocal = string.Equals(RegionId, localRegionId, StringComparison.OrdinalIgnoreCase);

        if (!string.Equals(ClassId, classId, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(classId))
        {
            ApplyClassVisual(classId);
            UpdateNameTag(rankCode);
        }

        _targetPos = pos;
        if (!_hasInitialPosition || (!prevVisible && _regionMatchesLocal) || GlobalPosition.DistanceTo(pos) > SnapDistanceMeters)
        {
            GlobalPosition = pos;
            _hasInitialPosition = true;
        }

        ApplyFacing(facingRight);
        ApplyRemoteAnimHint(animName);
        Visible = _regionMatchesLocal;
        if (_nameTag != null) _nameTag.Visible = _regionMatchesLocal && _hudVisible;
    }

    public void TriggerRemoteCastAnim(string castKind, bool facingRight)
    {
        ApplyFacing(facingRight);
        if (_loadedAnimSet == null) return;

        string clip = castKind switch
        {
            "basic2" => CharacterAnimKeys.Attack2,
            "q" => CharacterAnimKeys.SkillQ,
            "r" => CharacterAnimKeys.SkillR,
            "e" => CharacterAnimKeys.Dash,
            _ => CharacterAnimKeys.Attack1,
        };
        if (clip == CharacterAnimKeys.Dash)
        {
            _desiredLocomotionAnim = CharacterAnimKeys.Dash;
            return;
        }
        _animPlayer.PlayOneShotAction(clip, CharacterAnimKeys.Attack1, CharacterAnimKeys.Idle);
        SyncSpriteFrame();
    }

    public void SetLocalRegion(string localRegionId)
    {
        _regionMatchesLocal = string.Equals(RegionId, localRegionId, StringComparison.OrdinalIgnoreCase);
        Visible = _regionMatchesLocal;
        if (_nameTag != null) _nameTag.Visible = _regionMatchesLocal && _hudVisible;
    }

    public void SetHudVisible(bool visible)
    {
        _hudVisible = visible;
        if (_nameTag != null) _nameTag.Visible = _regionMatchesLocal && _hudVisible;
    }

    public override void _Process(double delta)
    {
        if (!_regionMatchesLocal) return;
        float dt = (float)delta;

        if (_hasInitialPosition)
        {
            float dist = GlobalPosition.DistanceTo(_targetPos);
            if (dist > SnapDistanceMeters)
            {
                GlobalPosition = _targetPos;
            }
            else if (dist > 0.004f)
            {
                float t = 1.0f - Mathf.Exp(-LerpRate * dt);
                GlobalPosition = GlobalPosition.Lerp(_targetPos, t);
            }
        }

        if (_loadedAnimSet != null)
        {
            bool moving = string.Equals(_desiredLocomotionAnim, CharacterAnimKeys.Walk, StringComparison.OrdinalIgnoreCase)
                || string.Equals(_desiredLocomotionAnim, CharacterAnimKeys.Run, StringComparison.OrdinalIgnoreCase);
            bool sprinting = string.Equals(_desiredLocomotionAnim, CharacterAnimKeys.Run, StringComparison.OrdinalIgnoreCase);
            bool dashing = string.Equals(_desiredLocomotionAnim, CharacterAnimKeys.Dash, StringComparison.OrdinalIgnoreCase);
            _animPlayer.Update(dt, isMoving: moving, isSprinting: sprinting, onFloor: true, velocityY: 0.0f, isDashing: dashing, hasAnyUserInput: moving || dashing);
            SyncSpriteFrame();
        }
    }

    private void ApplyRemoteAnimHint(string animName)
    {
        if (string.IsNullOrWhiteSpace(animName)) return;
        string lower = animName.Trim().ToLowerInvariant();
        if (lower == CharacterAnimKeys.Attack1 || lower == CharacterAnimKeys.Attack2
            || lower == CharacterAnimKeys.SkillQ || lower == CharacterAnimKeys.SkillR || lower == CharacterAnimKeys.Hurt)
        {
            if (!_animPlayer.IsPlayingOneShotAction || !string.Equals(_animPlayer.CurrentAnimName, lower, StringComparison.OrdinalIgnoreCase))
            {
                _animPlayer.PlayOneShotAction(lower, CharacterAnimKeys.Attack1, CharacterAnimKeys.Idle);
                SyncSpriteFrame();
            }
        }
        else
        {
            _desiredLocomotionAnim = lower;
        }
    }

    private void ApplyClassVisual(string classId)
    {
        CharacterClassData resolved = CharacterClassCatalog.Default;
        foreach (CharacterClassData c in CharacterClassCatalog.All)
        {
            if (string.Equals(c.Id, classId, StringComparison.OrdinalIgnoreCase))
            {
                resolved = c;
                break;
            }
        }

        _classData = resolved;
        ClassId = resolved.Id;
        _loadedAnimSet = null;
        _activeClip = null;
        _animPlayer.Clear();

        if (_auraLight != null) _auraLight.LightColor = resolved.AuraLightColor;

        if (ClassAnimManifestLoader.TryLoad(resolved.AnimsDirPath, out LoadedClassAnimSet? set) && set != null)
        {
            _loadedAnimSet = set;
            _defaultFacingRight = set.Manifest.DefaultFacingRight;
            _animPlayer.Load(set);
            if (_sprite != null)
            {
                _sprite.PixelSize = resolved.PixelSize;
                _sprite.Offset = set.SpriteOffset;
                _sprite.Scale = new Vector3(1.0f, BaseSpriteScaleY, 1.0f);
            }
            SyncSpriteFrame();
        }
        else if (_sprite != null)
        {
            _defaultFacingRight = resolved.DefaultFacingRight;
            Texture2D? tex = ResourceLoader.Load<Texture2D>(resolved.SpriteSheetPath);
            _sprite.Texture = tex;
            _sprite.Hframes = resolved.SheetCols;
            _sprite.Vframes = resolved.SheetRows;
            _sprite.Frame = 0;
            _sprite.PixelSize = resolved.PixelSize;
            _sprite.Offset = resolved.SpriteOffset;
            SyncShaderUniforms(tex, null, resolved.SheetCols, resolved.SheetRows, 0);
        }

        ApplyFacing(IsFacingRight);
    }

    private void ApplyFacing(bool facingRight)
    {
        IsFacingRight = facingRight;
        if (_sprite == null) return;
        bool flipH = facingRight != _defaultFacingRight;
        _sprite.FlipH = flipH;
        if (_spriteShaderMaterial != null)
        {
            _spriteShaderMaterial.SetShaderParameter("flip_h", flipH);
        }
        if (_auraLight != null)
        {
            _auraLight.Position = new Vector3(facingRight ? 0.32f : -0.32f, 0.85f, 0.22f);
        }
    }

    private void SyncSpriteFrame()
    {
        if (_sprite == null || _loadedAnimSet == null) return;
        LoadedClassAnimClip? clip = _animPlayer.CurrentClip;
        if (clip == null) return;

        if (!ReferenceEquals(_activeClip, clip))
        {
            _activeClip = clip;
            _sprite.Texture = clip.DisplayTexture;
            _sprite.Hframes = clip.FrameCount;
            _sprite.Vframes = 1;
        }

        int frame = Mathf.Clamp(_animPlayer.CurrentFrame, 0, Math.Max(0, clip.FrameCount - 1));
        if (_sprite.Frame != frame) _sprite.Frame = frame;
        SyncShaderUniforms(clip.DiffuseTexture, clip.NormalTexture, clip.FrameCount, 1, frame);
    }

    private void SyncShaderUniforms(Texture2D? albedo, Texture2D? normal, int hframes, int vframes, int frameIndex)
    {
        if (_spriteShaderMaterial == null || _sprite == null) return;
        if (albedo != null) _spriteShaderMaterial.SetShaderParameter("albedo_tex", albedo);
        _spriteShaderMaterial.SetShaderParameter("use_normal_map", normal != null);
        if (normal != null) _spriteShaderMaterial.SetShaderParameter("normal_tex", normal);
        _spriteShaderMaterial.SetShaderParameter("hframes", Math.Max(1, hframes));
        _spriteShaderMaterial.SetShaderParameter("vframes", Math.Max(1, vframes));
        _spriteShaderMaterial.SetShaderParameter("frame_index", Math.Max(0, frameIndex));
        _spriteShaderMaterial.SetShaderParameter("flip_h", _sprite.FlipH);
        _sprite.MaterialOverride = _spriteShaderMaterial;
    }

    private void UpdateNameTag(string rankCode)
    {
        if (_nameTag == null) return;
        string roleTag = IsHostMember ? "[호스트]" : "[파티]";
        string rankTag = string.IsNullOrWhiteSpace(rankCode) ? "" : $" [{rankCode}]";
        _nameTag.Text = $"{roleTag} {PlayerName} · {_classData.DisplayName}{rankTag}";
        _nameTag.Modulate = IsHostMember
            ? new Color(1.0f, 0.92f, 0.56f, 0.98f)
            : new Color(0.58f, 0.96f, 1.0f, 0.98f);
    }

    private void InitializePixelSpriteShader()
    {
        Shader? shader = ResourceLoader.Load<Shader>("res://assets/shaders/hd2d_pixel_sprite.gdshader");
        if (shader == null) return;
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

    private static Sprite3D CreatePixelContactShadow()
    {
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
                if (d2 <= 0.62f) img.SetPixel(x, y, new Color(0.05f, 0.04f, 0.11f, 0.46f));
                else if (d2 <= 1.0f) img.SetPixel(x, y, new Color(0.06f, 0.05f, 0.13f, 0.25f));
                else img.SetPixel(x, y, new Color(0.0f, 0.0f, 0.0f, 0.0f));
            }
        }

        return new Sprite3D
        {
            Name = "RemotePixelBlobShadow",
            Texture = ImageTexture.CreateFromImage(img),
            Axis = Vector3.Axis.Y,
            PixelSize = 0.022f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            Shaded = false,
            DoubleSided = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            RenderPriority = -2,
            Position = new Vector3(0.0f, 0.015f, 0.0f),
            Modulate = new Color(1.0f, 1.0f, 1.0f, 0.92f),
        };
    }
}
