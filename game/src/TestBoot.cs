#nullable enable
using Godot;
using System;

namespace Fronteris;

public partial class TestBoot : Node3D
{
    private Camera3D? _camera;
    private Label? _hudLabel;
    private string? _capturePath;
    private int _captureCountdown = -1;
    private bool _isOrthogonal = false;

    public override void _Ready()
    {
        GD.Print("=== [Fronteris Smoke Test Boot] ===");
        GD.Print($"DotNet Runtime: {System.Environment.Version}");
        GD.Print($"Godot Version: {Engine.GetVersionInfo()["string"]}");

        // 1. Verify 2D Canvas Default Texture Filter == Nearest (0)
        int canvasFilter = ProjectSettings.GetSetting("rendering/textures/canvas_textures/default_texture_filter").AsInt32();
        GD.Print($"[Check 1 - 2D UI Filter] rendering/textures/canvas_textures/default_texture_filter = {canvasFilter} (Expected: 0 / Nearest)");

        // 2. Verify Blender 1m Floor GLB scale & Nearest material filter
        var centerTile = GetNodeOrNull<Node3D>("FloorTiles/CenterTile");
        MeshInstance3D? floorMesh = centerTile != null ? FindFirstMeshInstance(centerTile) : null;
        if (floorMesh != null)
        {
            Aabb aabb = floorMesh.GetAabb();
            var mat = floorMesh.GetActiveMaterial(0) as BaseMaterial3D;
            GD.Print($"[Check 2 - Blender GLB] Node={floorMesh.Name}, AABB.Size={aabb.Size} (Expected: (1, 1, 1)), Material={mat?.ResourceName}, TextureFilter={mat?.TextureFilter}");
        }
        else
        {
            GD.PushError("[Check 2 - Blender GLB] Could not locate FloorTiles/CenterTile MeshInstance3D!");
        }

        // 3. Verify Sprite3D flags (Nearest, Shaded, AlphaCut=OpaquePrepass)
        var sprite = GetNodeOrNull<Sprite3D>("PlayerSprite");
        if (sprite != null)
        {
            GD.Print($"[Check 3 - Sprite3D] TextureFilter={sprite.TextureFilter}, Shaded={sprite.Shaded}, AlphaCut={sprite.AlphaCut}, PixelSize={sprite.PixelSize}");
        }
        else
        {
            GD.PushError("[Check 3 - Sprite3D] Could not locate PlayerSprite!");
        }

        // 4. Verify DirectionalLight3D shadows
        var sun = GetNodeOrNull<DirectionalLight3D>("DirectionalLight3D");
        if (sun != null)
        {
            GD.Print($"[Check 3b - Shadow Light] DirectionalLight3D ShadowEnabled={sun.ShadowEnabled}, RotationDeg={sun.RotationDegrees}");
        }

        // 5. Verify Quarter-view Camera3D
        _camera = GetNodeOrNull<Camera3D>("Camera3D");
        _hudLabel = GetNodeOrNull<Label>("HUD/InfoLabel");
        if (_camera != null)
        {
            GD.Print($"[Check 4 - Camera3D] Projection={_camera.Projection}, Fov={_camera.Fov}, RotationDeg={_camera.RotationDegrees}, Position={_camera.Position}");
        }
        UpdateHudText();

        // Optional automated screenshot capture via CLI: -- --smoke-capture=path.png [--ortho]
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--smoke-capture=", StringComparison.Ordinal))
            {
                _capturePath = arg.Substring("--smoke-capture=".Length);
                _captureCountdown = 8;
            }
            else if (arg == "--ortho" && _camera != null)
            {
                SetOrthogonalMode(true);
            }
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Space)
        {
            SetOrthogonalMode(!_isOrthogonal);
        }
    }

    private void SetOrthogonalMode(bool ortho)
    {
        if (_camera == null) return;
        _isOrthogonal = ortho;
        if (ortho)
        {
            _camera.Projection = Camera3D.ProjectionType.Orthogonal;
            _camera.Size = 4.2f;
        }
        else
        {
            _camera.Projection = Camera3D.ProjectionType.Perspective;
            _camera.Fov = 30.0f;
        }
        UpdateHudText();
    }

    private void UpdateHudText()
    {
        if (_hudLabel == null || _camera == null) return;
        string mode = _isOrthogonal ? $"Orthogonal (Size {_camera.Size:F1})" : $"Perspective (FOV {_camera.Fov:F0} deg)";
        _hudLabel.Text = $"Fronteris 2.5D Smoke Test | Camera: {mode}, Pitch: {_camera.RotationDegrees.X:F0} deg | [Space] Toggle Projection";
    }

    public override void _Process(double delta)
    {
        if (_captureCountdown < 0) return;

        if (_captureCountdown > 0)
        {
            _captureCountdown--;
            return;
        }

        _captureCountdown = -1;
        if (!string.IsNullOrEmpty(_capturePath))
        {
            Image img = GetViewport().GetTexture().GetImage();
            Error err = img.SavePng(_capturePath);
            GD.Print($"[SmokeCapture] Saved={_capturePath}, Error={err}, Size={img.GetWidth()}x{img.GetHeight()}");
        }
        GD.Print("=== [Fronteris Smoke Test Complete] ===");
        GetTree().Quit(0);
    }

    private static MeshInstance3D? FindFirstMeshInstance(Node root)
    {
        if (root is MeshInstance3D mi) return mi;
        foreach (Node child in root.GetChildren())
        {
            MeshInstance3D? found = FindFirstMeshInstance(child);
            if (found != null) return found;
        }
        return null;
    }
}
