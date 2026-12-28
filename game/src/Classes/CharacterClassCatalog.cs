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
            SpriteSheetPath = "res://assets/sprites/classes/paladin/sheet.png",
            BaseSpritePath = "res://assets/sprites/classes/paladin/base.png",
            AccentColor = new Color(1.0f, 0.85f, 0.42f, 1.0f),
            AuraLightColor = new Color(1.0f, 0.80f, 0.44f, 1.0f),
            DefaultFacingRight = false,
        },
        new CharacterClassData
        {
            Id = PriestId,
            DisplayName = "사제",
            Subtitle = "지팡이와 흰 비둘기",
            SpriteSheetPath = "res://assets/sprites/classes/priest/sheet.png",
            BaseSpritePath = "res://assets/sprites/classes/priest/base.png",
            AccentColor = new Color(0.62f, 0.86f, 1.0f, 1.0f),
            AuraLightColor = new Color(0.68f, 0.86f, 1.0f, 1.0f),
            DefaultFacingRight = false,
        },
        new CharacterClassData
        {
            Id = ArcherId,
            DisplayName = "아처",
            Subtitle = "활과 화살통",
            SpriteSheetPath = "res://assets/sprites/classes/archer/sheet.png",
            BaseSpritePath = "res://assets/sprites/classes/archer/base.png",
            AccentColor = new Color(0.50f, 0.92f, 0.58f, 1.0f),
            AuraLightColor = new Color(0.66f, 0.94f, 0.62f, 1.0f),
            DefaultFacingRight = false,
        },
        new CharacterClassData
        {
            Id = FireElementalistId,
            DisplayName = "불의 정령술사",
            Subtitle = "마법서와 불꽃 정령",
            SpriteSheetPath = "res://assets/sprites/classes/fire_elementalist/sheet.png",
            BaseSpritePath = "res://assets/sprites/classes/fire_elementalist/base.png",
            AccentColor = new Color(1.0f, 0.50f, 0.20f, 1.0f),
            AuraLightColor = new Color(1.0f, 0.54f, 0.24f, 1.0f),
            DefaultFacingRight = false,
        },
        new CharacterClassData
        {
            Id = FlameRogueId,
            DisplayName = "도적",
            Subtitle = "수인 · 불의 영혼",
            SpriteSheetPath = "res://assets/sprites/classes/flame_rogue/sheet.png",
            BaseSpritePath = "res://assets/sprites/classes/flame_rogue/base.png",
            AccentColor = new Color(1.0f, 0.48f, 0.66f, 1.0f),
            AuraLightColor = new Color(1.0f, 0.52f, 0.64f, 1.0f),
            DefaultFacingRight = false,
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
