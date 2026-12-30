#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace Fronteris.Classes;

public enum CharacterRenderMode
{
    FullSheetAnims = 0,
    PartRig = 1,
    LegacySheet = 2,
}

public static class CharacterAnimKeys
{
    public const string Idle = "idle";
    public const string IdleSpecial = "idle_special";
    public const string Walk = "walk";
    public const string Run = "run";
    public const string Dash = "dash";
    public const string JumpRise = "jump_rise";
    public const string Fall = "fall";
    public const string Land = "land";
    public const string Attack1 = "attack_1";
    public const string Attack2 = "attack_2";
    public const string SkillQ = "skill_q";
    public const string SkillR = "skill_r";
    public const string Hurt = "hurt";
    public const string Stagger = "stagger";
}

public sealed class ClassAnimClipData
{
    [JsonPropertyName("file")]
    public string File { get; set; } = string.Empty;

    [JsonPropertyName("normalFile")]
    public string? NormalFile { get; set; }

    [JsonPropertyName("frameCount")]
    public int FrameCount { get; set; } = 1;

    [JsonPropertyName("fps")]
    public float Fps { get; set; } = 10.0f;

    [JsonPropertyName("loop")]
    public bool Loop { get; set; } = true;

    [JsonPropertyName("hitFrames")]
    public int[] HitFrames { get; set; } = Array.Empty<int>();

    [JsonPropertyName("nextAnim")]
    public string? NextAnim { get; set; }

    [JsonPropertyName("allowMove")]
    public bool AllowMove { get; set; } = true;
}

public sealed class ClassAnimManifest
{
    [JsonPropertyName("frameWidth")]
    public int FrameWidth { get; set; } = 128;

    [JsonPropertyName("frameHeight")]
    public int FrameHeight { get; set; } = 128;

    [JsonPropertyName("baselineY")]
    public int BaselineY { get; set; } = 118;

    [JsonPropertyName("defaultFacingRight")]
    public bool DefaultFacingRight { get; set; }

