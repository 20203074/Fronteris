#nullable enable
using System;
using System.Collections.Generic;

namespace Fronteris.Skills;

public sealed class CompiledSkillSpec
{
    public string SkillId { get; init; } = string.Empty;
    public SkillSlot Slot { get; init; }
    public string DisplayName { get; set; } = string.Empty;
    public int Level { get; set; }
    public bool IsUnlocked => Level > 0;

    public SkillTag BaseTags { get; init; }
    public SkillTag EffectiveTags { get; set; }
    public SkillTag MutatedTags => EffectiveTags & ~BaseTags;

    public float DamageMultiplier { get; set; }
    public int HitCount { get; set; }
    public float Radius { get; set; }
    public float Cooldown { get; set; }
    public float Duration { get; set; }
    public int ProjectileCount { get; set; }
    public float MoveDistance { get; set; }
    public float BonusBurstMultiplier { get; set; }
    public int HealPerHit { get; set; }
    public SkillBehaviorFlags BehaviorFlags { get; set; }
}

public sealed class CompiledSkillLoadout
{
    public CompiledSkillSpec ActiveQ { get; }
    public CompiledSkillSpec ActiveE { get; }
    public CompiledSkillSpec ActiveR { get; }

    public IReadOnlyDictionary<SkillSlot, CompiledSkillSpec> BySlot { get; }
    public IReadOnlyDictionary<string, CompiledSkillSpec> BySkillId { get; }

    public CompiledSkillLoadout(CompiledSkillSpec activeQ, CompiledSkillSpec activeE, CompiledSkillSpec activeR)
    {
        ActiveQ = activeQ;
        ActiveE = activeE;
        ActiveR = activeR;

        BySlot = new Dictionary<SkillSlot, CompiledSkillSpec>
        {
            [SkillSlot.ActiveQ] = activeQ,
            [SkillSlot.ActiveE] = activeE,
            [SkillSlot.ActiveR] = activeR,
        };

        BySkillId = new Dictionary<string, CompiledSkillSpec>(StringComparer.Ordinal)
        {
            [activeQ.SkillId] = activeQ,
            [activeE.SkillId] = activeE,
            [activeR.SkillId] = activeR,
        };
    }

    public CompiledSkillSpec? GetBySlot(SkillSlot slot)
    {
        return BySlot.TryGetValue(slot, out CompiledSkillSpec? spec) ? spec : null;
    }

    public CompiledSkillSpec? GetBySkillId(string skillId)
    {
        return BySkillId.TryGetValue(skillId, out CompiledSkillSpec? spec) ? spec : null;
    }
}

