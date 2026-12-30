#nullable enable
using System;
using Fronteris.Classes;
using Godot;

namespace Fronteris.Lookdev;

public enum BasicAttackRequestResult
{
    Ignored = 0,
    StartedAttack1 = 1,
    BufferedCombo = 2,
}

/// <summary>
/// Data-driven full-body stepped sprite strip FSM for FullSheetAnims mode.
/// Handles 13 animation states, 5s idle_special, 2-hit attack combo buffering,
/// exact once-per-frame hitFrames callbacks, and zero-copy AtlasTexture afterimage snapshots.
/// </summary>
public sealed class CharacterAnimPlayer
{
    public const float IdleSpecialDelaySeconds = 5.0f;

    public event Action<string, int>? OnAnimHitFrame;
    public event Action<string>? OnAnimStarted;
    public event Action<string>? OnAnimFinished;

    public LoadedClassAnimSet? AnimSet { get; private set; }
    public LoadedClassAnimClip? CurrentClip { get; private set; }
    public string CurrentAnimName => CurrentClip?.Name ?? CharacterAnimKeys.Idle;
    public int CurrentFrame { get; private set; }
    public int CurrentFrameCount => CurrentClip?.FrameCount ?? 1;
    public bool IsPlayingOneShotAction => _isOneShotAction;
    public bool IsMovementAllowed => !_isOneShotAction || (CurrentClip?.AllowMove ?? true);
    public bool ComboBuffered => _comboBuffered;
    public float IdleTimer => _idleTimer;

    private float _frameTimer;
    private float _idleTimer;
    private bool _isOneShotAction;
    private bool _isCrowdControlLock;
    private bool _comboBuffered;
    private int _lastHitEventFrame = -1;

    public void Load(LoadedClassAnimSet animSet)
    {
        AnimSet = animSet;
        _frameTimer = 0.0f;
        _idleTimer = 0.0f;
        _isOneShotAction = false;
        _isCrowdControlLock = false;
        _comboBuffered = false;
        _lastHitEventFrame = -1;
        StartClip(CharacterAnimKeys.Idle, isOneShot: false, forceRestart: true);
    }

    public void Clear()
    {
        AnimSet = null;
        CurrentClip = null;
        CurrentFrame = 0;
        _frameTimer = 0.0f;
        _idleTimer = 0.0f;
        _isOneShotAction = false;
        _isCrowdControlLock = false;
        _comboBuffered = false;
        _lastHitEventFrame = -1;
    }

    /// <summary>
    /// Enters a Crowd Control animation lock (e.g., "stagger" -> "hurt") for hot-swapped monster/NPC anims.
    /// Loops if the clip is looping, or holds the impact frame cleanly until EndCrowdControlClip() is called.
    /// </summary>
    public bool StartCrowdControlClip(string preferredAnim, string fallbackAnim)
    {
        if (AnimSet == null) return false;
        string? chosen = null;
        if (AnimSet.HasClip(preferredAnim)) chosen = preferredAnim;
        else if (AnimSet.HasClip(fallbackAnim)) chosen = fallbackAnim;
        if (chosen == null) return false;

        _isCrowdControlLock = true;
        _isOneShotAction = true;
        _comboBuffered = false;
        _idleTimer = 0.0f;
        StartClip(chosen, isOneShot: true, forceRestart: true);
        return true;
    }

    /// <summary>Exits Crowd Control animation lock and restores idle cleanly.</summary>
    public void EndCrowdControlClip()
    {
        if (!_isCrowdControlLock) return;
        _isCrowdControlLock = false;
        _isOneShotAction = false;
        _comboBuffered = false;
        StartClip(CharacterAnimKeys.Idle, isOneShot: false, forceRestart: true);
    }

    public bool HasAnim(string animName) => AnimSet?.HasClip(animName) ?? false;

    public bool HasAnimWithHitFrames(string animName)
    {
        return AnimSet != null
            && AnimSet.TryGetClip(animName, out LoadedClassAnimClip? clip)
            && clip != null
            && clip.HasHitFrames;
    }

    /// <summary>
    /// 2-hit basic attack input buffer:
    /// - From locomotion / idle_special / land: immediately starts attack_1.
    /// - During latter frames of attack_1 (frame >= frameCount - 3): buffers attack_2 (or restarts attack_1 if attack_2 missing).
    /// </summary>
    public BasicAttackRequestResult RequestBasicAttack()
    {
        if (AnimSet == null) return BasicAttackRequestResult.Ignored;

        if (_isOneShotAction && string.Equals(CurrentAnimName, CharacterAnimKeys.Attack1, StringComparison.OrdinalIgnoreCase))
        {
            int bufferStartFrame = Math.Max(0, CurrentFrameCount - 3);
            if (CurrentFrame >= bufferStartFrame)
            {
                _comboBuffered = true;
                return BasicAttackRequestResult.BufferedCombo;
            }
            return BasicAttackRequestResult.Ignored;
        }

        // Do not interrupt attack_2, skill_q, skill_r, or hurt
        if (_isOneShotAction && !IsInterruptibleOneShot(CurrentAnimName))
        {
            return BasicAttackRequestResult.Ignored;
        }

        string startAnim = ResolveFirstAvailable(CharacterAnimKeys.Attack1, CharacterAnimKeys.SkillQ, CharacterAnimKeys.Idle);
        _comboBuffered = false;
        _idleTimer = 0.0f;
        StartClip(startAnim, isOneShot: !string.Equals(startAnim, CharacterAnimKeys.Idle, StringComparison.OrdinalIgnoreCase), forceRestart: true);
        return BasicAttackRequestResult.StartedAttack1;
    }

