#nullable enable
using Fronteris.World;
using Godot;

namespace Fronteris.Lookdev;

public partial class SkillTargetDummy : StaticBody3D, IDamageableTarget
{
    public const string TargetGroup = "skill_targets";
    public const string StaggerIconTexturePath = "res://assets/vfx/status/vfx_status_stagger.png";
    public const float DefaultStaggerDuration = 0.85f;
    private static readonly Color StaggerTintColor = new(0.86f, 0.78f, 0.60f, 1.0f);

    public Vector3 GetTargetWorldPosition() => GlobalPosition;
    public ulong GetTargetInstanceId() => GetInstanceId();

    [Export] public Node3D? VisualPivot { get; set; }
    [Export] public MeshInstance3D? TorsoMesh { get; set; }
    [Export] public float StaggerDuration { get; set; } = DefaultStaggerDuration;
    [Export] public float StaggerIconHeight { get; set; } = 1.54f;

    public int TotalHitsReceived { get; private set; }
    public int LastDamageReceived { get; private set; }
    public bool IsStaggered => _cc.IsStaggered;
    public CrowdControlType ActiveCrowdControl => _cc.ActiveType;
    public bool IsStaggerIconVisible => _staggerIcon != null && _staggerIcon.Visible;
    public float CurrentTiltDegrees => VisualPivot != null ? Mathf.RadToDeg(VisualPivot.Rotation.Z) : 0.0f;

    private readonly CrowdControlController _cc = new();
    private StandardMaterial3D? _torsoRuntimeMat;
    private Color _baseAlbedo = new Color(0.76f, 0.64f, 0.44f, 1.0f);
    private Sprite3D? _staggerIcon;
    private float _staggerIconTimer;
    private int _staggerIconFrame;

    private float _shakeRemaining;
    private float _shakeStepTimer;
    private int _shakeStep;
    private float _shakeAmp = 0.055f;
    private float _flashTime;
    private Font? _popupFont;

    // Live collision-free popup registry so simultaneous/multi-wave piercing hits across adjacent targets
    // can NEVER collide into "10000" blobs!
    private static readonly System.Collections.Generic.List<Label3D> ActivePopups = new();
    private static int _globalPopupCounter;

    public override void _Ready()
    {
        AddToGroup(TargetGroup);

        _popupFont = new SystemFont
        {
            FontNames = new[] { "Malgun Gothic", "NanumGothic", "Noto Sans KR", "Sans-Serif" },
            FontWeight = 700,
        };

        if (TorsoMesh != null)
        {
            Material? active = TorsoMesh.GetActiveMaterial(0);
            if (active is StandardMaterial3D sm)
            {
                _torsoRuntimeMat = (StandardMaterial3D)sm.Duplicate();
                _baseAlbedo = _torsoRuntimeMat.AlbedoColor;
            }
            else
            {
                _torsoRuntimeMat = new StandardMaterial3D
                {
                    AlbedoColor = _baseAlbedo,
                    Roughness = 0.85f,
                };
            }
            TorsoMesh.MaterialOverride = _torsoRuntimeMat;
        }

        _staggerIcon = CreateOverheadStaggerIcon(StaggerIconHeight);
        AddChild(_staggerIcon);
    }

