#nullable enable
using Godot;

namespace Fronteris.Lookdev;

public partial class Hd2dCameraRig : Node3D
{
    [ExportGroup("Node References")]
    [Export] public Node3D? Target { get; set; }
    [Export] public Camera3D? Camera { get; set; }

    [ExportGroup("Quarter-View Follow")]
    [Export] public Vector3 FollowOffset { get; set; } = new Vector3(0.0f, 6.25f, 9.20f);
    [Export] public float PitchDegrees { get; set; } = -34.0f;
    [Export] public float FieldOfView { get; set; } = 28.0f;
    [Export] public float FollowSharpness { get; set; } = 7.5f;
    [Export(PropertyHint.Range, "0.1,1.0,0.05")] public float ZFollowRatio { get; set; } = 0.55f;
    [Export(PropertyHint.Range, "0.1,1.0,0.05")] public float YFollowRatio { get; set; } = 0.50f;

    [ExportGroup("Auto DoF Focus")]
    [Export] public float NearFocusMargin { get; set; } = 5.4f;
    [Export] public float FarFocusMargin { get; set; } = 3.6f;
    [Export] public float NearBlurTransition { get; set; } = 3.8f;
    [Export] public float FarBlurTransition { get; set; } = 6.2f;
    [Export] public float DofBlurAmount { get; set; } = 0.075f;

    public bool DofEnabled { get; private set; } = true;
    public float CurrentFocusDepth { get; private set; }
    public float CurrentNearDistance { get; private set; }
    public float CurrentFarDistance { get; private set; }

    private CameraAttributesPractical? _runtimeAttributes;
    private float _shakeIntensity;
    private float _shakeRemaining;
    private float _shakeDuration = 0.14f;
    private float _shakeStepTimer;
    private Vector3 _currentShakeOffset;
    private int _shakeTick;
    private bool _rideOverrideActive;
    private Vector3 _rideOffset;
    private Vector3 _rideRotDeg;
    private Vector3 _savedFollowOffset;
    private Vector3 _savedRotDeg;

    public void SetRideCameraOverride(Vector3 offset, float pitchDegrees, float yawDegrees)
    {
        if (!_rideOverrideActive)
        {
            _savedFollowOffset = FollowOffset;
            _savedRotDeg = Camera != null ? Camera.RotationDegrees : new Vector3(PitchDegrees, 0.0f, 0.0f);
        }
        _rideOverrideActive = true;
        _rideOffset = offset;
        _rideRotDeg = new Vector3(pitchDegrees, yawDegrees, 0.0f);
    }

    public void ClearRideCameraOverride()
    {
        if (!_rideOverrideActive) return;
        _rideOverrideActive = false;
        FollowOffset = _savedFollowOffset;
        if (Camera != null)
        {
            Camera.RotationDegrees = _savedRotDeg;
        }
    }

    public override void _Ready()
    {
        if (Camera != null)
        {
            Camera.Projection = Camera3D.ProjectionType.Perspective;
            Camera.Fov = FieldOfView;
            Camera.Near = 0.1f;
            Camera.Far = 120.0f;
            Camera.RotationDegrees = new Vector3(PitchDegrees, 0.0f, 0.0f);

            // Runtime duplicate so scene resource is never mutated
            if (Camera.Attributes is CameraAttributesPractical existing)
            {
                _runtimeAttributes = (CameraAttributesPractical)existing.Duplicate();
            }
            else
            {
                _runtimeAttributes = new CameraAttributesPractical();
            }

            _runtimeAttributes.DofBlurNearTransition = NearBlurTransition;
            _runtimeAttributes.DofBlurFarTransition = FarBlurTransition;
            _runtimeAttributes.DofBlurAmount = DofBlurAmount;
            Camera.Attributes = _runtimeAttributes;
        }

        SnapToTarget();
        ApplyDofEnabledState();
        UpdateAutoFocusDepth();
    }

    private Vector3 ComputeDesiredRigPosition()
    {
        Vector3 focusPos = GetTargetFocusPosition();
        if (_rideOverrideActive)
        {
            return focusPos + _rideOffset;
        }
        return new Vector3(
            focusPos.X + FollowOffset.X,
            0.56f + (focusPos.Y - 0.56f) * YFollowRatio + FollowOffset.Y,
            focusPos.Z * ZFollowRatio + FollowOffset.Z
        );
    }

