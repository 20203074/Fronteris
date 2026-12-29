#nullable enable
using Fronteris.Vfx;
using Godot;

namespace Fronteris.World;

/// <summary>
/// Mixed 3-mode map exit trigger:
///   - Boundary: auto-transitions on Area3D body entry (if unlocked)
///   - Interactable: [F] prompt at gate/door/stairs
///   - Portal: glowing pixel rune circle + [F] activation & traversal
/// </summary>
public partial class MapExitTrigger : Area3D, IWorldInteractable, IWorldStateRestorable
{
    [Export] public WorldExitKind ExitKind { get; set; } = WorldExitKind.Boundary;
    [Export] public string TargetRegionId { get; set; } = WorldGraphData.RegionTown;
    [Export] public string TargetSpawnName { get; set; } = "FromTutorial";
    [Export] public string ExitDisplayName { get; set; } = "거점 마을";
    [Export] public string RouteId { get; set; } = string.Empty;
    [Export] public string RequiredRelicId { get; set; } = string.Empty;
    [Export] public string RequiredRelicDisplayName { get; set; } = "숲의 인장";
    [Export] public string UnlockLandmarkId { get; set; } = string.Empty;
    [Export] public string PreviewNoticeText { get; set; } = string.Empty;
    [Export] public float InteractRadius { get; set; } = 2.6f;

    public bool IsUnlockedVisual { get; private set; }

    private WorldTransitionManager? _manager;
    private WorldProgressState? _progress;
    private Sprite3D? _portalRuneSprite;
    private PixelfxLoopNode? _portalRuneLoop;
    private PixelfxLoopNode? _portalRiftLoop;
    private OmniLight3D? _portalLight;
    private Label3D? _signLabel;
    private MeshInstance3D? _barrierMesh;
    private float _boundaryCooldown;
    private float _pulseTime;

    public Vector3 GetInteractWorldPosition() => GlobalPosition;
    public float GetInteractRadius() => InteractRadius;

    public bool CanInteract(WorldProgressState progress)
    {
        if (ExitKind != WorldExitKind.Boundary) return true;
        // Boundary exits that are sealed by a relic can be unlocked via [F]
        return !string.IsNullOrWhiteSpace(RequiredRelicId) && !progress.IsRouteUnlocked(RouteId, RequiredRelicId);
    }

    public string GetPromptText(WorldProgressState progress)
    {
        bool unlocked = progress.IsRouteUnlocked(RouteId, RequiredRelicId);
        if (!unlocked)
        {
            if (progress.HasRelic(RequiredRelicId))
            {
                return ExitKind == WorldExitKind.Portal
                    ? $"[F] {ExitDisplayName} 마법진 활성화 ({RequiredRelicDisplayName})"
                    : $"[F] {ExitDisplayName} 봉인 해제 ({RequiredRelicDisplayName})";
            }
            return $"봉인됨 — {RequiredRelicDisplayName} 필요";
        }

        return ExitKind switch
        {
            WorldExitKind.Portal => $"[F] {ExitDisplayName} 포탈 이동",
            WorldExitKind.Interactable => $"[F] {ExitDisplayName}(으)로 이동",
            _ => $"{ExitDisplayName} 방면",
        };
    }

    public override void _Ready()
    {
        AddToGroup("world_interactables");
        BodyEntered += OnBodyEntered;

        if (GetNodeOrNull<CollisionShape3D>("CollisionShape3D") == null)
        {
            AddChild(new CollisionShape3D
            {
                Name = "CollisionShape3D",
                Shape = new BoxShape3D { Size = new Vector3(2.4f, 2.0f, 2.4f) },
                Position = new Vector3(0.0f, 1.0f, 0.0f),
            });
        }

        _barrierMesh = GetNodeOrNull<MeshInstance3D>("SealedBarrierVisual");
        EnsurePortalOrMarkerVisual();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (_boundaryCooldown > 0.0f)
        {
            _boundaryCooldown = Mathf.Max(0.0f, _boundaryCooldown - dt);
        }

        // Hide 3D exit sign label when player is right beside the exit (bottom [F] prompt active) so it never touches Paladin's forehead!
        if (_signLabel != null && _manager?.Player != null)
        {
            Vector3 p = _manager.Player.GlobalPosition;
            float dist = new Vector2(p.X - GlobalPosition.X, p.Z - GlobalPosition.Z).Length();
            _signLabel.Visible = dist > InteractRadius || ExitKind == WorldExitKind.Boundary;
        }

        if (ExitKind == WorldExitKind.Portal && _portalRuneSprite != null)
        {
            _pulseTime += dt;
            float stepped = Mathf.Floor(_pulseTime * 8.0f) / 8.0f;
            _portalRuneSprite.RotationDegrees = new Vector3(-90.0f, stepped * (IsUnlockedVisual ? 32.0f : 8.0f), 0.0f);
            if (_portalLight != null && IsUnlockedVisual)
            {
                _portalLight.LightEnergy = 2.6f + Mathf.Sin(stepped * 5.0f) * 0.35f;
            }
        }
    }

