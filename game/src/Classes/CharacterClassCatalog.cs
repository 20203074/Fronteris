#nullable enable
using System;
using System.Collections.Generic;
using Godot;

namespace Fronteris.Classes;

public static class CharacterClassCatalog
{
    public const string PaladinId = "paladin";
    public const string PriestId = "priest";
    public const string ArcherId = "archer";
    public const string FireElementalistId = "fire_elementalist";
    public const string FlameRogueId = "flame_rogue";

    public static IReadOnlyList<CharacterClassData> All { get; } = new[]
    {
        new CharacterClassData
        {
            Id = PaladinId,
            DisplayName = "성기사",
            Subtitle = "칼과 방패",
            AnimsDirPath = "res://assets/sprites/classes/paladin/anims",
            SpriteSheetPath = "res://assets/sprites/classes/paladin/sheet.png",
            BaseSpritePath = "res://assets/sprites/classes/paladin/base.png",
            PartsBodyPath = "res://assets/sprites/classes/paladin/parts/body.png",
            PartsMainWeaponPath = "res://assets/sprites/classes/paladin/parts/weapon_main.png",
            PartsSubWeaponPath = "res://assets/sprites/classes/paladin/parts/weapon_sub.png",
            AccentColor = new Color(1.0f, 0.85f, 0.42f, 1.0f),
            AuraLightColor = new Color(1.0f, 0.80f, 0.44f, 1.0f),
            WeaponTrailColor = new Color(1.0f, 0.92f, 0.62f, 1.0f),
            DefaultFacingRight = false,
            SubWeaponBehindBody = false,
            MainWeaponAttachOffset = new Vector2I(11, -21),
            MainWeaponSpriteOffset = new Vector2I(-21, -9),
            SubWeaponAttachOffset = new Vector2I(-23, -25),
            SubWeaponSpriteOffset = new Vector2I(-16, -18),
            WeaponTrailOffset = new Vector2I(-16, -28),
            MuzzlePixelOffset = new Vector2I(-34, -30),
            IsRangedBasicAttack = false,
            BasicProjectileRow = 0,
            HudBasicName = "성검 베기",
            HudSkillQName = "회전베기",
            HudSkillQTagOverride = "공격 · 근접 · 광역",
            HudSkillEName = "질풍 돌진",
            HudSkillRName = "성광 가드",
        },
        new CharacterClassData
        {
            Id = PriestId,
            DisplayName = "사제",
            Subtitle = "지팡이와 흰 비둘기",
            AnimsDirPath = "res://assets/sprites/classes/priest/anims",
            SpriteSheetPath = "res://assets/sprites/classes/priest/sheet.png",
            BaseSpritePath = "res://assets/sprites/classes/priest/base.png",
            PartsBodyPath = "res://assets/sprites/classes/priest/parts/body.png",
            PartsMainWeaponPath = "res://assets/sprites/classes/priest/parts/weapon_main.png",
            PartsSubWeaponPath = "res://assets/sprites/classes/priest/parts/weapon_sub.png",
            AccentColor = new Color(0.62f, 0.86f, 1.0f, 1.0f),
            AuraLightColor = new Color(0.68f, 0.86f, 1.0f, 1.0f),
            WeaponTrailColor = new Color(0.66f, 0.90f, 1.0f, 1.0f),
            DefaultFacingRight = false,
            SubWeaponBehindBody = false,
            MainWeaponAttachOffset = new Vector2I(-31, -33),
            MainWeaponSpriteOffset = new Vector2I(-22, -48),
            SubWeaponAttachOffset = new Vector2I(28, -47),
            SubWeaponSpriteOffset = new Vector2I(-11, -10),
            WeaponTrailOffset = new Vector2I(-24, -44),
            MuzzlePixelOffset = new Vector2I(-40, -64),
            IsRangedBasicAttack = true,
            BasicProjectileRow = 1,
            HudBasicName = "성광 탄환",
            HudSkillQName = "성광 심판",
            HudSkillQTagOverride = "원거리 · 성광 · 광역",
            HudSkillEName = "빛의 걸음",
            HudSkillRName = "성광 가드",
        },
        new CharacterClassData
        {
            Id = ArcherId,
            DisplayName = "아처",
            Subtitle = "활과 화살통",
            AnimsDirPath = "res://assets/sprites/classes/archer/anims",
            SpriteSheetPath = "res://assets/sprites/classes/archer/sheet.png",
            BaseSpritePath = "res://assets/sprites/classes/archer/base.png",
            PartsBodyPath = "res://assets/sprites/classes/archer/parts/body.png",
            PartsMainWeaponPath = "res://assets/sprites/classes/archer/parts/weapon_main.png",
            PartsSubWeaponPath = "res://assets/sprites/classes/archer/parts/weapon_sub.png",
            AccentColor = new Color(0.50f, 0.94f, 0.58f, 1.0f),
            AuraLightColor = new Color(0.66f, 0.94f, 0.62f, 1.0f),
            WeaponTrailColor = new Color(0.66f, 1.0f, 0.72f, 1.0f),
            DefaultFacingRight = false,
            SubWeaponBehindBody = true,
            MainWeaponAttachOffset = new Vector2I(-30, -34),
            MainWeaponSpriteOffset = new Vector2I(-19, -44),
            SubWeaponAttachOffset = new Vector2I(18, -25),
            SubWeaponSpriteOffset = new Vector2I(-7, -10),
            WeaponTrailOffset = new Vector2I(-28, -36),
            MuzzlePixelOffset = new Vector2I(-48, -36),
            IsRangedBasicAttack = true,
            BasicProjectileRow = 0,
            HudBasicName = "속사 화살",
            HudSkillQName = "질풍 일제사격",
            HudSkillQTagOverride = "원거리 · 관통 · 3연발",
            HudSkillEName = "바람 도약",
            HudSkillRName = "수호 결계",
        },
        new CharacterClassData
        {
            Id = FireElementalistId,
            DisplayName = "불의 정령술사",
            Subtitle = "마법서와 불꽃 정령",
            AnimsDirPath = "res://assets/sprites/classes/fire_elementalist/anims",
            SpriteSheetPath = "res://assets/sprites/classes/fire_elementalist/sheet.png",
            BaseSpritePath = "res://assets/sprites/classes/fire_elementalist/base.png",
            PartsBodyPath = "res://assets/sprites/classes/fire_elementalist/parts/body.png",
            PartsMainWeaponPath = "res://assets/sprites/classes/fire_elementalist/parts/weapon_main.png",
            PartsSubWeaponPath = "res://assets/sprites/classes/fire_elementalist/parts/weapon_sub.png",
            AccentColor = new Color(1.0f, 0.52f, 0.20f, 1.0f),
            AuraLightColor = new Color(1.0f, 0.56f, 0.24f, 1.0f),
            WeaponTrailColor = new Color(1.0f, 0.62f, 0.26f, 1.0f),
            DefaultFacingRight = false,
            SubWeaponBehindBody = false,
            MainWeaponAttachOffset = new Vector2I(-24, -34),
            MainWeaponSpriteOffset = new Vector2I(-18, -14),
            SubWeaponAttachOffset = new Vector2I(35, -47),
            SubWeaponSpriteOffset = new Vector2I(-9, -21),
            WeaponTrailOffset = new Vector2I(-24, -40),
            MuzzlePixelOffset = new Vector2I(-36, -44),
            IsRangedBasicAttack = true,
            BasicProjectileRow = 2,
            HudBasicName = "화염구 투척",
            HudSkillQName = "화염 폭풍",
            HudSkillQTagOverride = "원거리 · 화염 · 광역",
            HudSkillEName = "불꽃 도약",
            HudSkillRName = "화염 방벽",
        },
        new CharacterClassData
        {
            Id = FlameRogueId,
            DisplayName = "도적",
            Subtitle = "수인 · 불의 영혼",
            AnimsDirPath = "res://assets/sprites/classes/flame_rogue/anims",
            SpriteSheetPath = "res://assets/sprites/classes/flame_rogue/sheet.png",
            BaseSpritePath = "res://assets/sprites/classes/flame_rogue/base.png",
            PartsBodyPath = "res://assets/sprites/classes/flame_rogue/parts/body.png",
            PartsMainWeaponPath = "res://assets/sprites/classes/flame_rogue/parts/weapon_main.png",
            PartsSubWeaponPath = "res://assets/sprites/classes/flame_rogue/parts/weapon_sub.png",
            AccentColor = new Color(1.0f, 0.50f, 0.72f, 1.0f),
            AuraLightColor = new Color(1.0f, 0.54f, 0.70f, 1.0f),
            WeaponTrailColor = new Color(1.0f, 0.56f, 0.78f, 1.0f),
            DefaultFacingRight = false,
            SubWeaponBehindBody = true,
            MainWeaponAttachOffset = new Vector2I(-12, -34),
            MainWeaponSpriteOffset = new Vector2I(-11, -9),
            SubWeaponAttachOffset = new Vector2I(18, -32),
            SubWeaponSpriteOffset = new Vector2I(-7, -36),
            WeaponTrailOffset = new Vector2I(-22, -32),
            MuzzlePixelOffset = new Vector2I(-40, -34),
            IsRangedBasicAttack = false,
            BasicProjectileRow = 0,
            HudBasicName = "벚꽃 발도참",
            HudSkillQName = "화염 회전참",
            HudSkillQTagOverride = "공격 · 근접 · 연참",
            HudSkillEName = "그림자 질주",
            HudSkillRName = "여우불 장막",
        },
    };

    public static CharacterClassData Default => All[0];

    public static CharacterClassData GetByIndex(int index)
    {
        if (All.Count == 0)
        {
            throw new InvalidOperationException("CharacterClassCatalog has no registered classes.");
        }
        int wrapped = ((index % All.Count) + All.Count) % All.Count;
        return All[wrapped];
    }

    public static CharacterClassData? FindById(string id)
    {
        foreach (CharacterClassData cls in All)
        {
            if (string.Equals(cls.Id, id, StringComparison.Ordinal))
            {
                return cls;
            }
        }
        return null;
    }
}
