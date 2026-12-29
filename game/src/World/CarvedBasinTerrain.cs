#nullable enable
using System;
using Godot;

namespace Fronteris.World;

/// <summary>
/// Generates a clean subdivided ground mesh with truly carved water depressions
/// (meandering brook bed y=-0.35m, recessed town canal y=-0.25m, concave lake basin y=-0.45m)
/// plus exact trimesh collision. Uses external .tres ground blend materials (100% PNG hot-swap)
/// and lives on visual Render Layer 4 so planar water reflections never get occluded by undersides.
/// </summary>
public partial class CarvedBasinTerrain : StaticBody3D
{
    [Export] public int BasinKind { get; set; } // 0=Flat, 1=GladeBrook, 2=TownCanal, 3=PlainsLake
    [Export] public Vector2 TerrainSize { get; set; } = new Vector2(44.0f, 36.0f);
    [Export] public Vector2 PlayableHalfExtents { get; set; } = new Vector2(12.0f, 9.0f);
    [Export] public Material? GroundMaterial { get; set; }

    // Glade meandering brook parameters (shared with CurvedWaterMesh)
    [Export] public float StreamCenterX { get; set; } = 6.2f;
    [Export] public float StreamHalfWidth { get; set; } = 1.60f;
    [Export] public float StreamMeanderAmp { get; set; } = 1.15f;
    [Export] public float StreamMeanderFreq { get; set; } = 0.36f;
    [Export] public float BedDepth { get; set; } = -0.35f;

    // Town canal / Plains lake center & radii
    [Export] public Vector2 BasinCenter { get; set; } = new Vector2(10.4f, 8.4f);
    [Export] public Vector2 BasinRadii { get; set; } = new Vector2(6.0f, 4.4f);

    public override void _Ready()
    {
        BuildTerrainMeshAndCollision();
    }

    public static float EvaluateBrookCenterX(float z, float centerX, float amp, float freq)
    {
        return centerX + Mathf.Sin(z * freq) * amp;
    }

    public static float EvaluateBrookHalfWidth(float z, float baseHalfWidth)
    {
        return baseHalfWidth + Mathf.Sin(z * 0.90f + 1.1f) * 0.18f;
    }

    public static float EvaluateLakeEdgeRadius(float ang)
    {
        return 0.90f + 0.08f * Mathf.Sin(ang * 3.0f + 0.6f) + 0.05f * Mathf.Cos(ang * 5.0f - 0.9f);
    }

    public float SampleHeight(float x, float z)
    {
        if (BasinKind == 1)
        {
            float cx = EvaluateBrookCenterX(z, StreamCenterX, StreamMeanderAmp, StreamMeanderFreq);
            float hw = EvaluateBrookHalfWidth(z, StreamHalfWidth);
            float dist = Mathf.Abs(x - cx);
            float bankOuter = hw + 0.95f;
            float bedInner = hw * 0.48f;
            if (dist >= bankOuter) return 0.0f;
            if (dist <= bedInner) return BedDepth;
            float t = (dist - bedInner) / Mathf.Max(0.01f, bankOuter - bedInner);
            float s = t * t * (3.0f - 2.0f * t);
            return Mathf.Lerp(BedDepth, 0.0f, s);
        }

        if (BasinKind == 2)
        {
            // Recessed rectangular stone canal at BasinCenter with half-extents BasinRadii
            float dx = Mathf.Abs(x - BasinCenter.X) - BasinRadii.X;
            float dz = Mathf.Abs(z - BasinCenter.Y) - BasinRadii.Y;
            float edge = Mathf.Max(dx, dz);
            if (edge >= 0.14f) return 0.0f;
            if (edge <= -0.14f) return BedDepth;
            float t = (edge + 0.14f) / 0.28f;
            float s = t * t * (3.0f - 2.0f * t);
            return Mathf.Lerp(BedDepth, 0.0f, s);
        }

        if (BasinKind == 3)
        {
            float nx = (x - BasinCenter.X) / Mathf.Max(0.1f, BasinRadii.X);
            float nz = (z - BasinCenter.Y) / Mathf.Max(0.1f, BasinRadii.Y);
            float ang = Mathf.Atan2(nz, nx);
            float rad = EvaluateLakeEdgeRadius(ang);
            float r = new Vector2(nx, nz + 0.12f * Mathf.Sin(nx * 2.1f)).Length();
            float outer = rad + 0.20f;
            float inner = rad * 0.56f;
            if (r >= outer) return 0.0f;
            if (r <= inner) return BedDepth;
            float t = (r - inner) / Mathf.Max(0.01f, outer - inner);
            float s = t * t * (3.0f - 2.0f * t);
            return Mathf.Lerp(BedDepth, 0.0f, s);
        }

        return 0.0f;
    }

