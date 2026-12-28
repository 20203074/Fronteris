#nullable enable
using Godot;

namespace Fronteris.UI;

public partial class OpeningScreen : Control
{
    [ExportGroup("Node References")]
    [Export] public TextureRect? LightImage { get; set; }
    [Export] public TextureRect? DarkImage { get; set; }
    [Export] public ColorRect? FadeOverlay { get; set; }
    [Export] public Label? PromptLabel { get; set; }

    [ExportGroup("Timing")]
    [Export(PropertyHint.Range, "0.1,5.0,0.1")] public float FadeInDuration { get; set; } = 1.2f;
    [Export(PropertyHint.Range, "0.0,5.0,0.1")] public float HoldLightDuration { get; set; } = 1.4f;
    [Export(PropertyHint.Range, "0.2,6.0,0.1")] public float DissolveDuration { get; set; } = 2.2f;
    [Export(PropertyHint.Range, "0.1,3.0,0.1")] public float FadeOutDuration { get; set; } = 0.7f;

    [ExportGroup("Scene Flow")]
    [Export(PropertyHint.File, "*.tscn")] public string NextScenePath { get; set; } = "res://scenes/smoke_test.tscn";

    private ShaderMaterial? _darkShaderMaterial;
    private Tween? _introTween;
    private Tween? _promptTween;
    private bool _introFinished;
    private bool _isTransitioning;

    public override void _Ready()
    {
        if (DarkImage?.Material is ShaderMaterial shaderMat)
        {
            // 런타임에서 공유 리소스를 오염시키지 않도록 인스턴스 복제
            _darkShaderMaterial = (ShaderMaterial)shaderMat.Duplicate();
            DarkImage.Material = _darkShaderMaterial;
            SetDissolveProgress(0.0f);
        }
        else if (DarkImage != null)
        {
            // 셰이더를 붙이지 않은 경우 일반 알파 페이드로 폴백
            DarkImage.Modulate = new Color(1f, 1f, 1f, 0f);
        }

        if (FadeOverlay != null)
        {
            FadeOverlay.Color = new Color(0f, 0f, 0f, 1f);
            FadeOverlay.Visible = true;
        }

        if (PromptLabel != null)
        {
            PromptLabel.Modulate = new Color(1f, 1f, 1f, 0f);
        }

        PlayIntroSequence();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_isTransitioning)
        {
            return;
        }

        bool isAdvanceInput =
            (@event is InputEventKey key && key.Pressed && !key.Echo) ||
            (@event is InputEventMouseButton mouse && mouse.Pressed && mouse.ButtonIndex == MouseButton.Left) ||
            (@event is InputEventJoypadButton pad && pad.Pressed);

        if (!isAdvanceInput)
        {
            return;
        }

        GetViewport().SetInputAsHandled();

        if (!_introFinished)
        {
            SkipIntroToReadyState();
            return;
        }

        TransitionToNextScene();
    }

    private void PlayIntroSequence()
    {
        _introTween?.Kill();
        _introTween = CreateTween();

        // 1. 검은 화면 → 밝은 프론테리스 페이드인
        if (FadeOverlay != null)
        {
            _introTween.TweenProperty(FadeOverlay, "color:a", 0.0f, FadeInDuration)
                .SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.Out);
        }

        // 2. 밝은 화면 잠시 유지
        if (HoldLightDuration > 0.0f)
        {
            _introTween.TweenInterval(HoldLightDuration);
        }

        // 3. 어두운 일식 프론테리스로 전환 (셰이더 디졸브 또는 알파 크로스페이드)
        if (_darkShaderMaterial != null)
        {
            _introTween.TweenMethod(
                    Callable.From<float>(SetDissolveProgress),
                    0.0f,
                    1.0f,
                    DissolveDuration)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.InOut);
        }
        else if (DarkImage != null)
        {
            _introTween.TweenProperty(DarkImage, "modulate:a", 1.0f, DissolveDuration)
                .SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.InOut);
        }

        _introTween.TweenCallback(Callable.From(OnIntroFinished));
    }

    private void SkipIntroToReadyState()
    {
        _introTween?.Kill();

        if (FadeOverlay != null)
        {
            FadeOverlay.Color = new Color(0f, 0f, 0f, 0f);
        }

        if (_darkShaderMaterial != null)
        {
            SetDissolveProgress(1.0f);
        }
        else if (DarkImage != null)
        {
            DarkImage.Modulate = new Color(1f, 1f, 1f, 1f);
        }

        OnIntroFinished();
    }

    private void OnIntroFinished()
    {
        if (_introFinished)
        {
            return;
        }

        _introFinished = true;
        StartPromptBlink();
    }

    private void StartPromptBlink()
    {
        if (PromptLabel == null)
        {
            return;
        }

        _promptTween?.Kill();
        _promptTween = CreateTween().SetLoops();
        _promptTween.TweenProperty(PromptLabel, "modulate:a", 1.0f, 0.9f)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.InOut);
        _promptTween.TweenProperty(PromptLabel, "modulate:a", 0.25f, 0.9f)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.InOut);
    }

    private void TransitionToNextScene()
    {
        if (string.IsNullOrWhiteSpace(NextScenePath) || !ResourceLoader.Exists(NextScenePath))
        {
            GD.PushError($"[OpeningScreen] 다음 씬 경로를 찾을 수 없습니다: '{NextScenePath}'");
            return;
        }

        _isTransitioning = true;
        _introTween?.Kill();
        _promptTween?.Kill();

        var fadeOutTween = CreateTween();
        if (FadeOverlay != null)
        {
            fadeOutTween.TweenProperty(FadeOverlay, "color:a", 1.0f, FadeOutDuration)
                .SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.In);
        }

        fadeOutTween.TweenCallback(Callable.From(() =>
        {
            Error err = GetTree().ChangeSceneToFile(NextScenePath);
            if (err != Error.Ok)
            {
                GD.PushError($"[OpeningScreen] 씬 전환 실패 ({err}): '{NextScenePath}'");
                _isTransitioning = false;
            }
        }));
    }

    private void SetDissolveProgress(float value)
    {
        _darkShaderMaterial?.SetShaderParameter("progress", value);
    }
}