    public void BindAndRestore(WorldTransitionManager manager, WorldProgressState progress)
    {
        _manager = manager;
        _progress = progress;
        _boundaryCooldown = 0.65f; // Grace window right after spawn so returning player doesn't bounce back
        RefreshLockVisual(progress);
    }

    private void OnBodyEntered(Node3D body)
    {
        if (ExitKind != WorldExitKind.Boundary) return;
        if (_boundaryCooldown > 0.0f || _manager == null || _progress == null) return;
        if (body != _manager.Player) return;
        if (_manager.IsTransitioning) return;

        bool unlocked = _progress.IsRouteUnlocked(RouteId, RequiredRelicId);
        if (!unlocked)
        {
            _boundaryCooldown = 1.2f;
            if (_progress.HasRelic(RequiredRelicId))
            {
                _manager.ShowToast($"{ExitDisplayName} 앞 — [F] 키로 {RequiredRelicDisplayName}을(를) 사용해 개방할 수 있습니다.");
            }
            else
            {
                _manager.ShowToast($"봉인됨 — {RequiredRelicDisplayName} 필요");
            }
            return;
        }

        _boundaryCooldown = 1.5f;
        TriggerTraversal(_manager);
    }

    public void Interact(WorldTransitionManager manager)
    {
        _manager = manager;
        _progress = manager.Progress;

        bool unlocked = _progress.IsRouteUnlocked(RouteId, RequiredRelicId);
        if (!unlocked)
        {
            if (!_progress.HasRelic(RequiredRelicId))
            {
                manager.ShowToast($"봉인됨 — {RequiredRelicDisplayName} 필요");
                return;
            }

            if (_progress.TryUnlockRoute(RouteId, RequiredRelicId, UnlockLandmarkId))
            {
                RefreshLockVisual(_progress);
                string verb = ExitKind == WorldExitKind.Portal ? "마법진 점화 · 활성화 완료!" : "봉인 해제 · 경로 개방 완료!";
                manager.ShowToast($"{ExitDisplayName} {verb}", 3.0f);
            }
            return;
        }

        TriggerTraversal(manager);
    }

    private void TriggerTraversal(WorldTransitionManager manager)
    {
        if (!string.IsNullOrWhiteSpace(RouteId) && string.IsNullOrWhiteSpace(RequiredRelicId))
        {
            manager.Progress.TryUnlockRoute(RouteId, null, UnlockLandmarkId);
        }

        if (manager.Graph.TryGetRegion(TargetRegionId, out WorldRegionDef? def) && def != null && def.IsPlayable)
        {
            manager.RequestTransition(TargetRegionId, TargetSpawnName);
        }
        else
        {
            string msg = !string.IsNullOrWhiteSpace(PreviewNoticeText)
                ? PreviewNoticeText
                : $"{ExitDisplayName} 연결 확인 (후속 탐험 지역 예정)";
            manager.ShowToast(msg, 3.0f);
        }
    }

