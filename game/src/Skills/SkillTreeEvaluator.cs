#nullable enable
using System;
using System.Collections.Generic;

namespace Fronteris.Skills;

public readonly record struct SkillActionResult(bool Success, string Reason);

public sealed class SkillTreeEvaluator
{
    public SkillTreeData Tree { get; }
    public SkillBuildState State { get; }

    public SkillTreeEvaluator(SkillTreeData tree, SkillBuildState state)
    {
        Tree = tree;
        State = state;
    }

    public bool IsExcludedBySibling(string nodeId)
    {
        return IsExcludedBySibling(nodeId, State.AllocatedLevels, out _);
    }

    public bool IsExcludedBySibling(string nodeId, IReadOnlyDictionary<string, int> levels, out string? blockingSiblingId)
    {
        blockingSiblingId = null;
        if (!Tree.TryGetNode(nodeId, out SkillNodeData? node) || node == null)
        {
            return false;
        }
        if (string.IsNullOrEmpty(node.ExclusiveGroupId))
        {
            return false;
        }

        foreach (SkillNodeData other in Tree.Nodes)
        {
            if (other.Id == node.Id)
            {
                continue;
            }
            if (other.ExclusiveGroupId == node.ExclusiveGroupId && GetLevelFrom(levels, other.Id) > 0)
            {
                blockingSiblingId = other.Id;
                return true;
            }
        }
        return false;
    }

    public bool ArePrerequisitesMet(SkillNodeData node, IReadOnlyDictionary<string, int> levels)
    {
        foreach (KeyValuePair<string, int> req in node.RequiredAll)
        {
            if (GetLevelFrom(levels, req.Key) < req.Value)
            {
                return false;
            }
        }

        if (node.RequiredAny.Count > 0)
        {
            bool anySatisfied = false;
            foreach (KeyValuePair<string, int> req in node.RequiredAny)
            {
                if (GetLevelFrom(levels, req.Key) >= req.Value)
                {
                    anySatisfied = true;
                    break;
                }
            }
            if (!anySatisfied)
            {
                return false;
            }
        }

        return true;
    }

    public SkillActionResult CheckCanAllocate(string nodeId)
    {
        if (!Tree.TryGetNode(nodeId, out SkillNodeData? node) || node == null)
        {
            return new SkillActionResult(false, "존재하지 않는 노드입니다.");
        }

        int current = State.GetLevel(nodeId);
        if (current >= node.MaxLevel)
        {
            return new SkillActionResult(false, "이미 최대 레벨입니다.");
        }

        if (State.RemainingSp < node.SpCostPerLevel)
        {
            return new SkillActionResult(false, $"SP가 부족합니다 (필요: {node.SpCostPerLevel} SP).");
        }

        if (IsExcludedBySibling(nodeId, State.AllocatedLevels, out string? blocker))
        {
            string blockerName = blocker != null && Tree.TryGetNode(blocker, out SkillNodeData? bn) && bn != null
                ? bn.DisplayName
                : blocker ?? "배타 노드";
            return new SkillActionResult(false, $"배타 잠금: '{blockerName}'과(와) 동시 선택 불가.");
        }

        if (!ArePrerequisitesMet(node, State.AllocatedLevels))
        {
            return new SkillActionResult(false, "선행 노드 조건을 충족하지 못했습니다.");
        }

        // Verify reachability from Core after allocation
        var candidate = new Dictionary<string, int>(State.AllocatedLevels, StringComparer.Ordinal)
        {
            [nodeId] = current + 1,
        };
        if (!IsGraphConnectedFromCore(candidate))
        {
            return new SkillActionResult(false, "핵심 노드로부터 연결 경로가 없습니다.");
        }

        return new SkillActionResult(true, "투자 가능");
    }

    public bool CanAllocate(string nodeId) => CheckCanAllocate(nodeId).Success;

    public bool TryAllocate(string nodeId, out string reason)
    {
        SkillActionResult check = CheckCanAllocate(nodeId);
        reason = check.Reason;
        if (!check.Success)
        {
            return false;
        }

        int nextLevel = State.GetLevel(nodeId) + 1;
        State.SetLevelInternal(nodeId, nextLevel);
        return true;
    }

