#nullable enable
using Fronteris.Classes;
using Godot;

namespace Fronteris.Lookdev;

public partial class Hd2dPlayerController : CharacterBody3D
{
    public const int RowIdle = 0;
    public const int RowWalk = 1;
    public const int RowDash = 2;
    public const int RowAction = 3;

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

    [ExportGroup("Stepped Pixel-Art Animation")]
    [Export] public float BaseSpriteScaleY { get; set; } = 1.18f; // Fixed quarter-view foreshortening compensation only
    [Export] public float BaseLanternEnergy { get; set; } = 0.95f;
    [Export] public float IdleFps { get; set; } = 7.0f;
    [Export] public float WalkFps { get; set; } = 10.0f;
    [Export] public float RunFps { get; set; } = 12.0f;
    [Export] public float DashFps { get; set; } = 12.0f;
    [Export] public float ActionFps { get; set; } = 13.0f;

    public bool LanternEnabled { get; private set; } = true;
    public bool InputLocked { get; set; }
    public Vector3 FacingDirection { get; private set; } = Vector3.Right;
    public bool IsFacingRight { get; private set; } = true;
    public bool IsDashing => _dashTimeRemaining > 0.0f;
    public bool IsInActionPose => _actionTimeRemaining > 0.0f;
    public CharacterClassData CurrentClass { get; private set; } = CharacterClassCatalog.Default;

    private Texture2D? _dustTexture;
    private float _lanternPresetScale = 1.0f;
    private float _lanternOffsetX = 0.36f;
    private float _flickerTime;
    private float _stepTimer;
    private int _currentRow = RowIdle;
    private int _currentCol;
    private bool _wasOnFloor = true;
    private bool _wasJumpKeyPressed;
    private Vector3 _dashVelocity;
    private float _dashTimeRemaining;
    private float _actionTimeRemaining;
    private float _actionTotalDuration = 0.32f;
    private float _flashTimeRemaining;
    private Color _flashModulate = Colors.White;
    private float _hitstopRemaining;
    private float _dustCooldown;

    public override void _Ready()
    {
        FloorMaxAngle = Mathf.DegToRad(48.0f);
        FloorSnapLength = 0.25f;
        FloorConstantSpeed = true;

        _dustTexture = ResourceLoader.Load<Texture2D>("res://assets/vfx/pixel/vfx_pixel_dust.png");

        if (PlayerLantern != null)
        {
            _lanternOffsetX = Mathf.Abs(PlayerLantern.Position.X);
            if (_lanternOffsetX < 0.05f)
            {
                _lanternOffsetX = 0.36f;
            }
            PlayerLantern.Visible = LanternEnabled;
        }

        ApplyCharacterClass(CharacterClassCatalog.Default, flash: false);
    }

