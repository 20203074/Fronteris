#nullable enable
using System;
using System.Collections.Generic;
using Godot;

namespace Fronteris.World;

/// <summary>
/// Shared 100% external hot-swap GLB & .tres material binder for Fronteris Concentric World maps.
/// Every .glb in res://assets/models/diorama/ automatically binds its material slots to external
/// res://assets/materials/diorama/<slot>.tres resources (zero inline .tscn materials!).
/// </summary>
public static class DioramaAssetHelper
{
    public const string ModelsDir = "res://assets/models/diorama";
    public const string MaterialsDir = "res://assets/materials/diorama";

    private static readonly Dictionary<string, Material> MatCache = new(StringComparer.OrdinalIgnoreCase);

    public static Material? LoadExternalMaterial(string matName)
    {
        if (string.IsNullOrWhiteSpace(matName)) return null;
        int dot = matName.IndexOf('.');
        if (dot > 0) matName = matName[..dot];

        if (MatCache.TryGetValue(matName, out Material? cached) && GodotObject.IsInstanceValid(cached))
        {
            return cached;
        }

        string path = $"{MaterialsDir}/{matName}.tres";
        if (!ResourceLoader.Exists(path)) return null;
        Material? loaded = ResourceLoader.Load<Material>(path);
        if (loaded != null)
        {
            MatCache[matName] = loaded;
        }
        return loaded;
    }

    public static Node3D? SpawnGlb(
        Node parent,
        string glbName,
        Vector3 pos,
        float yawDeg = 0.0f,
        float scale = 1.0f,
        bool addTrimeshCollision = false,
        uint renderLayerMask = 1,
        string? forceMaterial = null,
        bool castShadow = true)
    {
        string path = $"{ModelsDir}/{glbName}";
        if (!ResourceLoader.Exists(path))
        {
            GD.PushWarning($"[DioramaAssetHelper] Missing GLB: {path}");
            return null;
        }

        PackedScene? packed = ResourceLoader.Load<PackedScene>(path);
        if (packed == null) return null;

        Node inst = packed.Instantiate();
        if (inst is not Node3D n3)
        {
            inst.QueueFree();
            return null;
        }

        n3.Position = pos;
        n3.RotationDegrees = new Vector3(0.0f, yawDeg, 0.0f);
        n3.Scale = Vector3.One * scale;
        parent.AddChild(n3);

        BindMaterialsRecursive(n3, addTrimeshCollision, renderLayerMask, forceMaterial, castShadow);
        return n3;
    }

    public static void BindMaterialsRecursive(
        Node node,
        bool addTrimeshCollision,
        uint renderLayerMask,
        string? forceMaterial,
        bool castShadow = true)
    {
        if (node is MeshInstance3D mi && mi.Mesh != null)
        {
            mi.Layers = renderLayerMask;
            mi.CastShadow = castShadow
                ? GeometryInstance3D.ShadowCastingSetting.On
                : GeometryInstance3D.ShadowCastingSetting.Off;

            int surfCount = mi.Mesh.GetSurfaceCount();
            for (int s = 0; s < surfCount; s++)
            {
                Material? resolved = null;
                if (!string.IsNullOrEmpty(forceMaterial))
                {
                    resolved = LoadExternalMaterial(forceMaterial);
                }
                else
                {
                    Material? srcMat = mi.Mesh.SurfaceGetMaterial(s);
                    string slotName = srcMat?.ResourceName ?? string.Empty;
                    resolved = LoadExternalMaterial(slotName);
                }
                if (resolved != null)
                {
                    mi.SetSurfaceOverrideMaterial(s, resolved);
                }
            }

            if (addTrimeshCollision)
            {
                mi.CreateTrimeshCollision();
            }
        }

        foreach (Node ch in node.GetChildren())
        {
            BindMaterialsRecursive(ch, addTrimeshCollision, renderLayerMask, forceMaterial, castShadow);
        }
    }

    public static MeshInstance3D? FindFirstMeshInstance(Node? root)
    {
        if (root == null) return null;
        if (root is MeshInstance3D mi) return mi;
        foreach (Node ch in root.GetChildren())
        {
            MeshInstance3D? found = FindFirstMeshInstance(ch);
            if (found != null) return found;
        }
        return null;
    }
}