public static class SkillCompiler
{
    public static CompiledSkillLoadout Compile(SkillTreeData tree, SkillBuildState state)
    {
        int wwLv = state.GetLevel(StarterSkillTreeFactory.AtkWhirlwindId);
        int dashLv = state.GetLevel(StarterSkillTreeFactory.MobDashId);
        int aegisLv = state.GetLevel(StarterSkillTreeFactory.DefAegisId);

        SkillNodeData wwNode = tree.GetNode(StarterSkillTreeFactory.AtkWhirlwindId);
        SkillNodeData dashNode = tree.GetNode(StarterSkillTreeFactory.MobDashId);
        SkillNodeData aegisNode = tree.GetNode(StarterSkillTreeFactory.DefAegisId);

        // =====================================================================
        // Base specs from Active skill levels
        // =====================================================================
        var specQ = new CompiledSkillSpec
        {
            SkillId = wwNode.Id,
            Slot = SkillSlot.ActiveQ,
            DisplayName = wwNode.DisplayName,
            Level = wwLv,
            BaseTags = wwNode.BaseTags,
            EffectiveTags = wwNode.BaseTags,
            DamageMultiplier = wwLv > 0 ? 1.0f + 0.20f * (wwLv - 1) : 1.0f,
            HitCount = 3,
            Radius = 1.8f,
            Cooldown = 4.0f,
            Duration = 0.55f,
            ProjectileCount = 0,
            MoveDistance = 0.0f,
            BonusBurstMultiplier = 0.0f,
            HealPerHit = 0,
            BehaviorFlags = SkillBehaviorFlags.None,
        };

        var specE = new CompiledSkillSpec
        {
            SkillId = dashNode.Id,
            Slot = SkillSlot.ActiveE,
            DisplayName = dashNode.DisplayName,
            Level = dashLv,
            BaseTags = dashNode.BaseTags,
            EffectiveTags = dashNode.BaseTags,
            DamageMultiplier = 0.0f,
            HitCount = 0,
            Radius = 0.0f,
            Cooldown = 3.0f,
            Duration = 0.22f,
            ProjectileCount = 0,
            MoveDistance = dashLv > 0 ? 3.2f + 0.5f * (dashLv - 1) : 3.2f,
            BonusBurstMultiplier = 0.0f,
            HealPerHit = 0,
            BehaviorFlags = SkillBehaviorFlags.None,
        };

        var specR = new CompiledSkillSpec
        {
            SkillId = aegisNode.Id,
            Slot = SkillSlot.ActiveR,
            DisplayName = aegisNode.DisplayName,
            Level = aegisLv,
            BaseTags = aegisNode.BaseTags,
            EffectiveTags = aegisNode.BaseTags,
            DamageMultiplier = aegisLv > 0 ? 0.70f + 0.15f * (aegisLv - 1) : 0.70f,
            HitCount = 1,
            Radius = 2.0f,
            Cooldown = 5.0f,
            Duration = 1.5f,
            ProjectileCount = 0,
            MoveDistance = 0.0f,
            BonusBurstMultiplier = 0.0f,
            HealPerHit = 0,
            BehaviorFlags = SkillBehaviorFlags.None,
        };

        var specs = new[] { specQ, specE, specR };

        // =====================================================================
        // PHASE 1: Tag mutations & structural behavior transforms (Evolutions & Bridges)
        // =====================================================================
        bool hasCrimson = state.GetLevel(StarterSkillTreeFactory.AtkEvoCrimsonId) > 0;
        bool hasCrescent = state.GetLevel(StarterSkillTreeFactory.AtkEvoCrescentId) > 0;
        bool hasCycloneDash = state.GetLevel(StarterSkillTreeFactory.BridgeCycloneDashId) > 0;
        bool hasCounterSlash = state.GetLevel(StarterSkillTreeFactory.BridgeCounterSlashId) > 0;
        int thornsLv = state.GetLevel(StarterSkillTreeFactory.DefThornsId);

        if (hasCrimson)
        {
            specQ.DisplayName = "핏빛 회오리";
            specQ.EffectiveTags |= SkillTag.Flame;
            specQ.HitCount = 5;
            specQ.Radius *= 1.25f;
            specQ.HealPerHit = 12;
            specQ.BehaviorFlags |= SkillBehaviorFlags.CrimsonVortex;
        }
        else if (hasCrescent)
        {
            specQ.DisplayName = "일식 참격파";
            specQ.EffectiveTags |= SkillTag.Projectile;
            specQ.DamageMultiplier = 2.60f;
            specQ.HitCount = 1;
            specQ.ProjectileCount = 1;
            specQ.BehaviorFlags |= SkillBehaviorFlags.CrescentProjectile;
        }

        if (hasCycloneDash)
        {
            specQ.EffectiveTags |= SkillTag.Mobility;
            specQ.MoveDistance = 2.6f;
            specQ.BehaviorFlags |= SkillBehaviorFlags.CycloneDash;
            if (!hasCrimson && !hasCrescent)
            {
                specQ.DisplayName = "폭풍 회전베기";
            }
        }

        if (thornsLv > 0)
        {
            specR.EffectiveTags |= SkillTag.Holy;
            specR.BehaviorFlags |= SkillBehaviorFlags.ThornsBurst;
            specR.BonusBurstMultiplier = 0.80f * thornsLv;
        }

        if (hasCounterSlash)
        {
            specR.DisplayName = "심판의 성광 가드";
            specR.EffectiveTags |= SkillTag.Attack | SkillTag.Melee;
            specR.BehaviorFlags |= SkillBehaviorFlags.CounterSlash;
        }

        // =====================================================================
        // PHASE 2: Tag-driven passive aggregation using FINAL EffectiveTags
        // =====================================================================
        int bladeLv = state.GetLevel(StarterSkillTreeFactory.AtkBladeId);
        int wideLv = state.GetLevel(StarterSkillTreeFactory.AtkWideId);
        int hasteLv = state.GetLevel(StarterSkillTreeFactory.MobHasteId);
        int multiProjLv = state.GetLevel(StarterSkillTreeFactory.MobMultiProjId);
        int fortLv = state.GetLevel(StarterSkillTreeFactory.DefFortitudeId);

        foreach (CompiledSkillSpec spec in specs)
        {
            if ((spec.EffectiveTags & SkillTag.Attack) != 0 && bladeLv > 0)
            {
                spec.DamageMultiplier *= 1.0f + 0.15f * bladeLv;
            }

            if ((spec.EffectiveTags & SkillTag.AoE) != 0 && wideLv > 0)
            {
                spec.Radius *= 1.0f + 0.20f * wideLv;
            }

            if ((spec.EffectiveTags & SkillTag.Mobility) != 0 && hasteLv > 0)
            {
                float cdrFactor = MathF.Max(0.25f, 1.0f - 0.12f * hasteLv);
                spec.Cooldown *= cdrFactor;
            }

            if ((spec.EffectiveTags & SkillTag.Projectile) != 0 && multiProjLv > 0)
            {
                spec.ProjectileCount += multiProjLv;
            }

            if ((spec.EffectiveTags & SkillTag.Defense) != 0 && fortLv > 0)
            {
                spec.Duration *= 1.0f + 0.25f * fortLv;
                spec.Radius *= 1.0f + 0.15f * fortLv;
            }
        }

        return new CompiledSkillLoadout(specQ, specE, specR);
    }
}
