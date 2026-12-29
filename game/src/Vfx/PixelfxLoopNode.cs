#nullable enable
using Godot;

namespace Fronteris.Vfx;

/// <summary>
/// Looping stepped flipbook Sprite3D player for environmental patch-gg/pixelfx strips
/// (campfire_loop, portal_rift, portal_rune_circle, fireflies_loop).
/// </summary>
public partial class PixelfxLoopNode : Node3D
{
    [Export] public string GroupName { get; set; } = "env";
    [Export] public string EffectKey { get; set; } = "campfire_loop";
    [Export] public float PixelSize { get; set; } = 0.016f;
    [Export] public Color TintColor { get; set; } = Colors.White;
    [Export] public bool Billboard { get; set; } = true;
    [Export] public Vector3 SpriteOffset { get; set; } = Vector3.Zero;
    [Export] public Vector3 SpriteRotationDegrees { get; set; } = Vector3.Zero;

    public Sprite3D? ActiveSprite => _sprite;

    private LoadedPixelfxClip? _clip;
    private Sprite3D? _sprite;
    private float _timer;
    private int _frame;

    public override void _Ready()
    {
        ReloadEffect();
    }

    public void ReloadEffect()
    {
        if (_sprite != null && IsInstanceValid(_sprite))
        {
            _sprite.QueueFree();
            _sprite = null;
        }

        if (!PixelfxLibrary.TryGet(GroupName, EffectKey, out _clip) || _clip == null)
        {
            return;
        }

        _frame = 0;
        _timer = 0.0f;
        _sprite = new Sprite3D
        {
            Position = SpriteOffset,
            RotationDegrees = SpriteRotationDegrees,
        };
        PixelfxLibrary.ConfigureSprite3D(_sprite, _clip, PixelSize, TintColor, Billboard);
        AddChild(_sprite);
    }

    public override void _Process(double delta)
    {
        if (_clip == null || _sprite == null || !Visible) return;
        float step = 1.0f / Mathf.Max(1.0f, _clip.Meta.Fps);
        _timer += (float)delta;
        if (_timer >= step)
        {
            int inc = (int)(_timer / step);
            _timer -= inc * step;
            _frame = (_frame + inc) % _clip.Meta.FrameCount;
            _sprite.Frame = _frame;
        }
    }
}