    public override void _Process(double delta)
    {
        if (Target == null)
        {
            return;
        }

        Vector3 desiredRigPos = ComputeDesiredRigPosition();
        float t = 1.0f - Mathf.Exp(-FollowSharpness * (float)delta);
        GlobalPosition = GlobalPosition.Lerp(desiredRigPos, t);

        if (Camera != null && _rideOverrideActive)
        {
            Camera.RotationDegrees = Camera.RotationDegrees.Lerp(_rideRotDeg, t);
        }

        UpdateCameraShake((float)delta);
        UpdateAutoFocusDepth();
    }

    public void AddShake(float intensity, float duration = 0.14f)
    {
        _shakeIntensity = Mathf.Max(_shakeIntensity, intensity);
        _shakeDuration = Mathf.Max(0.05f, duration);
        _shakeRemaining = Mathf.Max(_shakeRemaining, _shakeDuration);
        _shakeStepTimer = 0.0f;
    }

    private void UpdateCameraShake(float dt)
    {
        if (Camera == null) return;

        if (_shakeRemaining <= 0.0f)
        {
            if (_currentShakeOffset.LengthSquared() > 0.00001f)
            {
                _currentShakeOffset = Vector3.Zero;
                Camera.Position = Vector3.Zero;
            }
            _shakeIntensity = 0.0f;
            return;
        }

        _shakeRemaining = Mathf.Max(0.0f, _shakeRemaining - dt);
        _shakeStepTimer -= dt;
        if (_shakeStepTimer <= 0.0f)
        {
            // Stepped micro-shake (~24Hz) so pixel art feels punchy instead of jittery noise
            _shakeStepTimer = 0.038f;
            _shakeTick++;
            float decay = _shakeRemaining / _shakeDuration;
            float amp = _shakeIntensity * decay;
            float sx = ((_shakeTick % 2 == 0) ? 1.0f : -1.0f) * amp;
            float sy = (((_shakeTick / 2) % 2 == 0) ? 0.65f : -0.65f) * amp;
            _currentShakeOffset = new Vector3(sx, sy, 0.0f);
            Camera.Position = _currentShakeOffset;
        }
    }

    public void SnapToTarget()
    {
        if (Target == null)
        {
            return;
        }

        GlobalPosition = ComputeDesiredRigPosition();
        UpdateAutoFocusDepth();
    }

    public void SetDofEnabled(bool enabled)
    {
        DofEnabled = enabled;
        ApplyDofEnabledState();
    }

    public void ToggleDof()
    {
        SetDofEnabled(!DofEnabled);
    }

    private void ApplyDofEnabledState()
    {
        if (_runtimeAttributes == null)
        {
            return;
        }

        _runtimeAttributes.DofBlurNearEnabled = DofEnabled;
        _runtimeAttributes.DofBlurFarEnabled = DofEnabled;
    }

    private void UpdateAutoFocusDepth()
    {
        if (Target == null || Camera == null)
        {
            return;
        }

        Vector3 focusPos = GetTargetFocusPosition();
        Vector3 camPos = Camera.GlobalPosition;
        Basis camBasis = Camera.GlobalTransform.Basis;

        float depth = (focusPos - camPos).Dot(-camBasis.Z);
        CurrentFocusDepth = Mathf.Max(0.5f, depth);
        CurrentNearDistance = Mathf.Max(0.5f, CurrentFocusDepth - NearFocusMargin);
        CurrentFarDistance = CurrentFocusDepth + FarFocusMargin;

        if (_runtimeAttributes != null)
        {
            _runtimeAttributes.DofBlurNearDistance = CurrentNearDistance;
            _runtimeAttributes.DofBlurFarDistance = CurrentFarDistance;
        }
    }

    private Vector3 GetTargetFocusPosition()
    {
        if (Target is Hd2dPlayerController player)
        {
            return player.GetFocusWorldPosition();
        }
        return Target!.GlobalPosition + new Vector3(0.0f, 0.55f, 0.0f);
    }
}
