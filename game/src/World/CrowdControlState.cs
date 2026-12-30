#nullable enable
using System;

namespace Fronteris.World;

/// <summary>
/// Extensible Crowd Control (CC) status categories shared across Training Dummies,
/// Field Monsters, and future combat effects (Stagger, Stun, Burn, Freeze).
/// </summary>
public enum CrowdControlType
{
    None = 0,
    Stagger = 1,
    Stun = 2,
    Burn = 3,
    Freeze = 4,
}

/// <summary>
/// Deterministic per-frame visual transform & tint sample for a Crowd Control effect
/// (transform recoil tilt, short squash burst, high-frequency stepped micro-jitter, flash/tint).
/// </summary>
public readonly struct StaggerVisualSample
{
    public float OffsetX { get; init; }
    public float TiltRadians { get; init; }
    public float ScaleX { get; init; }
    public float ScaleY { get; init; }
    public bool IsHitFlash { get; init; }
    public float TintDesaturate { get; init; }
    public float TintAmount { get; init; }

    public static StaggerVisualSample Neutral => new()
    {
        OffsetX = 0.0f,
        TiltRadians = 0.0f,
        ScaleX = 1.0f,
        ScaleY = 1.0f,
        IsHitFlash = false,
        TintDesaturate = 0.0f,
        TintAmount = 0.0f,
    };
}

/// <summary>
/// Pure C# Crowd Control state machine (zero Godot dependency for fast unit testing)
/// powering visual stagger recoil, micro-jitter, AI action lock, and sprite anim hot-swap resolution.
/// </summary>
public sealed class CrowdControlController
{
    public const float DefaultHitFlashSeconds = 0.07f;
    public const float DefaultJitterAmplitude = 0.032f;
    public const float DefaultJitterStepSeconds = 0.032f;
    public const float DefaultRecoilPeakDegrees = 16.5f;

    public CrowdControlType ActiveType { get; private set; } = CrowdControlType.None;
    public float RemainingSeconds { get; private set; }
    public float TotalDuration { get; private set; }
    public float ElapsedSeconds { get; private set; }
    public float RecoilDirectionX { get; private set; } = 1.0f;

    public bool IsActive => ActiveType != CrowdControlType.None && RemainingSeconds > 0.0f;
    public bool IsStaggered => ActiveType == CrowdControlType.Stagger && RemainingSeconds > 0.0f;
    public bool IsActionLocked => RemainingSeconds > 0.0f && (ActiveType == CrowdControlType.Stagger || ActiveType == CrowdControlType.Stun || ActiveType == CrowdControlType.Freeze);
    public bool IsHitFlashActive => IsActive && ElapsedSeconds < DefaultHitFlashSeconds;
    public float NormalizedProgress => TotalDuration > 0.0001f ? Math.Clamp(ElapsedSeconds / TotalDuration, 0.0f, 1.0f) : 1.0f;

    private float _jitterTimer;
    private int _jitterStep;

    public void Apply(CrowdControlType type, float durationSeconds, float recoilDirX = 1.0f)
    {
        if (type == CrowdControlType.None || durationSeconds <= 0.0f)
        {
            Clear();
            return;
        }

        ActiveType = type;
        TotalDuration = Math.Max(0.08f, durationSeconds);
        RemainingSeconds = TotalDuration;
        ElapsedSeconds = 0.0f;
        RecoilDirectionX = MathF.Abs(recoilDirX) > 0.01f ? MathF.Sign(recoilDirX) : 1.0f;
        _jitterTimer = 0.0f;
        _jitterStep = 0;
    }

    /// <summary>Advances the CC timer; returns true on the exact tick when CC expires.</summary>
    public bool Update(float dt)
    {
        if (!IsActive || dt <= 0.0f)
        {
            return false;
        }

        ElapsedSeconds += dt;
        RemainingSeconds = Math.Max(0.0f, RemainingSeconds - dt);
        _jitterTimer += dt;
        while (_jitterTimer >= DefaultJitterStepSeconds)
        {
            _jitterTimer -= DefaultJitterStepSeconds;
            _jitterStep++;
        }

        if (RemainingSeconds <= 0.0f)
        {
            Clear();
            return true;
        }

        return false;
    }