    public bool TryAllocate(string nodeId) => TryAllocate(nodeId, out _);

    public SkillActionResult CheckCanRefund(string nodeId)
    {
        if (!Tree.TryGetNode(nodeId, out SkillNodeData? node) || node == null)
        {
            return new SkillActionResult(false, "존재하지 않는 노드입니다.");
        }

        if (nodeId == Tree.CoreNodeId)
        {
            return new SkillActionResult(false, "핵심 노드는 환불할 수 없습니다.");
        }

        int current = State.GetLevel(nodeId);
        if (current <= 0)
        {
            return new SkillActionResult(false, "투자된 레벨이 없습니다.");
        }

        var candidate = new Dictionary<string, int>(State.AllocatedLevels, StringComparer.Ordinal);
        if (current - 1 <= 0)
        {
            candidate.Remove(nodeId);
        }
        else
        {
            candidate[nodeId] = current - 1;
        }

        // Every remaining allocated node (except Core) must still satisfy its RequiredAll and RequiredAny
        foreach (KeyValuePair<string, int> kv in candidate)
        {
            if (kv.Value <= 0 || kv.Key == Tree.CoreNodeId)
            {
                continue;
            }
            if (!Tree.TryGetNode(kv.Key, out SkillNodeData? remainingNode) || remainingNode == null)
            {
                continue;
            }
            if (!ArePrerequisitesMet(remainingNode, candidate))
            {
                return new SkillActionResult(false, $"환불 불가: '{remainingNode.DisplayName}'의 선행 조건이 깨집니다.");
            }
        }

        // Also enforce BFS graph connectivity from Core to prevent orphan cycles
        if (!IsGraphConnectedFromCore(candidate))
        {
            return new SkillActionResult(false, "환불 불가: 핵심 노드와의 연결이 끊어지는 고아 노드가 발생합니다.");
        }

        return new SkillActionResult(true, "환불 가능");
    }

    public bool CanRefund(string nodeId) => CheckCanRefund(nodeId).Success;

    public bool TryRefund(string nodeId, out string reason)
    {
        SkillActionResult check = CheckCanRefund(nodeId);
        reason = check.Reason;
        if (!check.Success)
        {
            return false;
        }

        int nextLevel = State.GetLevel(nodeId) - 1;
        State.SetLevelInternal(nodeId, nextLevel);
        return true;
    }

    public bool TryRefund(string nodeId) => TryRefund(nodeId, out _);

    private bool IsGraphConnectedFromCore(IReadOnlyDictionary<string, int> levels)
    {
        if (GetLevelFrom(levels, Tree.CoreNodeId) <= 0)
        {
            return false;
        }

        var activeNodes = new HashSet<string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, int> kv in levels)
        {
            if (kv.Value > 0 && Tree.NodesById.ContainsKey(kv.Key))
            {
                activeNodes.Add(kv.Key);
            }
        }

        var visited = new HashSet<string>(StringComparer.Ordinal) { Tree.CoreNodeId };
        var queue = new Queue<string>();
        queue.Enqueue(Tree.CoreNodeId);

        while (queue.Count > 0)
        {
            string current = queue.Dequeue();

            foreach (SkillGraphEdge edge in Tree.Edges)
            {
                if (edge.FromNodeId != current)
                {
                    continue;
                }
                if (!activeNodes.Contains(edge.ToNodeId) || visited.Contains(edge.ToNodeId))
                {
                    continue;
                }
                // Traverse only across active prerequisite edges whose parent level meets edge requirement
                if (GetLevelFrom(levels, current) < edge.RequiredLevel)
                {
                    continue;
                }

                visited.Add(edge.ToNodeId);
                queue.Enqueue(edge.ToNodeId);
            }
        }

        return visited.Count == activeNodes.Count;
    }

    private static int GetLevelFrom(IReadOnlyDictionary<string, int> levels, string nodeId)
    {
        return levels.TryGetValue(nodeId, out int lv) ? lv : 0;
    }
}