    public void ApplyCharacterClass(CharacterClassData classData, bool flash = true)
    {
        CurrentClass = classData;

        if (CharacterSprite != null)
        {
            Texture2D? tex = ResourceLoader.Load<Texture2D>(classData.SpriteSheetPath);
            if (tex != null)
            {
                CharacterSprite.Texture = tex;
            }
            CharacterSprite.Hframes = classData.SheetCols;
            CharacterSprite.Vframes = classData.SheetRows;
            CharacterSprite.PixelSize = classData.PixelSize;
            CharacterSprite.Offset = classData.SpriteOffset;
            CharacterSprite.TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest;
            CharacterSprite.Shaded = true;
            CharacterSprite.AlphaCut = SpriteBase3D.AlphaCutMode.OpaquePrepass;
            // Fixed quarter-view compensation scale only — NO continuous 60fps squash/stretch!
            CharacterSprite.Scale = new Vector3(1.0f, BaseSpriteScaleY, 1.0f);
            CharacterSprite.Position = Vector3.Zero;
            CharacterSprite.FrameCoords = new Vector2I(_currentCol % classData.SheetCols, _currentRow);
        }

        if (PlayerLantern != null)
        {
            PlayerLantern.LightColor = classData.AuraLightColor;
        }

        ApplyFacingVisual(IsFacingRight);

        if (flash)
        {
            TriggerFlash(classData.AccentColor, 0.07f);
            SpawnPixelDust(GlobalPosition, 1);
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

    public void TriggerHitstop(float duration)
    {
        _hitstopRemaining = Mathf.Max(_hitstopRemaining, duration);
    }

    public void TriggerFlash(Color color, float duration = 0.06f)
    {
        _flashTimeRemaining = Mathf.Max(_flashTimeRemaining, duration);
        // Crisp 1-2 frame bright highlight tint (pure white or bright class accent)
        _flashModulate = new Color(
            Mathf.Lerp(1.8f, color.R * 2.4f, 0.45f),
            Mathf.Lerp(1.8f, color.G * 2.4f, 0.45f),
            Mathf.Lerp(1.8f, color.B * 2.4f, 0.45f),
            1.0f
        );
        if (CharacterSprite != null)
        {
            CharacterSprite.Modulate = _flashModulate;
        }
    }

    public void PlayActionPose(float duration = 0.34f)
    {
        _actionTotalDuration = Mathf.Max(0.18f, duration);
        _actionTimeRemaining = _actionTotalDuration;
        _currentRow = RowAction;
        _currentCol = 0;
        _stepTimer = 0.0f;
        ApplyFrameCoords();
        TriggerFlash(Colors.White, 0.055f);
    }

    public void StartDashOverride(Vector3 direction, float distance, float duration)
    {
        Vector3 flatDir = new Vector3(direction.X, 0.0f, direction.Z);
        if (flatDir.LengthSquared() < 0.0001f)
        {
            flatDir = FacingDirection;
        }
        flatDir = flatDir.Normalized();
        FacingDirection = flatDir;

        float safeDuration = Mathf.Max(0.06f, duration);
        _dashVelocity = flatDir * (distance / safeDuration);
        _dashTimeRemaining = safeDuration;

        if (Mathf.Abs(flatDir.X) > 0.05f)
        {
            ApplyFacingVisual(flatDir.X > 0.0f);
        }

        SpawnPixelDust(GlobalPosition, 2);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        // Safe non-blocking hitstop: freezes character motion & stepped frame briefly, auto-recovers
        if (_hitstopRemaining > 0.0f)
        {
            _hitstopRemaining = Mathf.Max(0.0f, _hitstopRemaining - dt);
            UpdateFlash(dt);
            return;
        }

        Vector3 velocity = Velocity;

        // 8-direction XZ input via physical keys (no project.godot InputMap changes)
        float inputX = 0.0f;
        float inputZ = 0.0f;
        if (!InputLocked)
        {
            if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) inputX -= 1.0f;
            if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) inputX += 1.0f;
            if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) inputZ -= 1.0f;
            if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) inputZ += 1.0f;
        }

        Vector3 moveDir = new Vector3(inputX, 0.0f, inputZ);
        if (moveDir.LengthSquared() > 1.0f)
        {
            moveDir = moveDir.Normalized();
        }
        if (moveDir.LengthSquared() > 0.01f)
        {
            FacingDirection = moveDir.Normalized();
            if (Mathf.Abs(moveDir.X) > 0.05f)
            {
                ApplyFacingVisual(moveDir.X > 0.0f);
            }
        }

        bool isSprinting = !InputLocked && Input.IsKeyPressed(Key.Shift);
        if (_dashTimeRemaining > 0.0f)
        {
            _dashTimeRemaining = Mathf.Max(0.0f, _dashTimeRemaining - dt);
            velocity.X = _dashVelocity.X;
            velocity.Z = _dashVelocity.Z;
        }
        else
        {
            float targetSpeed = isSprinting ? SprintSpeed : WalkSpeed;
            float blend = 1.0f - Mathf.Exp(-Acceleration * dt);
            velocity.X = Mathf.Lerp(velocity.X, moveDir.X * targetSpeed, blend);
            velocity.Z = Mathf.Lerp(velocity.Z, moveDir.Z * targetSpeed, blend);
        }

        bool onFloor = IsOnFloor();
        if (!onFloor)
        {
            velocity.Y -= Gravity * dt;
        }

        bool jumpKeyDown = !InputLocked && Input.IsKeyPressed(Key.Space);
        if (jumpKeyDown && !_wasJumpKeyPressed && onFloor)
        {
            velocity.Y = JumpVelocity;
            SpawnPixelDust(GlobalPosition, 1);
        }
        _wasJumpKeyPressed = jumpKeyDown;

        Velocity = velocity;
        MoveAndSlide();

        bool nowOnFloor = IsOnFloor();
        if (!_wasOnFloor && nowOnFloor)
        {
            // Crisp pixel dust puff on landing (no rubbery scale squash!)
            SpawnPixelDust(GlobalPosition, 2);
        }
        _wasOnFloor = nowOnFloor;

        float horizSpeed = new Vector2(Velocity.X, Velocity.Z).Length();
        bool isMoving = moveDir.LengthSquared() > 0.01f && horizSpeed > 0.25f;

        if (_dustCooldown > 0.0f)
        {
            _dustCooldown -= dt;
        }
        if (nowOnFloor && ((isMoving && isSprinting) || IsDashing) && _dustCooldown <= 0.0f)
        {
            SpawnPixelDust(GlobalPosition - FacingDirection * 0.20f, 1);
            _dustCooldown = IsDashing ? 0.08f : 0.22f;
        }

        UpdateSteppedAnimation(dt, isMoving, isSprinting, nowOnFloor);
        UpdateFlash(dt);
        UpdateLanternFlicker(dt);
        UpdateContactShadow();
    }

    private void UpdateSteppedAnimation(float dt, bool isMoving, bool isSprinting, bool onFloor)
    {
        if (CharacterSprite == null)
        {
            return;
        }

        // Strict fixed pixel scale — never smoothly stretch/squash!
        CharacterSprite.Scale = new Vector3(1.0f, BaseSpriteScaleY, 1.0f);
        CharacterSprite.Position = Vector3.Zero;

        int cols = CurrentClass.SheetCols;

        // Priority 1: Skill Action pose (Row 3: Windup 0 -> Strike 1,2 -> Recover 3)
        if (_actionTimeRemaining > 0.0f)
        {
            _actionTimeRemaining = Mathf.Max(0.0f, _actionTimeRemaining - dt);
            float progress = 1.0f - (_actionTimeRemaining / _actionTotalDuration);
            int frameIdx = Mathf.Clamp((int)(progress * cols), 0, cols - 1);
            _currentRow = RowAction;
            _currentCol = frameIdx;
            ApplyFrameCoords();
            return;
        }

        // Priority 2: Dash pose (Row 2, 12fps stepped)
        int targetRow;
        float fps;
        if (IsDashing)
        {
            targetRow = RowDash;
            fps = DashFps;
        }
        else if (!onFloor)
        {
            // Crisp airborne pose locked to stride frame
            _currentRow = RowWalk;
            _currentCol = Velocity.Y >= 0.0f ? 0 : 2;
            ApplyFrameCoords();
            return;
        }
        else if (isMoving)
        {
            targetRow = RowWalk;
            fps = isSprinting ? RunFps : WalkFps;
        }
        else
        {
            targetRow = RowIdle;
            fps = IdleFps;
        }

        if (targetRow != _currentRow)
        {
            _currentRow = targetRow;
            _currentCol = 0;
            _stepTimer = 0.0f;
            ApplyFrameCoords();
            return;
        }

        float frameInterval = 1.0f / Mathf.Max(1.0f, fps);
        _stepTimer += dt;
        if (_stepTimer >= frameInterval)
        {
            int steps = (int)(_stepTimer / frameInterval);
            _stepTimer -= steps * frameInterval;
            _currentCol = (_currentCol + steps) % cols;
            ApplyFrameCoords();
        }
    }

    private void ApplyFrameCoords()
    {
        if (CharacterSprite == null) return;
        CharacterSprite.FrameCoords = new Vector2I(_currentCol, _currentRow);
    }

    private void ApplyFacingVisual(bool faceRight)
    {
        IsFacingRight = faceRight;
        if (CharacterSprite != null)
        {
            // If native sheet faces left (DefaultFacingRight == false), FlipH=true makes it face right!
            CharacterSprite.FlipH = (faceRight != CurrentClass.DefaultFacingRight);
        }
        if (PlayerLantern != null)
        {
            Vector3 lpos = PlayerLantern.Position;
            lpos.X = faceRight ? _lanternOffsetX : -_lanternOffsetX;
            PlayerLantern.Position = lpos;
        }
    }

    private void UpdateFlash(float dt)
    {
        if (_flashTimeRemaining <= 0.0f) return;
        _flashTimeRemaining -= dt;
        if (_flashTimeRemaining <= 0.0f && CharacterSprite != null)
        {
            CharacterSprite.Modulate = Colors.White;
        }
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
        float airborneFade = IsOnFloor() ? 0.85f : 0.45f;
        ContactShadow.Modulate = new Color(1.0f, 1.0f, 1.0f, airborneFade);
    }

    public void SpawnPixelDust(Vector3 worldPos, int count)
    {
        if (_dustTexture == null) return;
        Node parent = GetParent() ?? this;

        for (int i = 0; i < count; i++)
        {
            float offX = count == 1 ? 0.0f : (i == 0 ? -0.18f : 0.18f);
            float offZ = count == 1 ? 0.0f : (i == 0 ? 0.08f : -0.06f);
            var dust = new Sprite3D
            {
                Texture = _dustTexture,
                Hframes = 4,
                Vframes = 1,
                Frame = 0,
                PixelSize = 0.017f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                Shaded = false,
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                TopLevel = true,
                Modulate = new Color(0.95f, 0.92f, 0.85f, 0.90f),
            };
            parent.AddChild(dust);
            Vector3 start = worldPos + new Vector3(offX, 0.14f, offZ);
            dust.GlobalPosition = start;

            // Stepped 10fps pixel dust puff (0 -> 1 -> 2 -> 3)
            Tween tw = dust.CreateTween();
            for (int f = 1; f < 4; f++)
            {
                int frame = f;
                tw.TweenInterval(0.08f);
                tw.TweenCallback(Callable.From(() =>
                {
                    if (!IsInstanceValid(dust)) return;
                    dust.Frame = frame;
                    dust.GlobalPosition = start + new Vector3(offX * frame * 0.45f, frame * 0.05f, offZ);
                }));
            }
            tw.TweenInterval(0.08f);
            tw.TweenCallback(Callable.From(() => dust.QueueFree()));
        }
    }
}
