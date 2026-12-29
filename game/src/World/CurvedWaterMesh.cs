#nullable enable
using Godot;

namespace Fronteris.World;

/// <summary>
/// Generates smooth multi-segment curved polygon water geometry (ZERO sawtooth discard steps!):
/// - ShapeMode 0: Continuous curved meandering brook ribbon following exact CarvedBasinTerrain centerline
/// - ShapeMode 1: Organic curved cove lake polygon with concentric shore-to-center rings
/// - ShapeMode 2: Subdivided rectangular stone canal surface
/// </summary>
public partial class CurvedWaterMesh : MeshInstance3D
{
    [Export] public int ShapeMode { get; set; } = 0;
    [Export] public Material? WaterMaterial { get; set; }

    // Mode 0 (Meandering brook ribbon)
    [Export] public float RibbonLength { get; set; } = 19.6f;
    [Export] public float StreamHalfWidth { get; set; } = 1.72f;
    [Export] public float StreamMeanderAmp { get; set; } = 1.15f;
    [Export] public float StreamMeanderFreq { get; set; } = 0.36f;

    // Mode 1 (Organic lake polygon) / Mode 2 (Canal rect)
    [Export] public Vector2 BasinRadii { get; set; } = new Vector2(6.15f, 4.55f);

    private bool _built;

    public override void _Ready()
    {
        EnsureMeshBuilt();
    }

    public void EnsureMeshBuilt()
    {
        if (_built) return;
        _built = true;

        ArrayMesh mesh = ShapeMode switch
        {
            0 => BuildBrookRibbonMesh(),
            1 => BuildOrganicLakeMesh(),
            _ => BuildCanalRectMesh(),
        };

        Mesh = mesh;
        Layers = 2; // Water surface layer
        CastShadow = ShadowCastingSetting.Off;
        if (WaterMaterial != null && MaterialOverride == null)
        {
            SetSurfaceOverrideMaterial(0, WaterMaterial);
        }
    }

