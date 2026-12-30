#nullable enable
using Godot;

namespace Fronteris.Lookdev;

public partial class SkillTargetDummy : StaticBody3D, IDamageableTarget
{
    public const string TargetGroup = "skill_targets";

    public Vector3 GetTargetWorldPosition() => GlobalPosition;
    public ulong GetTargetInstanceId() => GetInstanceId();

    [Export] public Node3D? VisualPivot { get; set; }
    [Export] public MeshInstance3D? TorsoMesh { get; set; }

    public int TotalHitsReceived { get; private set; }
    public int LastDamageReceived { get; private set; }

    private StandardMaterial3D? _torsoRuntimeMat;
    private Color _baseAlbedo = new Color(0.76f, 0.64f, 0.44f, 1.0f);
    private float _shakeRemaining;
    private float _shakeStepTimer;
    private int _shakeStep;
    private float _shakeAmp = 0.06f;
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
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        // Crisp stepped pixel-style horizontal jitter instead of rubbery sinusoidal sway
        if (_shakeRemaining > 0.0f && VisualPivot != null)
        {
            _shakeRemaining = Mathf.Max(0.0f, _shakeRemaining - dt);
            _shakeStepTimer -= dt;
            if (_shakeStepTimer <= 0.0f)
            {
                _shakeStepTimer = 0.032f;
                _shakeStep++;
                float sign = (_shakeStep % 2 == 0) ? 1.0f : -1.0f;
                float decay = Mathf.Clamp(_shakeRemaining / 0.20f, 0.25f, 1.0f);
                VisualPivot.Position = new Vector3(sign * _shakeAmp * decay, 0.0f, 0.0f);
                VisualPivot.Rotation = new Vector3(0.0f, 0.0f, -sign * 0.06f * decay);
            }
            if (_shakeRemaining <= 0.0f)
            {
                VisualPivot.Position = Vector3.Zero;
                VisualPivot.Rotation = Vector3.Zero;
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

    public void TakeHit(int damage, Vector3 hitFromWorldPos, Color accentColor, bool isStagger = false)
    {
        TotalHitsReceived++;
        LastDamageReceived = damage;

        _shakeRemaining = isStagger ? 0.24f : 0.18f;
        _shakeAmp = isStagger ? 0.085f : 0.06f;
        _shakeStepTimer = 0.0f;
        _shakeStep = 0;

        // Intense 2-frame (~0.065s) pure white hit flash!
        if (_torsoRuntimeMat != null)
        {
            _flashTime = 0.065f;
            _torsoRuntimeMat.AlbedoColor = Colors.White;
            _torsoRuntimeMat.EmissionEnabled = true;
            _torsoRuntimeMat.Emission = Colors.White;
            _torsoRuntimeMat.EmissionEnergyMultiplier = 3.8f;
        }

        SpawnDamagePopup(damage, hitFromWorldPos, accentColor, isStagger);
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
                float y = 1.44f + rows[r];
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

    private void SpawnDamagePopup(int damage, Vector3 hitFromWorldPos, Color color, bool isStagger)
    {
        Camera3D? cam = GetViewport()?.GetCamera3D();
        Vector3 startPos = FindCollisionFreePopupPosition(GlobalPosition, hitFromWorldPos, cam);

        var popup = new Label3D
        {
            Text = isStagger ? $"{damage}!\n[경직]" : $"{damage}",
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
