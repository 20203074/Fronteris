#nullable enable
using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fronteris.World;

public enum WorldVisualLoadTier
{
    FullSheetAnims = 1,
    SingleBaseSprite = 2,
    BuiltInPlaceholder = 3,
}

public sealed class WorldSpriteMeta
{
    [JsonPropertyName("frameWidth")]
    public int FrameWidth { get; set; } = 128;

    [JsonPropertyName("frameHeight")]
    public int FrameHeight { get; set; } = 128;

    [JsonPropertyName("baselineY")]
    public int BaselineY { get; set; } = 118;

    [JsonPropertyName("pixelSize")]
    public float PixelSize { get; set; } = 0.0138f;

    [JsonPropertyName("scaleY")]
    public float ScaleY { get; set; } = 1.18f;

    [JsonPropertyName("defaultFacingRight")]
    public bool DefaultFacingRight { get; set; }
}

public sealed class WorldSpriteResolveResult
{
    public WorldVisualLoadTier Tier { get; init; } = WorldVisualLoadTier.BuiltInPlaceholder;
    public string EntityDirResPath { get; init; } = string.Empty;
    public string? AnimsDirResPath { get; init; }
    public string? BaseTextureResPath { get; init; }
    public string? BaseNormalResPath { get; init; }
    public WorldSpriteMeta Meta { get; init; } = new();
}

/// <summary>
/// Pure filesystem-driven 3-tier hot-swap visual resolver shared by WorldSpriteVisual and unit tests:
///   Tier 1: &lt;dir&gt;/anims/anims.json + valid 'idle' strip PNG
///   Tier 2: &lt;dir&gt;/base.png (+ optional base_normal.png + optional sprite_meta.json)
///   Tier 3: Built-in procedural placeholder
/// </summary>
public static class WorldSpriteResolver
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static WorldSpriteResolveResult Resolve(
        string entityDirResPath,
        Func<string, bool> fileExists,
        Func<string, string?> readText)
    {
        string dir = entityDirResPath.TrimEnd('/');
        WorldSpriteMeta meta = LoadMetaOrDefault($"{dir}/sprite_meta.json", fileExists, readText);

        // Tier 1: anims/anims.json with a valid 'idle' animation PNG
        string animsDir = $"{dir}/anims";
        string manifestPath = $"{animsDir}/anims.json";
        if (fileExists(manifestPath))
        {
            string? json = readText(manifestPath);
            if (!string.IsNullOrWhiteSpace(json) && HasValidIdleClip(animsDir, json, fileExists, out WorldSpriteMeta? animMeta))
            {
                return new WorldSpriteResolveResult
                {
                    Tier = WorldVisualLoadTier.FullSheetAnims,
                    EntityDirResPath = dir,
                    AnimsDirResPath = animsDir,
                    Meta = animMeta ?? meta,
                };
            }
        }

        // Tier 2: base.png (+ optional base_normal.png)
        string basePath = $"{dir}/base.png";
        if (fileExists(basePath))
        {
            string normalPath = $"{dir}/base_normal.png";
            return new WorldSpriteResolveResult
            {
                Tier = WorldVisualLoadTier.SingleBaseSprite,
                EntityDirResPath = dir,
                BaseTextureResPath = basePath,
                BaseNormalResPath = fileExists(normalPath) ? normalPath : null,
                Meta = meta,
            };
        }

        // Tier 3: Built-in fallback placeholder
        return new WorldSpriteResolveResult
        {
            Tier = WorldVisualLoadTier.BuiltInPlaceholder,
            EntityDirResPath = dir,
            Meta = meta,
        };
    }

    public static WorldSpriteResolveResult ResolveOnOsDirectory(string absoluteEntityDir)
    {
        string normalized = absoluteEntityDir.Replace('\\', '/').TrimEnd('/');
        return Resolve(
            normalized,
            path => File.Exists(path),
            path => File.Exists(path) ? File.ReadAllText(path) : null);
    }

    private static WorldSpriteMeta LoadMetaOrDefault(
        string metaPath,
        Func<string, bool> fileExists,
        Func<string, string?> readText)
    {
        if (!fileExists(metaPath)) return new WorldSpriteMeta();
        try
        {
            string? raw = readText(metaPath);
            if (!string.IsNullOrWhiteSpace(raw))
            {
                WorldSpriteMeta? parsed = JsonSerializer.Deserialize<WorldSpriteMeta>(raw, JsonOpts);
                if (parsed != null)
                {
                    parsed.FrameWidth = Math.Max(16, parsed.FrameWidth);
                    parsed.FrameHeight = Math.Max(16, parsed.FrameHeight);
                    parsed.PixelSize = parsed.PixelSize > 0.001f ? parsed.PixelSize : 0.0138f;
                    parsed.ScaleY = parsed.ScaleY > 0.1f ? parsed.ScaleY : 1.18f;
                    return parsed;
                }
            }
        }
        catch
        {
            // Fall back cleanly to standard 128x128 defaults on malformed meta
        }
        return new WorldSpriteMeta();
    }

    private static bool HasValidIdleClip(
        string animsDir,
        string manifestJson,
        Func<string, bool> fileExists,
        out WorldSpriteMeta? animMeta)
    {
        animMeta = null;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(manifestJson, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
            JsonElement root = doc.RootElement;
            if (!root.TryGetProperty("animations", out JsonElement anims) || anims.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            foreach (JsonProperty prop in anims.EnumerateObject())
            {
                if (!string.Equals(prop.Name, "idle", StringComparison.OrdinalIgnoreCase)) continue;
                if (prop.Value.ValueKind != JsonValueKind.Object) continue;
                if (!prop.Value.TryGetProperty("file", out JsonElement fileProp)) continue;
                string? file = fileProp.GetString();
                if (string.IsNullOrWhiteSpace(file)) continue;

                string full = file.StartsWith("res://", StringComparison.OrdinalIgnoreCase)
                    ? file
                    : $"{animsDir}/{file.TrimStart('/')}";
                if (!fileExists(full)) return false;

                var m = new WorldSpriteMeta();
                if (root.TryGetProperty("frameWidth", out JsonElement fw) && fw.TryGetInt32(out int fwi)) m.FrameWidth = Math.Max(16, fwi);
                if (root.TryGetProperty("frameHeight", out JsonElement fh) && fh.TryGetInt32(out int fhi)) m.FrameHeight = Math.Max(16, fhi);
                if (root.TryGetProperty("baselineY", out JsonElement by) && by.TryGetInt32(out int byi)) m.BaselineY = byi;
                if (root.TryGetProperty("pixelSize", out JsonElement ps) && ps.TryGetSingle(out float psf) && psf > 0.001f) m.PixelSize = psf;
                if (root.TryGetProperty("defaultFacingRight", out JsonElement dfr) && (dfr.ValueKind == JsonValueKind.True || dfr.ValueKind == JsonValueKind.False))
                {
                    m.DefaultFacingRight = dfr.GetBoolean();
                }
                animMeta = m;
                return true;
            }
        }
        catch
        {
            return false;
        }
        return false;
    }
}