    private float[] BuildAxisCoords(float totalHalf, float playableHalf, int innerDivs, int outerDivs)
    {
        float pHalf = Mathf.Min(totalHalf - 0.5f, playableHalf + 1.5f);
        int total = outerDivs + innerDivs + outerDivs + 1;
        float[] arr = new float[total];
        int k = 0;
        for (int i = 0; i < outerDivs; i++)
        {
            float t = i / (float)outerDivs;
            arr[k++] = Mathf.Lerp(-totalHalf, -pHalf, t);
        }
        for (int i = 0; i <= innerDivs; i++)
        {
            float t = i / (float)innerDivs;
            arr[k++] = Mathf.Lerp(-pHalf, pHalf, t);
        }
        for (int i = 1; i <= outerDivs; i++)
        {
            float t = i / (float)outerDivs;
            arr[k++] = Mathf.Lerp(pHalf, totalHalf, t);
        }
        return arr;
    }

    private void BuildTerrainMeshAndCollision()
    {
        float halfW = TerrainSize.X * 0.5f;
        float halfD = TerrainSize.Y * 0.5f;

        float[] xs = BuildAxisCoords(halfW, PlayableHalfExtents.X, innerDivs: 76, outerDivs: 6);
        float[] zs = BuildAxisCoords(halfD, PlayableHalfExtents.Y, innerDivs: 64, outerDivs: 6);
        int nx = xs.Length;
        int nz = zs.Length;

        float[,] ys = new float[nx, nz];
        for (int iz = 0; iz < nz; iz++)
        {
            for (int ix = 0; ix < nx; ix++)
            {
                ys[ix, iz] = SampleHeight(xs[ix], zs[iz]);
            }
        }

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        for (int iz = 0; iz < nz - 1; iz++)
        {
            for (int ix = 0; ix < nx - 1; ix++)
            {
                Vector3 v00 = new Vector3(xs[ix], ys[ix, iz], zs[iz]);
                Vector3 v10 = new Vector3(xs[ix + 1], ys[ix + 1, iz], zs[iz]);
                Vector3 v01 = new Vector3(xs[ix], ys[ix, iz + 1], zs[iz + 1]);
                Vector3 v11 = new Vector3(xs[ix + 1], ys[ix + 1, iz + 1], zs[iz + 1]);

                Vector2 uv00 = new Vector2((v00.X + halfW) / TerrainSize.X, (v00.Z + halfD) / TerrainSize.Y);
                Vector2 uv10 = new Vector2((v10.X + halfW) / TerrainSize.X, (v10.Z + halfD) / TerrainSize.Y);
                Vector2 uv01 = new Vector2((v01.X + halfW) / TerrainSize.X, (v01.Z + halfD) / TerrainSize.Y);
                Vector2 uv11 = new Vector2((v11.X + halfW) / TerrainSize.X, (v11.Z + halfD) / TerrainSize.Y);

                // Triangle 1 (clockwise from above -> +Y upward normal in Godot)
                st.SetUV(uv00); st.AddVertex(v00);
                st.SetUV(uv10); st.AddVertex(v10);
                st.SetUV(uv11); st.AddVertex(v11);

                // Triangle 2
                st.SetUV(uv00); st.AddVertex(v00);
                st.SetUV(uv11); st.AddVertex(v11);
                st.SetUV(uv01); st.AddVertex(v01);
            }
        }

        st.GenerateNormals();
        st.GenerateTangents();
        ArrayMesh visualMesh = st.Commit();

        MeshInstance3D? meshNode = GetNodeOrNull<MeshInstance3D>("TerrainMesh");
        if (meshNode == null)
        {
            meshNode = new MeshInstance3D { Name = "TerrainMesh" };
            AddChild(meshNode);
        }
        meshNode.Layers = 4; // Layer 4: main camera renders ground & recessed beds; planar reflection camera excludes Layer 4 undersides!
        meshNode.Mesh = visualMesh;
        if (GroundMaterial != null)
        {
            meshNode.MaterialOverride = GroundMaterial;
        }

        // Exact trimesh floor collision matching carved banks & flat ground seamlessly
        CollisionShape3D? colNode = GetNodeOrNull<CollisionShape3D>("TerrainCollision");
        if (colNode == null)
        {
            colNode = new CollisionShape3D { Name = "TerrainCollision" };
            AddChild(colNode);
        }
        colNode.Shape = visualMesh.CreateTrimeshShape();
    }
}