    [JsonPropertyName("animations")]
    public Dictionary<string, ClassAnimClipData> Animations { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class LoadedClassAnimClip
{
    public string Name { get; init; } = string.Empty;
    public ClassAnimClipData Entry { get; init; } = null!;
    public Texture2D DiffuseTexture { get; init; } = null!;
    public Texture2D? NormalTexture { get; init; }
    public Texture2D DisplayTexture { get; init; } = null!;
    public int FrameCount { get; init; }
    public float Fps { get; init; }
    public bool Loop { get; init; }
    public bool AllowMove { get; init; }
    public string? NextAnim { get; init; }
    public HashSet<int> HitFrameSet { get; init; } = new();

    public bool HasNormalMap => NormalTexture != null;
    public bool HasHitFrames => HitFrameSet.Count > 0;
}

public sealed class LoadedClassAnimSet
{
    public ClassAnimManifest Manifest { get; init; } = null!;
    public Dictionary<string, LoadedClassAnimClip> Clips { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Vector2 SpriteOffset { get; init; }
    public bool AnyNormalMap { get; init; }

    public bool TryGetClip(string animName, out LoadedClassAnimClip? clip)
    {
        return Clips.TryGetValue(animName, out clip);
    }

    public bool HasClip(string animName) => Clips.ContainsKey(animName);
}

public static class ClassAnimManifestLoader
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static bool TryLoad(string animsDirResPath, out LoadedClassAnimSet? animSet)
    {
        animSet = null;
        if (string.IsNullOrWhiteSpace(animsDirResPath))
        {
            return false;
        }

        string trimmedDir = animsDirResPath.TrimEnd('/');
        string manifestPath = $"{trimmedDir}/anims.json";
        if (!FileAccess.FileExists(manifestPath))
        {
            return false;
        }

        string json = FileAccess.GetFileAsString(manifestPath);
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        ClassAnimManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<ClassAnimManifest>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[ClassAnimManifestLoader] Failed to parse '{manifestPath}': {ex.Message}");
            return false;
        }

        if (manifest == null || manifest.Animations == null || manifest.Animations.Count == 0)
        {
            return false;
        }

        int frameW = Math.Max(1, manifest.FrameWidth);
        int frameH = Math.Max(1, manifest.FrameHeight);
        manifest.FrameWidth = frameW;
        manifest.FrameHeight = frameH;

        var loadedClips = new Dictionary<string, LoadedClassAnimClip>(StringComparer.OrdinalIgnoreCase);
        bool anyNormal = false;

        foreach (KeyValuePair<string, ClassAnimClipData> kv in manifest.Animations)
        {
            string animName = kv.Key.Trim();
            ClassAnimClipData entry = kv.Value;
            if (string.IsNullOrEmpty(animName) || entry == null || string.IsNullOrWhiteSpace(entry.File))
            {
                continue;
            }

            string diffusePath = ResolveAnimAssetPath(trimmedDir, entry.File);
            Texture2D? diffuseTex = LoadTextureIfPresent(diffusePath);
            if (diffuseTex == null)
            {
                continue;
            }

            Texture2D? normalTex = null;
            if (!string.IsNullOrWhiteSpace(entry.NormalFile))
            {
                string normalPath = ResolveAnimAssetPath(trimmedDir, entry.NormalFile);
                normalTex = LoadTextureIfPresent(normalPath);
            }

            Texture2D displayTex = diffuseTex;
            if (normalTex != null)
            {
                anyNormal = true;
                displayTex = new CanvasTexture
                {
                    DiffuseTexture = diffuseTex,
                    NormalTexture = normalTex,
                    TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                };
            }

            int inferredFrames = Math.Max(1, (int)MathF.Round(diffuseTex.GetWidth() / (float)frameW));
            int frameCount = entry.FrameCount > 0 ? entry.FrameCount : inferredFrames;
            float fps = entry.Fps > 0.1f ? entry.Fps : 10.0f;

            var hitSet = new HashSet<int>();
            if (entry.HitFrames != null)
            {
                foreach (int hf in entry.HitFrames)
                {
                    if (hf >= 0 && hf < frameCount)
                    {
                        hitSet.Add(hf);
                    }
                }
            }

            loadedClips[animName] = new LoadedClassAnimClip
            {
                Name = animName,
                Entry = entry,
                DiffuseTexture = diffuseTex,
                NormalTexture = normalTex,
                DisplayTexture = displayTex,
                FrameCount = frameCount,
                Fps = fps,
                Loop = entry.Loop,
                AllowMove = entry.AllowMove,
                NextAnim = string.IsNullOrWhiteSpace(entry.NextAnim) ? null : entry.NextAnim.Trim(),
                HitFrameSet = hitSet,
            };
        }

        // Minimum contract: 'idle' strip PNG must be loaded to enter FullSheetAnims mode
        if (!loadedClips.ContainsKey(CharacterAnimKeys.Idle))
        {
            return false;
        }

        float offsetY = manifest.BaselineY - (frameH * 0.5f);
        animSet = new LoadedClassAnimSet
        {
            Manifest = manifest,
            Clips = loadedClips,
            SpriteOffset = new Vector2(0.0f, offsetY),
            AnyNormalMap = anyNormal,
        };
        return true;
    }

    private static string ResolveAnimAssetPath(string animsDir, string fileOrPath)
    {
        string trimmed = fileOrPath.Trim();
        if (trimmed.StartsWith("res://", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }
        return $"{animsDir}/{trimmed.TrimStart('/')}";
    }

    private static Texture2D? LoadTextureIfPresent(string resPath)
    {
        if (ResourceLoader.Exists(resPath))
        {
            return ResourceLoader.Load<Texture2D>(resPath);
        }

        // Hot-drop resilience: if a raw PNG exists on disk before reimport, still allow loading cleanly
        if (FileAccess.FileExists(resPath))
        {
            Image img = new Image();
            Error err = img.Load(ProjectSettings.GlobalizePath(resPath));
            if (err == Error.Ok && !img.IsEmpty())
            {
                return ImageTexture.CreateFromImage(img);
            }
        }

        return null;
    }
}
