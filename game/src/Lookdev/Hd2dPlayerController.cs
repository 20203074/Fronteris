#nullable enable
using Godot;

namespace Fronteris.Lookdev;

public partial class Hd2dPlayerController : CharacterBody3D
{
    [ExportGroup("Node References")]
    [Export] public Sprite3D? CharacterSprite { get; set; }
    [Export] public OmniLight3D? PlayerLantern { get; set; }
    [Export] public Decal? ContactShadow { get; set; }

    [ExportGroup("Movement")]
    [Export] public float WalkSpeed { get; set; } = 3.4f;
    [Export] public float SprintSpeed { get; set; } = 5.6f;
    [Export] public float Acceleration { get; set; } = 22.0f;
    [Export] public float JumpVelocity { get; set; } = 5.4f;
    [Export] public float Gravity { get; set; } = 16.0f;

    [ExportGroup("HD-2D Sprite & Juice")]
    [Export] public float BaseSpriteScaleY { get; set; } = 1.18f;
    [Export] public float BaseLanternEnergy { get; set; } = 0.95f;

    public bool LanternEnabled { get; private set; } = true;

    private float _lanternPresetScale = 1.0f;
    private float _lanternOffsetX = 0.24f;
    private float _animTime;
    private float _flickerTime;
    private float _squashAmount;
    private float _baseSpriteY;
    private bool _wasOnFloor = true;
    private bool _wasJumpKeyPressed;

    public override void _Ready()
    {
        FloorMaxAngle = Mathf.DegToRad(48.0f);
        FloorSnapLength = 0.25f;
        FloorConstantSpeed = true;

        if (CharacterSprite != null)
        {
            CharacterSprite.PixelSize = 0.015625f; // 64 PPU (exact 2:1 against 128 PPU background)
            CharacterSprite.TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest;
            CharacterSprite.Shaded = true;
            CharacterSprite.AlphaCut = SpriteBase3D.AlphaCutMode.OpaquePrepass;
            CharacterSprite.Hframes = 4;
            CharacterSprite.Vframes = 1;
            CharacterSprite.Scale = new Vector3(1.0f, BaseSpriteScaleY, 1.0f);
            _baseSpriteY = CharacterSprite.Position.Y;
        }

        if (PlayerLantern != null)
        {
            _lanternOffsetX = Mathf.Abs(PlayerLantern.Position.X);
            if (_lanternOffsetX < 0.05f)
            {
                _lanternOffsetX = 0.24f;
            }
            PlayerLantern.Visible = LanternEnabled;
        }
    }

    public Vector3 GetFocusWorldPosition()
    {
        return GlobalPosition + new Vector3(0.0f, 0.56f, 0.0f);
    }

    public void SetLanternEnabled(bool enabled)
    {
        LanternEnabled = enabled;
        if (PlayerLantern != null)
        {
            PlayerLantern.Visible = LanternEnabled;
        }
    }

    public void ToggleLantern()
    {
        SetLanternEnabled(!LanternEnabled);
    }