    public bool PlayOneShotAction(string preferredAnim, params string[] fallbacks)
    {
        if (AnimSet == null) return false;

        string? chosen = null;
        if (AnimSet.HasClip(preferredAnim))
        {
            chosen = preferredAnim;
        }
        else
        {
            foreach (string fb in fallbacks)
            {
                if (AnimSet.HasClip(fb))
                {
                    chosen = fb;
                    break;
                }
            }
        }

        if (chosen == null) return false;

        _comboBuffered = false;
        _idleTimer = 0.0f;
        StartClip(chosen, isOneShot: true, forceRestart: true);
        return true;
    }

    public void NotifyLanded()
    {
        if (AnimSet == null || _isOneShotAction) return;
        if (AnimSet.HasClip(CharacterAnimKeys.Land))
        {
            _idleTimer = 0.0f;
            StartClip(CharacterAnimKeys.Land, isOneShot: true, forceRestart: true);
        }
    }

    public void Update(float dt, bool isMoving, bool isSprinting, bool onFloor, float velocityY, bool isDashing, bool hasAnyUserInput)
    {
        if (AnimSet == null || CurrentClip == null) return;

        // Cancel idle_special immediately on any movement, jump, or dash input
        if (_isOneShotAction && string.Equals(CurrentAnimName, CharacterAnimKeys.IdleSpecial, StringComparison.OrdinalIgnoreCase))
        {
            if (hasAnyUserInput || isMoving || isDashing || !onFloor)
            {
                _isOneShotAction = false;
                _idleTimer = 0.0f;
            }
        }
        // Cancel land immediately on dash or jump-off
        else if (_isOneShotAction && string.Equals(CurrentAnimName, CharacterAnimKeys.Land, StringComparison.OrdinalIgnoreCase))
        {
            if (isDashing || !onFloor)
            {
                _isOneShotAction = false;
            }
        }

        if (!_isOneShotAction)
        {
            string desired = SelectLocomotionAnim(isMoving, isSprinting, onFloor, velocityY, isDashing);

            // 5-second idle_special trigger when completely idle
            if (string.Equals(desired, CharacterAnimKeys.Idle, StringComparison.OrdinalIgnoreCase) && !hasAnyUserInput)
            {
                _idleTimer += dt;
                if (_idleTimer >= IdleSpecialDelaySeconds && AnimSet.HasClip(CharacterAnimKeys.IdleSpecial))
                {
                    _idleTimer = 0.0f;
                    StartClip(CharacterAnimKeys.IdleSpecial, isOneShot: true, forceRestart: true);
                    return;
                }
            }
            else
            {
                _idleTimer = 0.0f;
            }

            if (!string.Equals(desired, CurrentAnimName, StringComparison.OrdinalIgnoreCase))
            {
                StartClip(desired, isOneShot: false, forceRestart: false);
                return;
            }
        }

        // Advance strictly in stepped integer frames at clip.Fps (never 60fps continuous interpolation!)
        float frameInterval = 1.0f / Mathf.Max(0.5f, CurrentClip.Fps);
        _frameTimer += dt;

        while (_frameTimer >= frameInterval && CurrentClip != null)
        {
            _frameTimer -= frameInterval;
            int nextFrame = CurrentFrame + 1;

            if (nextFrame < CurrentClip.FrameCount)
            {
                CurrentFrame = nextFrame;
                TryEmitHitFrame(CurrentClip, CurrentFrame);
                continue;
            }

            // Reached end of strip
            if (_isCrowdControlLock)
            {
                if (CurrentClip.Loop)
                {
                    CurrentFrame = 0;
                }
                else
                {
                    CurrentFrame = Math.Max(0, CurrentClip.FrameCount - 1);
                }
                break;
            }

            if (CurrentClip.Loop && !_isOneShotAction)
            {
                CurrentFrame = 0;
                _lastHitEventFrame = -1;
                TryEmitHitFrame(CurrentClip, CurrentFrame);
                continue;
            }

            string finishedName = CurrentClip.Name;
            OnAnimFinished?.Invoke(finishedName);

            // 2-hit combo chain: attack_1 -> attack_2 (or restart attack_1 if attack_2 not defined)
            if (string.Equals(finishedName, CharacterAnimKeys.Attack1, StringComparison.OrdinalIgnoreCase) && _comboBuffered)
            {
                _comboBuffered = false;
                string nextCombo = AnimSet.HasClip(CharacterAnimKeys.Attack2)
                    ? CharacterAnimKeys.Attack2
                    : CharacterAnimKeys.Attack1;
                StartClip(nextCombo, isOneShot: true, forceRestart: true);
                break;
            }

            // Explicit nextAnim transition in anims.json
            if (!string.IsNullOrEmpty(CurrentClip.NextAnim) && AnimSet.HasClip(CurrentClip.NextAnim))
            {
                bool nextIsOneShot = !string.Equals(CurrentClip.NextAnim, CharacterAnimKeys.Idle, StringComparison.OrdinalIgnoreCase)
                    && !AnimSet.Clips[CurrentClip.NextAnim].Loop;
                StartClip(CurrentClip.NextAnim, isOneShot: nextIsOneShot, forceRestart: true);
                break;
            }

            // Otherwise return cleanly to locomotion state
            _isOneShotAction = false;
            _comboBuffered = false;
            string resumeLoco = SelectLocomotionAnim(isMoving, isSprinting, onFloor, velocityY, isDashing);
            StartClip(resumeLoco, isOneShot: false, forceRestart: true);
            break;
        }
    }