    private ArrayMesh BuildBrookRibbonMesh()
    {
        const int segZ = 72;
        const int segX = 10;
        float zMin = -RibbonLength * 0.5f;
        float zMax = RibbonLength * 0.5f;

        Vector3[,] pts = new Vector3[segX + 1, segZ + 1];
        Vector2[,] uvs = new Vector2[segX + 1, segZ + 1];

        for (int iz = 0; iz <= segZ; iz++)
        {
            float tz = iz / (float)segZ;
            float z = Mathf.Lerp(zMin, zMax, tz);
            // Local X relative to Brook parent (placed at StreamCenterX)
            float localCx = Mathf.Sin(z * StreamMeanderFreq) * StreamMeanderAmp;
            float hw = CarvedBasinTerrain.EvaluateBrookHalfWidth(z, StreamHalfWidth);
            for (int ix = 0; ix <= segX; ix++)
            {
                float tx = ix / (float)segX;
                float x = localCx + Mathf.Lerp(-hw, hw, tx);
                pts[ix, iz] = new Vector3(x, 0.0f, z);
                uvs[ix, iz] = new Vector2(tx, tz);
            }
        }

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int iz = 0; iz < segZ; iz++)
        {
            for (int ix = 0; ix < segX; ix++)
            {
                AddQuad(st, pts[ix, iz], pts[ix + 1, iz], pts[ix + 1, iz + 1], pts[ix, iz + 1],
                            uvs[ix, iz], uvs[ix + 1, iz], uvs[ix + 1, iz + 1], uvs[ix, iz + 1]);
            }
        }
        st.GenerateTangents();
        return st.Commit();
    }

    private ArrayMesh BuildOrganicLakeMesh()
    {
        const int segAng = 72;
        const int rings = 8;

        Vector3[,] pts = new Vector3[segAng + 1, rings + 1];
        Vector2[,] uvs = new Vector2[segAng + 1, rings + 1];

        for (int ia = 0; ia <= segAng; ia++)
        {
            float ta = ia / (float)segAng;
            float ang = ta * Mathf.Tau;
            float edgeR = CarvedBasinTerrain.EvaluateLakeEdgeRadius(ang);
            float cosA = Mathf.Cos(ang);
            float sinA = Mathf.Sin(ang);

            for (int ir = 0; ir <= rings; ir++)
            {
                float tr = ir / (float)rings; // 0 = center, 1 = shoreline
                float r = edgeR * tr;
                float nx = cosA * r;
                float nz = sinA * r - 0.12f * Mathf.Sin(nx * 2.1f) * tr;
                pts[ia, ir] = new Vector3(nx * BasinRadii.X, 0.0f, nz * BasinRadii.Y);
                // UV.y = 1 at deep center, 0 at shoreline edge!
                uvs[ia, ir] = new Vector2(ta, 1.0f - tr);
            }
        }

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int ia = 0; ia < segAng; ia++)
        {
            // Innermost fan triangles (zero degenerate vertices!)
            st.SetNormal(Vector3.Up); st.SetUV(uvs[ia, 0]); st.AddVertex(pts[ia, 0]);
            st.SetNormal(Vector3.Up); st.SetUV(uvs[ia, 1]); st.AddVertex(pts[ia, 1]);
            st.SetNormal(Vector3.Up); st.SetUV(uvs[ia + 1, 1]); st.AddVertex(pts[ia + 1, 1]);
        }
        for (int ir = 1; ir < rings; ir++)
        {
            for (int ia = 0; ia < segAng; ia++)
            {
                // Clockwise from +Y -> +Y upward front-facing normal
                AddQuad(st,
                    pts[ia, ir], pts[ia, ir + 1], pts[ia + 1, ir + 1], pts[ia + 1, ir],
                    uvs[ia, ir], uvs[ia, ir + 1], uvs[ia + 1, ir + 1], uvs[ia + 1, ir]);
            }
        }
        st.GenerateTangents();
        return st.Commit();
    }

    private ArrayMesh BuildCanalRectMesh()
    {
        const int segX = 8;
        const int segZ = 12;
        float hw = BasinRadii.X;
        float hd = BasinRadii.Y;

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int iz = 0; iz < segZ; iz++)
        {
            float tz0 = iz / (float)segZ;
            float tz1 = (iz + 1) / (float)segZ;
            float z0 = Mathf.Lerp(-hd, hd, tz0);
            float z1 = Mathf.Lerp(-hd, hd, tz1);
            for (int ix = 0; ix < segX; ix++)
            {
                float tx0 = ix / (float)segX;
                float tx1 = (ix + 1) / (float)segX;
                float x0 = Mathf.Lerp(-hw, hw, tx0);
                float x1 = Mathf.Lerp(-hw, hw, tx1);
                AddQuad(st,
                    new Vector3(x0, 0, z0), new Vector3(x1, 0, z0), new Vector3(x1, 0, z1), new Vector3(x0, 0, z1),
                    new Vector2(tx0, tz0), new Vector2(tx1, tz0), new Vector2(tx1, tz1), new Vector2(tx0, tz1));
            }
        }
        st.GenerateTangents();
        return st.Commit();
    }

    private static void AddQuad(
        SurfaceTool st,
        Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3,
        Vector2 uv0, Vector2 uv1, Vector2 uv2, Vector2 uv3)
    {
        st.SetNormal(Vector3.Up);
        st.SetUV(uv0); st.AddVertex(v0);
        st.SetNormal(Vector3.Up);
        st.SetUV(uv1); st.AddVertex(v1);
        st.SetNormal(Vector3.Up);
        st.SetUV(uv2); st.AddVertex(v2);

        st.SetNormal(Vector3.Up);
        st.SetUV(uv0); st.AddVertex(v0);
        st.SetNormal(Vector3.Up);
        st.SetUV(uv2); st.AddVertex(v2);
        st.SetNormal(Vector3.Up);
        st.SetUV(uv3); st.AddVertex(v3);
    }
}