    public void SetLanternPresetMultiplier(float multiplier)
    {
        _lanternPresetScale = Mathf.Max(0.1f, multiplier);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        Vector3 velocity = Velocity;

        // 8-direction XZ input via physical keys (no project.godot InputMap changes)
        float inputX = 0.0f;
        float inputZ = 0.0f;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) inputX -= 1.0f;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) inputX += 1.0f;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) inputZ -= 1.0f;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) inputZ += 1.0f;

        Vector3 moveDir = new Vector3(inputX, 0.0f, inputZ);
        if (moveDir.LengthSquared() > 1.0f)
        {
            moveDir = moveDir.Normalized();
        }

        bool isSprinting = Input.IsKeyPressed(Key.Shift);
        float targetSpeed = isSprinting ? SprintSpeed : WalkSpeed;
        float blend = 1.0f - Mathf.Exp(-Acceleration * dt);

        velocity.X = Mathf.Lerp(velocity.X, moveDir.X * targetSpeed, blend);
        velocity.Z = Mathf.Lerp(velocity.Z, moveDir.Z * targetSpeed, blend);

        bool onFloor = IsOnFloor();
        if (!onFloor)
        {
            velocity.Y -= Gravity * dt;
        }

        bool jumpKeyDown = Input.IsKeyPressed(Key.Space);
        if (jumpKeyDown && !_wasJumpKeyPressed && onFloor)
        {
            velocity.Y = JumpVelocity;
            _squashAmount = -0.14f; // upward stretch on jump launch
        }
        _wasJumpKeyPressed = jumpKeyDown;

        Velocity = velocity;
        MoveAndSlide();

        bool nowOnFloor = IsOnFloor();
        if (!_wasOnFloor && nowOnFloor)
        {
            _squashAmount = 0.20f; // squash impulse on landing
        }
        _wasOnFloor = nowOnFloor;

        UpdateSpriteAndJuice(dt, moveDir, isSprinting, nowOnFloor);
        UpdateLanternFlicker(dt);
        UpdateContactShadow();
    }

    private void UpdateSpriteAndJuice(float dt, Vector3 moveDir, bool isSprinting, bool onFloor)
    {
        if (CharacterSprite == null)
        {
            return;
        }

        // FlipH + mirror lantern hand position when moving left/right
        if (moveDir.X < -0.05f)
        {
            CharacterSprite.FlipH = true;
            UpdateLanternSide(true);
        }
        else if (moveDir.X > 0.05f)
        {
            CharacterSprite.FlipH = false;
            UpdateLanternSide(false);
        }

        float horizSpeed = new Vector2(Velocity.X, Velocity.Z).Length();
        bool isMoving = moveDir.LengthSquared() > 0.01f && horizSpeed > 0.25f;

        // Smooth decay of landing/jump squash & stretch
        _squashAmount = Mathf.Lerp(_squashAmount, 0.0f, 1.0f - Mathf.Exp(-14.0f * dt));

        float bounceOffsetY = 0.0f;
        float breathScaleY = 0.0f;

        if (!onFloor)
        {
            CharacterSprite.Frame = 2;
            breathScaleY = Mathf.Clamp(Velocity.Y * 0.015f, -0.06f, 0.08f);
        }
        else if (isMoving)
        {
            float cadence = isSprinting ? 10.5f : 7.2f;
            _animTime += dt * cadence;
            CharacterSprite.Frame = ((int)_animTime % 2 == 0) ? 2 : 3;
            bounceOffsetY = Mathf.Abs(Mathf.Sin(_animTime * Mathf.Pi)) * (isSprinting ? 0.055f : 0.038f);
        }
        else
        {
            _animTime += dt * 1.9f;
            CharacterSprite.Frame = ((int)_animTime % 2 == 0) ? 0 : 1;
            breathScaleY = Mathf.Sin(_animTime * Mathf.Pi) * 0.025f;
        }

        float scaleY = BaseSpriteScaleY * (1.0f - _squashAmount + breathScaleY);
        float scaleX = 1.0f + _squashAmount * 0.65f - breathScaleY * 0.4f;

        CharacterSprite.Scale = new Vector3(scaleX, scaleY, 1.0f);
        Vector3 pos = CharacterSprite.Position;
        pos.Y = _baseSpriteY + bounceOffsetY;
        CharacterSprite.Position = pos;
    }

    private void UpdateLanternSide(bool flippedLeft)
    {
        if (PlayerLantern == null)
        {
            return;
        }
        Vector3 lpos = PlayerLantern.Position;
        lpos.X = flippedLeft ? -_lanternOffsetX : _lanternOffsetX;
        PlayerLantern.Position = lpos;
    }

    private void UpdateLanternFlicker(float dt)
    {
        if (PlayerLantern == null || !LanternEnabled)
        {
            return;
        }

        _flickerTime += dt;
        float wave =
            Mathf.Sin(_flickerTime * 7.3f) * 0.055f +
            Mathf.Sin(_flickerTime * 13.7f + 1.1f) * 0.035f;
        PlayerLantern.LightEnergy = BaseLanternEnergy * _lanternPresetScale * (1.0f + wave);
    }

    private void UpdateContactShadow()
    {
        if (ContactShadow == null)
        {
            return;
        }
        // Subtle fade when airborne
        float airborneFade = IsOnFloor() ? 0.85f : 0.45f;
        ContactShadow.Modulate = new Color(1.0f, 1.0f, 1.0f, airborneFade);
    }
}