    internal static Sprite3D CreateOverheadStaggerIcon(float heightY)
    {
        Texture2D? tex = null;
        if (ResourceLoader.Exists(StaggerIconTexturePath))
        {
            tex = ResourceLoader.Load<Texture2D>(StaggerIconTexturePath);
        }
        else if (FileAccess.FileExists(StaggerIconTexturePath))
        {
            Image img = new Image();
            if (img.Load(ProjectSettings.GlobalizePath(StaggerIconTexturePath)) == Error.Ok && !img.IsEmpty())
            {
                tex = ImageTexture.CreateFromImage(img);
            }
        }

        return new Sprite3D
        {
            Name = "OverheadStaggerIcon",
            Texture = tex,
            Hframes = 6,
            Vframes = 1,
            Frame = 0,
            PixelSize = 0.0145f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            Shaded = false,
            DoubleSided = true,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            RenderPriority = 8,
            Position = new Vector3(0.0f, heightY, 0.0f),
            Visible = false,
        };
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        if (_cc.IsActive)
        {
            bool ended = _cc.Update(dt);
            if (!ended && _cc.IsActive)
            {
                StaggerVisualSample vis = _cc.EvaluateStaggerVisual();
                if (VisualPivot != null)
                {
                    VisualPivot.Position = new Vector3(vis.OffsetX, 0.0f, 0.0f);
                    VisualPivot.Rotation = new Vector3(0.0f, 0.0f, vis.TiltRadians);
                    VisualPivot.Scale = new Vector3(vis.ScaleX, vis.ScaleY, 1.0f);
                }

                if (_torsoRuntimeMat != null)
                {
                    if (vis.IsHitFlash)
                    {
                        _torsoRuntimeMat.AlbedoColor = Colors.White;
                        _torsoRuntimeMat.EmissionEnabled = true;
                        _torsoRuntimeMat.Emission = Colors.White;
                        _torsoRuntimeMat.EmissionEnergyMultiplier = 3.6f;
                    }
                    else
                    {
                        float luma = _baseAlbedo.R * 0.299f + _baseAlbedo.G * 0.587f + _baseAlbedo.B * 0.114f;
                        Color desat = _baseAlbedo.Lerp(new Color(luma * 0.78f, luma * 0.78f, luma * 0.78f, 1.0f), vis.TintDesaturate);
                        _torsoRuntimeMat.AlbedoColor = desat.Lerp(StaggerTintColor * 0.82f, vis.TintAmount);
                        _torsoRuntimeMat.EmissionEnabled = true;
                        _torsoRuntimeMat.Emission = new Color(0.92f, 0.82f, 0.52f, 1.0f);
                        _torsoRuntimeMat.EmissionEnergyMultiplier = 0.22f * vis.TintAmount;
                    }
                }

                if (_staggerIcon != null)
                {
                    _staggerIcon.Visible = true;
                    _staggerIconTimer += dt;
                    if (_staggerIconTimer >= 0.10f)
                    {
                        _staggerIconTimer -= 0.10f;
                        _staggerIconFrame = (_staggerIconFrame + 1) % 6;
                        _staggerIcon.Frame = _staggerIconFrame;
                    }
                }
                return;
            }

            // Stagger ended -> smoothly return to neutral pose, material, and hide overhead icon
            ResetVisualState();
            return;
        }

        // Standard non-stagger crisp stepped pixel-style horizontal jitter
        if (_shakeRemaining > 0.0f && VisualPivot != null)
        {
            _shakeRemaining = Mathf.Max(0.0f, _shakeRemaining - dt);
            _shakeStepTimer -= dt;
            if (_shakeStepTimer <= 0.0f)
            {
                _shakeStepTimer = 0.032f;
                _shakeStep++;
                float sign = (_shakeStep % 2 == 0) ? 1.0f : -1.0f;
                float decay = Mathf.Clamp(_shakeRemaining / 0.18f, 0.25f, 1.0f);
                VisualPivot.Position = new Vector3(sign * _shakeAmp * decay, 0.0f, 0.0f);
                VisualPivot.Rotation = new Vector3(0.0f, 0.0f, -sign * 0.055f * decay);
            }
            if (_shakeRemaining <= 0.0f)
            {
                VisualPivot.Position = Vector3.Zero;
                VisualPivot.Rotation = Vector3.Zero;
                VisualPivot.Scale = Vector3.One;
            }
        }

        // Crisp 2-frame pure white hit flash recovery
        if (_flashTime > 0.0f && _torsoRuntimeMat != null)
        {
            _flashTime -= dt;
            if (_flashTime <= 0.0f)
            {
                _torsoRuntimeMat.EmissionEnabled = false;
                _torsoRuntimeMat.AlbedoColor = _baseAlbedo;
            }
        }
    }

