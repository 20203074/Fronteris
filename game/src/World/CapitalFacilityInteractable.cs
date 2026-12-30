#nullable enable
using Godot;

namespace Fronteris.World;

public enum CapitalFacilityKind
{
    MerchantShop = 0,
    BlacksmithForge = 1,
    BoundaryStele = 2,
}

/// <summary>
/// Diegetic proximity-only interactable for CHAPTER 01~03 world facilities:
/// - Merchant Stall -> opens lightweight Capital Shop overlay
/// - Blacksmith Forge & Anvil -> opens lightweight Blacksmith Equipment Crafting overlay
/// - World Boundary Stele -> displays a single diegetic traveler journal line (no tutorial popup wall!)
/// </summary>
public partial class CapitalFacilityInteractable : Node3D, IWorldInteractable
{
    [Export] public CapitalFacilityKind FacilityKind { get; set; } = CapitalFacilityKind.MerchantShop;
    [Export] public string DisplayName { get; set; } = "여행자 상점";
    [Export] public string DiegeticNote { get; set; } = "여기서부터는 지도 밖. 전이석이 있어야 돌아올 수 있다.";
    [Export] public string LandmarkId { get; set; } = string.Empty;
    [Export] public float InteractRadius { get; set; } = 2.8f;

    public Vector3 GetInteractWorldPosition() => GlobalPosition;
    public float GetInteractRadius() => InteractRadius;
    public bool CanInteract(WorldProgressState progress) => true;

    public string GetPromptText(WorldProgressState progress) => FacilityKind switch
    {
        CapitalFacilityKind.MerchantShop => "[F] 여행자 상점 열기",
        CapitalFacilityKind.BlacksmithForge => "[F] 대장간 장비 제작",
        CapitalFacilityKind.BoundaryStele => "[F] 오래된 여행자 석비 살펴보기",
        _ => $"[F] {DisplayName}",
    };

    public override void _Ready()
    {
        AddToGroup("world_interactables");
    }

    public void Interact(WorldTransitionManager manager)
    {
        if (!string.IsNullOrWhiteSpace(LandmarkId))
        {
            manager.Progress.DiscoverLandmark(LandmarkId);
        }

        switch (FacilityKind)
        {
            case CapitalFacilityKind.MerchantShop:
                manager.OpenFacilityOverlay(CapitalFacilityKind.MerchantShop);
                break;
            case CapitalFacilityKind.BlacksmithForge:
                manager.OpenFacilityOverlay(CapitalFacilityKind.BlacksmithForge);
                break;
            case CapitalFacilityKind.BoundaryStele:
                manager.ShowToast($"“{DiegeticNote}”", 4.2f);
                break;
        }
    }
}
