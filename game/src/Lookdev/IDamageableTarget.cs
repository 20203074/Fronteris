#nullable enable
using Godot;

namespace Fronteris.Lookdev;

/// <summary>
/// Common combat target contract shared by SkillTargetDummy, FieldMonsterUnit, and HarvestableNode
/// so J/Q/E/R melee, AoE, and projectile attacks seamlessly interact with all world entities.
/// </summary>
public interface IDamageableTarget
{
    Vector3 GetTargetWorldPosition();
    ulong GetTargetInstanceId();
    void TakeHit(int damage, Vector3 hitFromWorldPos, Color accentColor, bool isStagger = false);
}
