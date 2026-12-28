#nullable enable
using System.Collections.Generic;

namespace Fronteris.Skills;

public sealed class SkillNodeData
{
    public string Id { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public SkillBranch Branch { get; init; }
    public SkillNodeKind Kind { get; init; }
    public SkillSlot Slot { get; init; } = SkillSlot.None;

    /// <summary>Polar angle in degrees (0 = East, -90 = North/Top).</summary>
    public float AngleDeg { get; init; }

    /// <summary>Normalized radial distance [0.0 .. 1.0] from center Core node.</summary>
    public float RadiusNorm { get; init; }

    public int MaxLevel { get; init; } = 1;
    public int SpCostPerLevel { get; init; } = 1;

    /// <summary>AND prerequisites: all referenced nodes must meet minimum level.</summary>
    public IReadOnlyDictionary<string, int> RequiredAll { get; init; } = new Dictionary<string, int>();

    /// <summary>OR prerequisites: at least one referenced node must meet minimum level (used for boundary Bridges).</summary>
    public IReadOnlyDictionary<string, int> RequiredAny { get; init; } = new Dictionary<string, int>();

    /// <summary>Mutually exclusive group ID; allocating one node locks sibling nodes in the same group.</summary>
    public string? ExclusiveGroupId { get; init; }

    public SkillTag BaseTags { get; init; } = SkillTag.None;
    public SkillTag GrantedTags { get; init; } = SkillTag.None;
    public string? TargetSkillId { get; init; }

    /// <summary>Per-level human-readable summary strings (index 0 = Lv.1, index 1 = Lv.2, ...).</summary>
    public IReadOnlyList<string> ModifierSummaryPerLevel { get; init; } = System.Array.Empty<string>();

    public string GetNextLevelSummary(int currentLevel)
    {
        if (currentLevel >= MaxLevel)
        {
            return "최대 레벨 도달";
        }
        if (currentLevel >= 0 && currentLevel < ModifierSummaryPerLevel.Count)
        {
            return ModifierSummaryPerLevel[currentLevel];
        }
        return Description;
    }

    public string GetCurrentLevelSummary(int currentLevel)
    {
        if (currentLevel <= 0)
        {
            return "미투자";
        }
        int idx = currentLevel - 1;
        if (idx >= 0 && idx < ModifierSummaryPerLevel.Count)
        {
            return ModifierSummaryPerLevel[idx];
        }
        return Description;
    }
}