    public void Clear()
    {
        ActiveType = CrowdControlType.None;
        RemainingSeconds = 0.0f;
        TotalDuration = 0.0f;
        ElapsedSeconds = 0.0f;
        _jitterTimer = 0.0f;
        _jitterStep = 0;
    }

    public StaggerVisualSample EvaluateStaggerVisual()
    {
        if (!IsActive)
        {
            return StaggerVisualSample.Neutral;
        }

        float p = NormalizedProgress;

        // 1. Impact tilt recoil (16.5 deg away from hit -> sustained ~8.5 deg lean -> smooth exit recover over last 22%)
        float tiltDeg;
        if (ElapsedSeconds < 0.09f)
        {
            float t = ElapsedSeconds / 0.09f;
            tiltDeg = DefaultRecoilPeakDegrees * (0.65f + 0.35f * MathF.Sin(t * MathF.PI * 0.5f));
        }
        else if (p < 0.78f)
        {
            float holdT = (p - 0.12f) / 0.66f;
            tiltDeg = DefaultRecoilPeakDegrees * (0.85f - 0.32f * Math.Clamp(holdT, 0.0f, 1.0f));
        }
        else
        {
            float recoverT = Math.Clamp((p - 0.78f) / 0.22f, 0.0f, 1.0f);
            tiltDeg = (DefaultRecoilPeakDegrees * 0.53f) * (1.0f - recoverT);
        }
        // In Godot 3D (+X right, +Y up, camera at +Z), negative Z rotation leans top toward +X (away from left attacker)
        float tiltRad = -RecoilDirectionX * tiltDeg * (MathF.PI / 180.0f);

        // 2. Short impact squash (X: 1.12, Y: 0.88) -> crisp elastic rebound within 0.14s
        float scaleX = 1.0f;
        float scaleY = 1.0f;
        if (ElapsedSeconds < 0.14f)
        {
            float sq = 1.0f - (ElapsedSeconds / 0.14f);
            float ease = sq * sq;
            scaleX = 1.0f + 0.12f * ease;
            scaleY = 1.0f - 0.12f * ease;
        }

        // 3. Stepped high-frequency micro-jitter (+/- 0.032m) tapering cleanly near exit
        float jitterFade = p < 0.78f ? 1.0f : Math.Clamp(1.0f - (p - 0.78f) / 0.22f, 0.0f, 1.0f);
        float jitterSign = (_jitterStep % 2 == 0) ? 1.0f : -1.0f;
        float offsetX = jitterSign * DefaultJitterAmplitude * jitterFade;

        // 4. White hit flash (0.07s) -> unmistakable action-locked stagger tint with subtle pale-amber pulse
        bool hitFlash = ElapsedSeconds < DefaultHitFlashSeconds;
        float pulse = 0.5f + 0.5f * MathF.Sin(ElapsedSeconds * 18.0f);
        float tintDesat = hitFlash ? 0.0f : (0.40f * jitterFade);
        float tintAmt = hitFlash ? 0.0f : ((0.30f + 0.14f * pulse) * jitterFade);

        return new StaggerVisualSample
        {
            OffsetX = offsetX,
            TiltRadians = tiltRad,
            ScaleX = scaleX,
            ScaleY = scaleY,
            IsHitFlash = hitFlash,
            TintDesaturate = tintDesat,
            TintAmount = tintAmt,
        };
    }

    /// <summary>
    /// Hot-swap CC sprite clip priority resolver:
    ///   Stagger / Stun -> "stagger" -> "hurt" -> null (keep current visual with transform + tint + overhead icon)
    ///   None           -> "idle"
    /// </summary>
    public static string? ResolveCrowdControlAnimKey(Func<string, bool> hasClip, CrowdControlType type)
    {
        if (type == CrowdControlType.None)
        {
            return "idle";
        }

        if (type == CrowdControlType.Stagger || type == CrowdControlType.Stun)
        {
            if (hasClip("stagger")) return "stagger";
            if (hasClip("hurt")) return "hurt";
        }
        return null;
    }
}
