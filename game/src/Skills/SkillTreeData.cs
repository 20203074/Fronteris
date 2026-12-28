#nullable enable
using System;
using System.Collections.Generic;

namespace Fronteris.Skills;

public readonly record struct SkillGraphEdge(string FromNodeId, string ToNodeId, int RequiredLevel, bool IsOrRequirement);

public sealed class SkillTreeData
{
    public string TreeId { get; }
    public string CoreNodeId { get; }
    public int InitialSp { get; }
    public IReadOnlyList<SkillNodeData> Nodes { get; }
    public IReadOnlyDictionary<string, SkillNodeData> NodesById { get; }
    public IReadOnlyList<SkillGraphEdge> Edges { get; }

    public SkillTreeData(string treeId, string coreNodeId, int initialSp, IReadOnlyList<SkillNodeData> nodes)
    {
        TreeId = treeId;
        CoreNodeId = coreNodeId;
        InitialSp = initialSp;
        Nodes = nodes;

        var map = new Dictionary<string, SkillNodeData>(nodes.Count, StringComparer.Ordinal);
        foreach (SkillNodeData n in nodes)
        {
            map[n.Id] = n;
        }
        NodesById = map;

        var edges = new List<SkillGraphEdge>();
        foreach (SkillNodeData n in nodes)
        {
            foreach (KeyValuePair<string, int> req in n.RequiredAll)
            {
                edges.Add(new SkillGraphEdge(req.Key, n.Id, req.Value, IsOrRequirement: false));
            }
            foreach (KeyValuePair<string, int> req in n.RequiredAny)
            {
                edges.Add(new SkillGraphEdge(req.Key, n.Id, req.Value, IsOrRequirement: true));
            }
        }
        Edges = edges;
    }

    public bool TryGetNode(string id, out SkillNodeData? node)
    {
        return NodesById.TryGetValue(id, out node);
    }

    public SkillNodeData GetNode(string id)
    {
        return NodesById[id];
    }
}
