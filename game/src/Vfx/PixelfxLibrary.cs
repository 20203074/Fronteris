#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace Fronteris.Vfx;

public sealed class PixelfxMeta
{
    [JsonPropertyName("key")] public string Key { get; set; } = string.Empty;
    [JsonPropertyName("sourceId")] public string SourceId { get; set; } = string.Empty;
    [JsonPropertyName("file")] public string File { get; set; } = string.Empty;
    [JsonPropertyName("frameCount")] public int FrameCount { get; set; } = 1;
    [JsonPropertyName("frameWidth")] public int FrameWidth { get; set; } = 128;
    [JsonPropertyName("frameHeight")] public int FrameHeight { get; set; } = 128;
    [JsonPropertyName("fps")] public float Fps { get; set; } = 16.0f;
    [JsonPropertyName("loop")] public bool Loop { get; set; }
    [JsonPropertyName("blendMode")] public string BlendMode { get; set; } = "mix";
    [JsonPropertyName("pivot")] public int[] Pivot { get; set; } = Array.Empty<int>();
}

public sealed class LoadedPixelfxClip
{
    public PixelfxMeta Meta { get; init; } = null!;
    public Texture2D Texture { get; init; } = null!;
    public bool IsAdditive => string.Equals(Meta.BlendMode, "add", StringComparison.OrdinalIgnoreCase);
    public float TotalDuration => Meta.FrameCount / Mathf.Max(1.0f, Meta.Fps);
}

/// <summary>
/// Runtime loader and fringe-free Sprite3D spawner for patch-gg/pixelfx horizontal strips
/// stored in res://assets/vfx/pixelfx/{combat,env}/.
/// </summary>
public static class PixelfxLibrary
{
    private static readonly Dictionary<string, LoadedPixelfxClip?> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    public static bool TryGet(string group, string key, out LoadedPixelfxClip? clip)
    {
        string cacheKey = $"{group}/{key}";
        if (Cache.TryGetValue(cacheKey, out clip))
        {
            return clip != null;
        }

        string dir = $"res://assets/vfx/pixelfx/{group.Trim('/')}";
        string jsonPath = $"{dir}/{key}.json";
        string pngPath = $"{dir}/{key}.png";

        if (!FileAccess.FileExists(jsonPath))
        {
            Cache[cacheKey] = null;
            clip = null;
            return false;
        }

        try
        {
            string raw = FileAccess.GetFileAsString(jsonPath);
            PixelfxMeta? meta = JsonSerializer.Deserialize<PixelfxMeta>(raw, JsonOpts);
            Texture2D? tex = LoadTex(pngPath);
            if (meta != null && tex != null && meta.FrameCount > 0)
            {
                clip = new LoadedPixelfxClip { Meta = meta, Texture = tex };
                Cache[cacheKey] = clip;
                return true;
            }
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[PixelfxLibrary] Failed loading '{cacheKey}': {ex.Message}");
        }

        Cache[cacheKey] = null;
        clip = null;
        return false;
    }

    public static StandardMaterial3D CreateSpriteMaterial(LoadedPixelfxClip clip, Color modulate, bool billboard)
    {
        return new StandardMaterial3D
        {
            AlbedoTexture = clip.Texture,
            AlbedoColor = modulate,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = clip.IsAdditive ? BaseMaterial3D.BlendModeEnum.Add : BaseMaterial3D.BlendModeEnum.Mix,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            BillboardMode = billboard ? BaseMaterial3D.BillboardModeEnum.Enabled : BaseMaterial3D.BillboardModeEnum.Disabled,
            BillboardKeepScale = billboard,
            NoDepthTest = false,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
        };
    }

    public static Sprite3D ConfigureSprite3D(Sprite3D sprite, LoadedPixelfxClip clip, float pixelSize, Color modulate, bool billboard)
    {
        sprite.Texture = clip.Texture;
        sprite.Hframes = clip.Meta.FrameCount;
        sprite.Vframes = 1;
        sprite.Frame = 0;
        sprite.PixelSize = pixelSize;
        sprite.TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest;
        sprite.Shaded = false;
        sprite.DoubleSided = true;
        sprite.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        sprite.Billboard = billboard ? BaseMaterial3D.BillboardModeEnum.Enabled : BaseMaterial3D.BillboardModeEnum.Disabled;
        sprite.Modulate = Colors.White;
        sprite.MaterialOverride = CreateSpriteMaterial(clip, modulate, billboard);
        return sprite;
    }

    public static void SpawnOneShot(
        Node parent,
        string group,
        string key,
        Vector3 worldPos,
        float pixelSize,
        Color? tint = null,
        bool billboard = true,
        Vector3? rotationDegrees = null,
        bool flipH = false,
        bool fadeOut = false)
    {
        if (!TryGet(group, key, out LoadedPixelfxClip? clip) || clip == null)
        {
            return;
        }

        var player = new PixelfxOneShotNode();
        player.Initialize(clip, worldPos, pixelSize, tint ?? Colors.White, billboard, rotationDegrees ?? Vector3.Zero, flipH, fadeOut);
        parent.AddChild(player);
    }

    private static Texture2D? LoadTex(string resPath)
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
}

/// <summary>Self-contained stepped flipbook player node for one-shot pixelfx strips.</summary>
public partial class PixelfxOneShotNode : Node3D
{
    private LoadedPixelfxClip? _clip;
    private Sprite3D? _sprite;
    private Vector3 _targetWorldPos;
    private Vector3 _rotDeg;
    private float _pixelSize = 0.015f;
    private Color _tint = Colors.White;
    private bool _billboard = true;
    private bool _flipH;
    private bool _fadeOut;
    private StandardMaterial3D? _runtimeMat;
    private float _frameTimer;
    private int _frame;

    public void Initialize(LoadedPixelfxClip clip, Vector3 worldPos, float pixelSize, Color tint, bool billboard, Vector3 rotDeg, bool flipH, bool fadeOut = false)
    {
        _clip = clip;
        _targetWorldPos = worldPos;
        _pixelSize = pixelSize;
        _tint = tint;
        _billboard = billboard;
        _rotDeg = rotDeg;
        _flipH = flipH;
        _fadeOut = fadeOut;
        TopLevel = true;
    }

    public override void _Ready()
    {
        if (_clip == null) { QueueFree(); return; }
        GlobalPosition = _targetWorldPos;
        _sprite = new Sprite3D { FlipH = _flipH, RotationDegrees = _rotDeg };
        PixelfxLibrary.ConfigureSprite3D(_sprite, _clip, _pixelSize, _tint, _billboard);
        _runtimeMat = _sprite.MaterialOverride as StandardMaterial3D;
        AddChild(_sprite);
    }

    public override void _Process(double delta)
    {
        if (_clip == null || _sprite == null) { QueueFree(); return; }
        float step = 1.0f / Mathf.Max(1.0f, _clip.Meta.Fps);
        _frameTimer += (float)delta;
        if (_frameTimer >= step)
        {
            int inc = (int)(_frameTimer / step);
            _frameTimer -= inc * step;
            _frame += inc;
            if (_frame >= _clip.Meta.FrameCount)
            {
                QueueFree();
                return;
            }
            _sprite.Frame = _frame;
            if (_fadeOut && _runtimeMat != null)
            {
                float progress = _frame / (float)Mathf.Max(1, _clip.Meta.FrameCount - 1);
                Color c = _tint;
                c.A = _tint.A * Mathf.Clamp(1.0f - progress * 0.85f, 0.08f, 1.0f);
                _runtimeMat.AlbedoColor = c;
            }
        }
    }
}

