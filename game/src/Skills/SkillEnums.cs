#nullable enable
using System;
using System.Collections.Generic;

namespace Fronteris.Skills;

public enum SkillBranch
{
    Core = 0,
    Attack = 1,
    Defense = 2,
    Specialization = 3,
    Utility = 4,
    Support = 5,
    Mobility = 6,
}

public enum SkillNodeKind
{
    Core = 0,
    Active = 1,
    Passive = 2,
    Evolution = 3,
    Bridge = 4,
}

[Flags]
public enum SkillTag
{
    None = 0,
    Attack = 1 << 0,
    Melee = 1 << 1,
    AoE = 1 << 2,
    Projectile = 1 << 3,
    Mobility = 1 << 4,
    Dash = 1 << 5,
    Defense = 1 << 6,
    Flame = 1 << 7,
    Holy = 1 << 8,
}

public enum SkillSlot
{
    None = 0,
    ActiveQ = 1,
    ActiveE = 2,
    ActiveR = 3,
}

[Flags]
public enum SkillBehaviorFlags
{
    None = 0,
    CrimsonVortex = 1 << 0,
    CrescentProjectile = 1 << 1,
    CycloneDash = 1 << 2,
    CounterSlash = 1 << 3,
    ThornsBurst = 1 << 4,
}

public static class SkillDisplayText
{
    public static string BranchName(SkillBranch branch) => branch switch
    {
        SkillBranch.Core => "핵심",
        SkillBranch.Attack => "공격",
        SkillBranch.Defense => "방어",
        SkillBranch.Specialization => "특화",
        SkillBranch.Utility => "유틸",
        SkillBranch.Support => "지원",
        SkillBranch.Mobility => "기동",
        _ => branch.ToString(),
    };

    public static string KindName(SkillNodeKind kind) => kind switch
    {
        SkillNodeKind.Core => "핵심",
        SkillNodeKind.Active => "액티브",
        SkillNodeKind.Passive => "패시브",
        SkillNodeKind.Evolution => "진화",
        SkillNodeKind.Bridge => "융합",
        _ => kind.ToString(),
    };

    public static string SlotName(SkillSlot slot) => slot switch
    {
        SkillSlot.ActiveQ => "Q",
        SkillSlot.ActiveE => "E",
        SkillSlot.ActiveR => "R",
        _ => "-",
    };

    public static string TagName(SkillTag singleTag) => singleTag switch
    {
        SkillTag.Attack => "공격",
        SkillTag.Melee => "근접",
        SkillTag.AoE => "광역",
        SkillTag.Projectile => "투사체",
        SkillTag.Mobility => "기동",
        SkillTag.Dash => "돌진",
        SkillTag.Defense => "방어",
        SkillTag.Flame => "화염",
        SkillTag.Holy => "성광",
        _ => string.Empty,
    };

    public static IReadOnlyList<SkillTag> EnumerateTags(SkillTag mask)
    {
        var list = new List<SkillTag>();
        SkillTag[] ordered =
        {
            SkillTag.Attack,
            SkillTag.Melee,
            SkillTag.AoE,
            SkillTag.Projectile,
            SkillTag.Mobility,
            SkillTag.Dash,
            SkillTag.Defense,
            SkillTag.Flame,
            SkillTag.Holy,
        };
        foreach (SkillTag tag in ordered)
        {
            if ((mask & tag) != 0)
            {
                list.Add(tag);
            }
        }
        return list;
    }

    public static string FormatTagSummary(SkillTag mask)
    {
        IReadOnlyList<SkillTag> tags = EnumerateTags(mask);
        if (tags.Count == 0)
        {
            return "-";
        }
        var names = new string[tags.Count];
        for (int i = 0; i < tags.Count; i++)
        {
            names[i] = TagName(tags[i]);
        }
        return string.Join(" · ", names);
    }
}
