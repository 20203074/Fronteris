#nullable enable
using Godot;

namespace Fronteris.Classes;

public sealed class CharacterClassData
{
    public string Id { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;

    public string AnimsDirPath { get; init; } = string.Empty;
    public string SpriteSheetPath { get; init; } = string.Empty;
    public string BaseSpritePath { get; init; } = string.Empty;
    public string PartsBodyPath { get; init; } = string.Empty;
    public string PartsMainWeaponPath { get; init; } = string.Empty;
    public string PartsSubWeaponPath { get; init; } = string.Empty;

    public Color AccentColor { get; init; } = Colors.White;
    public Color AuraLightColor { get; init; } = new Color(1.0f, 0.78f, 0.42f, 1.0f);
    public Color WeaponTrailColor { get; init; } = Colors.White;

    /// <summary>True if the original sprite artwork faces Right (+X); false if it faces Left (-X).</summary>
    public bool DefaultFacingRight { get; init; }

    /// <summary>True when weapon_sub belongs behind body (e.g. archer quiver, flame_rogue foxfire tail).</summary>
    public bool SubWeaponBehindBody { get; init; }

    /// <summary>Main weapon pivot position in pixels relative to RigRoot foot baseline (64, 118) in native-left space.</summary>
    public Vector2I MainWeaponAttachOffset { get; init; }

    /// <summary>Top-left sprite offset of cropped weapon_main.png relative to its grip pivot.</summary>
    public Vector2I MainWeaponSpriteOffset { get; init; }

    /// <summary>Sub weapon pivot position in pixels relative to RigRoot foot baseline (64, 118) in native-left space.</summary>
    public Vector2I SubWeaponAttachOffset { get; init; }

    /// <summary>Top-left sprite offset of cropped weapon_sub.png relative to its mount pivot.</summary>
    public Vector2I SubWeaponSpriteOffset { get; init; }

    /// <summary>Weapon trail center offset relative to RigRoot foot baseline (64, 118) in native-left space.</summary>
    public Vector2I WeaponTrailOffset { get; init; } = new Vector2I(-18, -32);

    /// <summary>Weapon tip / projectile spawn offset relative to RigRoot foot baseline (64, 118) in native-left space (-X is forward).</summary>
    public Vector2I MuzzlePixelOffset { get; init; } = new Vector2I(-38, -36);

    /// <summary>True for ranged basic attacks (archer, priest, fire_elementalist); false for melee (paladin, flame_rogue).</summary>
    public bool IsRangedBasicAttack { get; init; }

    /// <summary>Row index inside vfx_basic_proj.png (0 = Arrow, 1 = Holy Bolt, 2 = Fireball).</summary>
    public int BasicProjectileRow { get; init; }

    /// <summary>Class-specific display labels for bottom HUD slots (pure display layer; never mutates Skills core).</summary>
    public string HudBasicName { get; init; } = "기본 무기 타격";
    public string HudSkillQName { get; init; } = "회전베기";
    public string HudSkillQTagOverride { get; init; } = string.Empty;
    public string HudSkillEName { get; init; } = "질풍 돌진";
    public string HudSkillRName { get; init; } = "성광 가드";

    public int SheetCols { get; init; } = 4;
    public int SheetRows { get; init; } = 4;
    public int RigCanvasSize { get; init; } = 128;
    public Vector2I FootPivotPixel { get; init; } = new Vector2I(64, 118);

    /// <summary>128x128 high-density pixel art scaled so ~76px body height matches ~0.97m SD hero scale against 128 PPU terrain.</summary>
    public float PixelSize { get; init; } = 0.0128f;

    /// <summary>128x128 frame with foot baseline y=118 (54px below center y=64) -> feet sit flush at Y=0.</summary>
    public Vector2 SpriteOffset { get; init; } = new Vector2(0.0f, 54.0f);

    public string FullLabel => string.IsNullOrEmpty(Subtitle)
        ? DisplayName
        : $"{DisplayName} ({Subtitle})";
}