    /// <summary>
    /// Zero-copy AtlasTexture slicing the current strip diffuse texture to the exact active frame region
    /// for frozen solid-silhouette dash afterimages without ViewportTexture GPU->CPU readback.
    /// </summary>
    public AtlasTexture? CreateCurrentFrameAtlasTexture()
    {
        if (AnimSet == null || CurrentClip == null) return null;

        int fw = AnimSet.Manifest.FrameWidth;
        int fh = AnimSet.Manifest.FrameHeight;
        int frame = Mathf.Clamp(CurrentFrame, 0, Math.Max(0, CurrentClip.FrameCount - 1));

        return new AtlasTexture
        {
            Atlas = CurrentClip.DiffuseTexture,
            Region = new Rect2(frame * fw, 0.0f, fw, fh),
            FilterClip = true,
        };
    }

    private string SelectLocomotionAnim(bool isMoving, bool isSprinting, bool onFloor, float velocityY, bool isDashing)
    {
        if (isDashing)
        {
            return ResolveFirstAvailable(CharacterAnimKeys.Dash, CharacterAnimKeys.Run, CharacterAnimKeys.Walk, CharacterAnimKeys.Idle);
        }
        if (!onFloor)
        {
            return velocityY >= 0.0f
                ? ResolveFirstAvailable(CharacterAnimKeys.JumpRise, CharacterAnimKeys.Fall, CharacterAnimKeys.Walk, CharacterAnimKeys.Idle)
                : ResolveFirstAvailable(CharacterAnimKeys.Fall, CharacterAnimKeys.JumpRise, CharacterAnimKeys.Walk, CharacterAnimKeys.Idle);
        }
        if (isMoving)
        {
            return isSprinting
                ? ResolveFirstAvailable(CharacterAnimKeys.Run, CharacterAnimKeys.Walk, CharacterAnimKeys.Idle)
                : ResolveFirstAvailable(CharacterAnimKeys.Walk, CharacterAnimKeys.Run, CharacterAnimKeys.Idle);
        }
        return CharacterAnimKeys.Idle;
    }

    private string ResolveFirstAvailable(params string[] candidates)
    {
        if (AnimSet == null) return CharacterAnimKeys.Idle;
        foreach (string name in candidates)
        {
            if (AnimSet.HasClip(name))
            {
                return name;
            }
        }
        return CharacterAnimKeys.Idle;
    }

    private static bool IsInterruptibleOneShot(string animName)
    {
        return string.Equals(animName, CharacterAnimKeys.IdleSpecial, StringComparison.OrdinalIgnoreCase)
            || string.Equals(animName, CharacterAnimKeys.Land, StringComparison.OrdinalIgnoreCase);
    }

    private void StartClip(string animName, bool isOneShot, bool forceRestart)
    {
        if (AnimSet == null) return;
        if (!AnimSet.TryGetClip(animName, out LoadedClassAnimClip? clip) || clip == null)
        {
            if (!AnimSet.TryGetClip(CharacterAnimKeys.Idle, out clip) || clip == null)
            {
                return;
            }
        }

        if (!forceRestart && ReferenceEquals(CurrentClip, clip))
        {
            return;
        }

        CurrentClip = clip;
        CurrentFrame = 0;
        _frameTimer = 0.0f;
        _isOneShotAction = isOneShot;
        _lastHitEventFrame = -1;

        OnAnimStarted?.Invoke(clip.Name);
        TryEmitHitFrame(clip, 0);
    }

    private void TryEmitHitFrame(LoadedClassAnimClip clip, int frame)
    {
        if (_lastHitEventFrame == frame) return;
        if (clip.HitFrameSet.Contains(frame))
        {
            _lastHitEventFrame = frame;
            OnAnimHitFrame?.Invoke(clip.Name, frame);
        }
    }
}
