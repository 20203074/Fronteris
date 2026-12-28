#nullable enable
using System;
using System.Collections.Generic;

namespace Fronteris.Skills;

public sealed class SkillBuildState
{
    public const int PresetCount = 3;

    public SkillTreeData Tree { get; }
    public int TotalSp { get; set; }
    public int ActivePresetIndex { get; private set; }

    private readonly Dictionary<string, int>[] _presetAllocations = new Dictionary<string, int>[PresetCount];

    public Dictionary<string, int> AllocatedLevels => _presetAllocations[ActivePresetIndex];

    public int SpentSp
    {
        get
        {
            int sum = 0;
            foreach (KeyValuePair<string, int> kv in AllocatedLevels)
            {
                if (kv.Value > 0 && Tree.TryGetNode(kv.Key, out SkillNodeData? node) && node != null)
                {
                    sum += kv.Value * node.SpCostPerLevel;
                }
            }
            return sum;
        }
    }

    public int RemainingSp => TotalSp - SpentSp;

    public SkillBuildState(SkillTreeData tree, int? totalSpOverride = null)
    {
        Tree = tree;
        TotalSp = totalSpOverride ?? tree.InitialSp;

        for (int i = 0; i < PresetCount; i++)
        {
            _presetAllocations[i] = CreateInitialAllocation(tree);
        }
        ActivePresetIndex = 0;
    }

    public int GetLevel(string nodeId)
    {
        return AllocatedLevels.TryGetValue(nodeId, out int lv) ? lv : 0;
    }

    public void SetLevelInternal(string nodeId, int level)
    {
        if (level <= 0)
        {
            AllocatedLevels.Remove(nodeId);
        }
        else
        {
            AllocatedLevels[nodeId] = level;
        }
    }

    public void ResetAll()
    {
        _presetAllocations[ActivePresetIndex] = CreateInitialAllocation(Tree);
    }

    public bool SwitchPreset(int presetIndex)
    {
        if (presetIndex < 0 || presetIndex >= PresetCount)
        {
            return false;
        }
        ActivePresetIndex = presetIndex;
        EnsureCoreAllocated(_presetAllocations[ActivePresetIndex]);
        return true;
    }

    public void SaveCurrentToPreset(int targetPresetIndex)
    {
        if (targetPresetIndex < 0 || targetPresetIndex >= PresetCount)
        {
            return;
        }
        _presetAllocations[targetPresetIndex] = new Dictionary<string, int>(AllocatedLevels, StringComparer.Ordinal);
        EnsureCoreAllocated(_presetAllocations[targetPresetIndex]);
    }

    public void CopyPreset(int sourceIndex, int targetIndex)
    {
        if (sourceIndex < 0 || sourceIndex >= PresetCount || targetIndex < 0 || targetIndex >= PresetCount)
        {
            return;
        }
        _presetAllocations[targetIndex] = new Dictionary<string, int>(_presetAllocations[sourceIndex], StringComparer.Ordinal);
        EnsureCoreAllocated(_presetAllocations[targetIndex]);
    }

    public IReadOnlyDictionary<string, int> GetPresetSnapshot(int presetIndex)
    {
        return _presetAllocations[presetIndex];
    }

    private static Dictionary<string, int> CreateInitialAllocation(SkillTreeData tree)
    {
        return new Dictionary<string, int>(StringComparer.Ordinal)
        {
            [tree.CoreNodeId] = 1,
        };
    }

    private void EnsureCoreAllocated(Dictionary<string, int> map)
    {
        if (!map.TryGetValue(Tree.CoreNodeId, out int lv) || lv < 1)
        {
            map[Tree.CoreNodeId] = 1;
        }
    }
}
