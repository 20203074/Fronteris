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

    private void SpawnDamagePopup(int damage, Vector3 hitFromWorldPos, Color color, bool isStagger)
    {
        var popup = new Label3D
        {
            Text = isStagger ? $"{damage}!\n[경직]" : $"{damage}",
            Font = _popupFont,
            FontSize = 38,
            OutlineSize = 10,
            Modulate = color,
            OutlineModulate = new Color(0.05f, 0.03f, 0.06f, 0.95f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            PixelSize = 0.0082f,
            TopLevel = true,
        };

        AddChild(popup);
        // Push popup above the hit dummy's head and cleanly away from the attacker so it never overlaps the Paladin!
        Vector3 away = new Vector3(GlobalPosition.X - hitFromWorldPos.X, 0.0f, GlobalPosition.Z - hitFromWorldPos.Z);
        float awayX = away.LengthSquared() > 0.01f ? Mathf.Sign(away.X) * 0.36f : 0.32f;
        float jitterX = ((TotalHitsReceived % 2 == 0) ? 0.18f : -0.14f) + (float)GD.RandRange(-0.08, 0.08);
        Vector3 startPos = GlobalPosition + new Vector3(awayX + jitterX, 1.68f, -0.10f);
        popup.GlobalPosition = startPos;

        Tween tw = CreateTween();
        tw.SetParallel(true);
        tw.TweenProperty(popup, "global_position", startPos + new Vector3(awayX * 0.35f, 0.78f, 0.0f), 0.72f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tw.TweenProperty(popup, "modulate:a", 0.0f, 0.42f)
            .SetDelay(0.30f);
        tw.Chain().TweenCallback(Callable.From(() => popup.QueueFree()));
    }
}