    private void ResetVisualState()
    {
        if (VisualPivot != null)
        {
            VisualPivot.Position = Vector3.Zero;
            VisualPivot.Rotation = Vector3.Zero;
            VisualPivot.Scale = Vector3.One;
        }
        if (_torsoRuntimeMat != null)
        {
            _torsoRuntimeMat.EmissionEnabled = false;
            _torsoRuntimeMat.AlbedoColor = _baseAlbedo;
        }
        if (_staggerIcon != null)
        {
            _staggerIcon.Visible = false;
            _staggerIcon.Frame = 0;
        }
        _flashTime = 0.0f;
        _shakeRemaining = 0.0f;
    }

    public void TakeHit(int damage, Vector3 hitFromWorldPos, Color accentColor, bool isStagger = false)
    {
        TotalHitsReceived++;
        LastDamageReceived = damage;

        if (isStagger)
        {
            float recoilDirX = GlobalPosition.X - hitFromWorldPos.X;
            _cc.Apply(CrowdControlType.Stagger, StaggerDuration, recoilDirX);
            _staggerIconTimer = 0.0f;
            _staggerIconFrame = 0;
            if (_staggerIcon != null)
            {
                _staggerIcon.Frame = 0;
                _staggerIcon.Visible = true;
            }
            // Apply initial impact frame immediately so even same-frame captures show recoil + white flash!
            StaggerVisualSample initVis = _cc.EvaluateStaggerVisual();
            if (VisualPivot != null)
            {
                VisualPivot.Position = new Vector3(initVis.OffsetX, 0.0f, 0.0f);
                VisualPivot.Rotation = new Vector3(0.0f, 0.0f, initVis.TiltRadians);
                VisualPivot.Scale = new Vector3(initVis.ScaleX, initVis.ScaleY, 1.0f);
            }
            if (_torsoRuntimeMat != null)
            {
                _torsoRuntimeMat.AlbedoColor = Colors.White;
                _torsoRuntimeMat.EmissionEnabled = true;
                _torsoRuntimeMat.Emission = Colors.White;
                _torsoRuntimeMat.EmissionEnergyMultiplier = 3.6f;
            }
        }
        else
        {
            _shakeRemaining = 0.18f;
            _shakeAmp = 0.055f;
            _shakeStepTimer = 0.0f;
            _shakeStep = 0;

            if (_torsoRuntimeMat != null && !_cc.IsActive)
            {
                _flashTime = 0.065f;
                _torsoRuntimeMat.AlbedoColor = Colors.White;
                _torsoRuntimeMat.EmissionEnabled = true;
                _torsoRuntimeMat.Emission = Colors.White;
                _torsoRuntimeMat.EmissionEnergyMultiplier = 3.8f;
            }
        }

        SpawnDamagePopup(damage, hitFromWorldPos, accentColor);
    }