    private void RefreshLockVisual(WorldProgressState progress)
    {
        IsUnlockedVisual = progress.IsRouteUnlocked(RouteId, RequiredRelicId);

        if (_barrierMesh != null)
        {
            _barrierMesh.Visible = !IsUnlockedVisual;
        }

        if (_portalRuneSprite != null)
        {
            _portalRuneSprite.Modulate = IsUnlockedVisual
                ? new Color(0.95f, 0.85f, 1.35f, 0.96f)
                : new Color(0.45f, 0.42f, 0.56f, 0.52f);
        }

        if (_portalRuneLoop != null)
        {
            _portalRuneLoop.Visible = IsUnlockedVisual;
        }
        if (_portalRiftLoop != null)
        {
            _portalRiftLoop.Visible = IsUnlockedVisual;
        }

        if (_portalLight != null)
        {
            _portalLight.Visible = IsUnlockedVisual;
            _portalLight.LightEnergy = IsUnlockedVisual ? 3.2f : 0.0f;
        }

        if (_signLabel != null)
        {
            if (ExitKind == WorldExitKind.Portal)
            {
                _signLabel.Text = IsUnlockedVisual ? $"◈ {ExitDisplayName} (활성)" : $"◇ {ExitDisplayName} (봉인)";
            }
            else if (!string.IsNullOrWhiteSpace(RequiredRelicId))
            {
                _signLabel.Text = IsUnlockedVisual ? $"→ {ExitDisplayName} (개방)" : $"✕ {ExitDisplayName} (봉인)";
            }
        }
    }

    private void EnsurePortalOrMarkerVisual()
    {
        var font = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 700,
        };

        if (ExitKind == WorldExitKind.Portal)
        {
            Texture2D? tex = ResourceLoader.Load<Texture2D>("res://assets/sprites/props/portal_rune.png");
            _portalRuneSprite = new Sprite3D
            {
                Name = "PortalRuneSprite",
                Texture = tex,
                PixelSize = 0.020f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                Shaded = false,
                DoubleSided = true,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(0.0f, 0.05f, 0.0f),
                RotationDegrees = new Vector3(-90.0f, 0.0f, 0.0f),
                Modulate = new Color(0.55f, 0.50f, 0.68f, 0.60f),
            };
            AddChild(_portalRuneSprite);

            // patch-gg/pixelfx arcane/rune-circle (floor) + arcane/portal (upright spiraling rift) when unlocked!
            _portalRuneLoop = new PixelfxLoopNode
            {
                Name = "PixelfxPortalRune",
                GroupName = "env",
                EffectKey = "portal_rune_circle",
                PixelSize = 0.024f,
                TintColor = new Color(0.95f, 0.86f, 1.0f, 1.0f),
                Billboard = false,
                SpriteOffset = new Vector3(0.0f, 0.08f, 0.0f),
                SpriteRotationDegrees = new Vector3(-90.0f, 0.0f, 0.0f),
                Visible = false,
            };
            AddChild(_portalRuneLoop);

            _portalRiftLoop = new PixelfxLoopNode
            {
                Name = "PixelfxPortalRift",
                GroupName = "env",
                EffectKey = "portal_rift",
                PixelSize = 0.022f,
                TintColor = new Color(0.96f, 0.90f, 1.0f, 1.0f),
                Billboard = true,
                SpriteOffset = new Vector3(0.0f, 1.15f, 0.0f),
                Visible = false,
            };
            AddChild(_portalRiftLoop);

            _portalLight = new OmniLight3D
            {
                Name = "PortalLight",
                Position = new Vector3(0.0f, 0.95f, 0.0f),
                LightColor = new Color(0.72f, 0.56f, 1.0f, 1.0f),
                LightEnergy = 0.0f,
                OmniRange = 7.2f,
                ShadowEnabled = false,
                Visible = false,
            };
            AddChild(_portalLight);
        }

        _signLabel = new Label3D
        {
            Name = "ExitSignLabel",
            Text = ExitKind == WorldExitKind.Portal ? $"◇ {ExitDisplayName}" : $"→ {ExitDisplayName}",
            Font = font,
            FontSize = 24,
            OutlineSize = 6,
            PixelSize = 0.0070f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Position = new Vector3(0.0f, 2.08f, -0.25f),
            Modulate = ExitKind == WorldExitKind.Portal
                ? new Color(0.84f, 0.74f, 1.0f, 0.95f)
                : new Color(0.98f, 0.92f, 0.72f, 0.94f),
            OutlineModulate = new Color(0.05f, 0.05f, 0.09f, 0.95f),
        };
        AddChild(_signLabel);
    }
}
