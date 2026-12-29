#nullable enable
using Godot;

namespace Fronteris.World;

/// <summary>
/// Implemented by map entities that support [F] proximity interaction.
/// </summary>
public interface IWorldInteractable
{
    Vector3 GetInteractWorldPosition();
    float GetInteractRadius();
    bool CanInteract(WorldProgressState progress);
    string GetPromptText(WorldProgressState progress);
    void Interact(WorldTransitionManager manager);
}

/// <summary>
/// Implemented by map entities whose visual/active state must be restored from WorldProgressState on map load.
/// </summary>
public interface IWorldStateRestorable
{
    void BindAndRestore(WorldTransitionManager manager, WorldProgressState progress);
}