    internal static Vector3 FindCollisionFreePopupPosition(Vector3 targetWorldPos, Vector3 hitFromWorldPos, Camera3D? camera = null)
    {
        ActivePopups.RemoveAll(p => !GodotObject.IsInstanceValid(p));

        Vector3 away = new Vector3(targetWorldPos.X - hitFromWorldPos.X, 0.0f, targetWorldPos.Z - hitFromWorldPos.Z);
        float awayX = away.LengthSquared() > 0.01f ? Mathf.Sign(away.X) * 0.22f : 0.18f;
        int seed = _globalPopupCounter++;

        // Wide 4-column x 5-row candidate grid; evaluates ACTUAL 2D screen-space separation via Camera3D.UnprojectPosition
        // so targets at different Z depths (projected at -38 deg pitch) NEVER overlap on screen!
        float[] cols = { -0.86f, -0.28f, 0.30f, 0.88f };
        float[] rows = { 0.0f, 0.42f, 0.84f, 1.26f, 1.68f };

        Vector3 bestPos = targetWorldPos + new Vector3(awayX, 1.46f, -0.14f);
        float bestMinClearance = -1.0f;

        for (int r = 0; r < rows.Length; r++)
        {
            for (int cIdx = 0; cIdx < cols.Length; cIdx++)
            {
                int c = (cIdx + seed) % cols.Length;
                float x = awayX + cols[c] + ((r % 2 == 1) ? 0.16f : 0.0f);
                // Keep damage popups cleanly above the overhead pixel CC icon (y ~ 1.54m)
                float y = 1.66f + rows[r];
                Vector3 cand = new Vector3(targetWorldPos.X + x, targetWorldPos.Y + y, targetWorldPos.Z - 0.14f);
                Vector2 candScreen = camera != null ? camera.UnprojectPosition(cand) : Vector2.Zero;

                float minClearance = float.MaxValue;
                foreach (Label3D live in ActivePopups)
                {
                    Vector3 lp = live.GlobalPosition;
                    float normDist;
                    if (camera != null)
                    {
                        Vector2 liveScreen = camera.UnprojectPosition(lp);
                        // Require >= 76px horizontal OR >= 42px vertical clearance in 1280x720 screen space!
                        float dxPx = (candScreen.X - liveScreen.X) / 76.0f;
                        float dyPx = (candScreen.Y - liveScreen.Y) / 42.0f;
                        normDist = Mathf.Sqrt(dxPx * dxPx + dyPx * dyPx);
                    }
                    else
                    {
                        float dx = (cand.X - lp.X) / 0.56f;
                        float dy = ((cand.Y - lp.Y) * 0.78f - (cand.Z - lp.Z) * 0.62f) / 0.36f;
                        normDist = Mathf.Sqrt(dx * dx + dy * dy);
                    }
                    if (normDist < minClearance)
                    {
                        minClearance = normDist;
                    }
                }

                if (minClearance >= 1.10f)
                {
                    return cand;
                }
                if (minClearance > bestMinClearance)
                {
                    bestMinClearance = minClearance;
                    bestPos = cand;
                }
            }
        }
        return bestPos;
    }

    internal static void RegisterLivePopup(Label3D popup)
    {
        ActivePopups.RemoveAll(p => !GodotObject.IsInstanceValid(p));
        ActivePopups.Add(popup);
    }

    private void SpawnDamagePopup(int damage, Vector3 hitFromWorldPos, Color color)
    {
        Camera3D? cam = GetViewport()?.GetCamera3D();
        Vector3 startPos = FindCollisionFreePopupPosition(GlobalPosition, hitFromWorldPos, cam);

        var popup = new Label3D
        {
            Text = $"{damage}",
            Font = _popupFont,
            FontSize = 31,
            OutlineSize = 10,
            Modulate = color,
            OutlineModulate = new Color(0.04f, 0.03f, 0.06f, 0.98f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            PixelSize = 0.0070f,
            TopLevel = true,
        };

        AddChild(popup);
        popup.GlobalPosition = startPos;
        RegisterLivePopup(popup);

        // Uniform constant-rate upward drift (+0.84m over 0.66s) keeps vertical spacing invariant as popups rise!
        Tween tw = CreateTween();
        tw.SetParallel(true);
        tw.TweenProperty(popup, "global_position", startPos + new Vector3(0.0f, 0.84f, 0.0f), 0.66f)
            .SetTrans(Tween.TransitionType.Linear);
        tw.TweenProperty(popup, "modulate:a", 0.0f, 0.30f)
            .SetDelay(0.36f);
        tw.Chain().TweenCallback(Callable.From(() =>
        {
            ActivePopups.Remove(popup);
            if (IsInstanceValid(popup)) popup.QueueFree();
        }));
    }
}
