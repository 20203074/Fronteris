#nullable enable
using Godot;

namespace Fronteris.World;

/// <summary>
/// Real-time planar water reflector for Godot 4.8 Forward+:
/// Mirrors the active main Camera3D across the horizontal water plane (y = WaterY) into a
/// crisp pixel-friendly SubViewport (480x270) and binds its ViewportTexture to the target water
/// MeshInstance3D's ShaderMaterial ('reflection_tex').
/// Water surfaces live on Render Layer 2 so the reflection camera (CullMask = Layer 1 only)
/// reflects trees, buildings, glowing windows, lanterns, sky, and characters cleanly with zero recursion.
/// </summary>
public partial class WaterPlanarReflector : Node3D
{
    [Export] public MeshInstance3D? WaterSurfaceMesh { get; set; }
    [Export] public int ShapeMode { get; set; } = 2; // 0=stream, 1=lake, 2=canal
    [Export] public Vector2 FlowVelocity { get; set; } = new Vector2(0.0f, 0.35f);
    [Export] public float StreamCenterX { get; set; } = 7.2f;
    [Export] public float StreamHalfWidth { get; set; } = 1.48f;
    [Export] public float StreamMeanderAmp { get; set; } = 1.15f;
    [Export] public float StreamMeanderFreq { get; set; } = 0.36f;
    [Export] public float ReflectionStrength { get; set; } = 0.30f;

    private SubViewport? _reflViewport;
    private Camera3D? _reflCam;
    private ShaderMaterial? _runtimeMat;

    public override void _Ready()
    {
        if (WaterSurfaceMesh == null)
        {
            WaterSurfaceMesh = GetNodeOrNull<MeshInstance3D>("WaterSurface");
        }
        if (WaterSurfaceMesh == null) return;
        if (WaterSurfaceMesh is CurvedWaterMesh curved)
        {
            curved.EnsureMeshBuilt();
        }

        // Put water surface on visual layer 2 (main camera sees layer 1+2, reflection camera sees layer 1 only)
        WaterSurfaceMesh.Layers = 2;

        Material? active = WaterSurfaceMesh.GetActiveMaterial(0);
        if (active is ShaderMaterial sm)
        {
            _runtimeMat = (ShaderMaterial)sm.Duplicate();
        }
        else
        {
            Shader? sh = ResourceLoader.Load<Shader>("res://assets/shaders/hd2d_pixel_water.gdshader");
            if (sh == null) return;
            _runtimeMat = new ShaderMaterial { Shader = sh };
        }

        _runtimeMat.SetShaderParameter("shape_mode", ShapeMode);
        _runtimeMat.SetShaderParameter("flow_velocity", FlowVelocity);
        _runtimeMat.SetShaderParameter("stream_center_x", StreamCenterX);
        _runtimeMat.SetShaderParameter("stream_half_width", StreamHalfWidth);
        _runtimeMat.SetShaderParameter("stream_meander_amp", StreamMeanderAmp);
        _runtimeMat.SetShaderParameter("stream_meander_freq", StreamMeanderFreq);
        _runtimeMat.SetShaderParameter("reflection_strength", ReflectionStrength);

        _reflViewport = new SubViewport
        {
            Name = "PlanarReflectionViewport",
            Size = new Vector2I(480, 270),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            HandleInputLocally = false,
            Msaa3D = Viewport.Msaa.Disabled,
            UseTaa = false,
        };
        AddChild(_reflViewport);

        _reflCam = new Camera3D
        {
            Name = "PlanarReflectionCamera",
            CullMask = 1, // Exclude layer 2 (water surfaces) from reflection pass
            Near = 0.1f,
            Far = 120.0f,
            Current = true,
        };
        _reflViewport.AddChild(_reflCam);

        _runtimeMat.SetShaderParameter("reflection_tex", _reflViewport.GetTexture());
        _runtimeMat.SetShaderParameter("use_planar_reflection", true);
        WaterSurfaceMesh.MaterialOverride = _runtimeMat;
    }

    public override void _Process(double delta)
    {
        if (_reflCam == null || WaterSurfaceMesh == null) return;
        Camera3D? mainCam = GetViewport()?.GetCamera3D();
        if (mainCam == null || mainCam == _reflCam) return;

        // Share main viewport's World3D so reflection camera sees the exact same lit scene & sky!
        if (_reflViewport != null && _reflViewport.World3D != mainCam.GetViewport().World3D)
        {
            _reflViewport.World3D = mainCam.GetViewport().World3D;
        }

        // Ensure main camera renders layer 1 (world), layer 2 (water), and layer 4 (ground/beds)
        // while _reflCam renders layer 1 ONLY (so ground underside never occludes tree/building/sky reflections!)
        if ((mainCam.CullMask & 6) != 6)
        {
            mainCam.CullMask |= 6;
        }

        float waterY = WaterSurfaceMesh.GlobalPosition.Y;
        Transform3D t = mainCam.GlobalTransform;
        Vector3 pos = t.Origin;
        pos.Y = (2.0f * waterY) - pos.Y;

        // Mirror camera forward & up vectors across horizontal plane y = waterY (keeping right-handed basis!)
        Vector3 fwd = -t.Basis.Z;
        Vector3 reflFwd = new Vector3(fwd.X, -fwd.Y, fwd.Z).Normalized();
        Vector3 up = t.Basis.Y;
        Vector3 reflUp = new Vector3(up.X, -up.Y, up.Z).Normalized();
        // Flip up vector back upward so pixel UV flip (1.0 - SCREEN_UV.y) aligns 1:1 with reflected view!
        Vector3 worldUp = Vector3.Up;
        if (Mathf.Abs(reflFwd.Dot(worldUp)) > 0.99f)
        {
            worldUp = reflUp;
        }

        _reflCam.Fov = mainCam.Fov;
        _reflCam.GlobalPosition = pos;
        _reflCam.LookAt(pos + reflFwd * 10.0f, Vector3.Up);
    }
}
