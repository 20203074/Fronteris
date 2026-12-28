#nullable enable
using Godot;

namespace Fronteris.Classes;

public sealed class CharacterClassData
{
    public string Id { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public string SpriteSheetPath { get; init; } = string.Empty;
    public string BaseSpritePath { get; init; } = string.Empty;
    public Color AccentColor { get; init; } = Colors.White;
    public Color AuraLightColor { get; init; } = new Color(1.0f, 0.78f, 0.42f, 1.0f);

    /// <summary>True if the original sprite sheet faces Right (+X); false if it faces Left (-X).</summary>
    public bool DefaultFacingRight { get; init; }

    public int SheetCols { get; init; } = 4;
    public int SheetRows { get; init; } = 4;
    public float PixelSize { get; init; } = 0.015625f; // 64 PPU (exact 2:1 vs 128 PPU background)
    public Vector2 SpriteOffset { get; init; } = new Vector2(0.0f, 44.0f); // 96x96 frame, boot baseline y=91 -> flush at Y=0

    public string FullLabel => string.IsNullOrEmpty(Subtitle)
        ? DisplayName
        : $"{DisplayName} ({Subtitle})";
}
