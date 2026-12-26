#nullable enable
using Godot;

namespace Hookt.Render;

/// <summary>Glyph material ids. Must match render/glyph_ramps.json order.</summary>
public enum GlyphMat
{
    None = 0,
    Stone = 1,
    Foliage = 2,
    Water = 3,
    Sand = 4,
    Wood = 5,
    Grass = 6,
    Fire = 7,
    Character = 8,
}

/// <summary>
/// Committed dual-layer tagging:
/// - World meshes & CSG terrain draw on <see cref="WorldLayer"/> (seen by ColorView).
/// - At runtime each gets an invisible-to-colour mirror on <see cref="IdLayer"/> (seen by IdView)
///   that writes its exact material id, depth, and surface normal for ascii_grid.gdshader.
/// </summary>
public static class GlyphTag
{
    public const uint WorldLayer = 1u << 0;
    public const uint IdLayer = 1u << 1;
    public const uint FxLayer = 1u << 2;
    public const uint CharLayer = 1u << 3;
    public const uint FadeWorldLayer = 1u << 4;
    public const uint FadeIdLayer = 1u << 5;

    private static Shader? _idShader;
    private static readonly System.Collections.Generic.Dictionary<GlyphMat, ShaderMaterial> Cache = new();

    public static void Tag(MeshInstance3D mesh, GlyphMat mat)
    {
        mesh.Layers = WorldLayer;
        if (Engine.IsEditorHint()) return;
        if (mesh.GetNodeOrNull("IdMirror") != null) return;

        var mirror = new MeshInstance3D
        {
            Name = "IdMirror",
            Mesh = mesh.Mesh,
            Skin = mesh.Skin,
            Skeleton = mesh.Skeleton,
            Layers = IdLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = IdMaterial(mat),
        };
        mesh.AddChild(mirror);
    }

    /// <summary>
    /// Creates a runtime-only IdLayer mirror clone of a CSG root (e.g. SandCSG / GrassCSG / StoneCSG)
    /// so editor-sculpted CSG terrain gets exact per-material ASCII ramps and outlines.
    /// </summary>
    public static void TagCsg(CsgShape3D csg, GlyphMat mat)
    {
        csg.Layers = WorldLayer;
        if (Engine.IsEditorHint()) return;

        var parent = csg.GetParent();
        if (parent == null || parent.GetNodeOrNull(csg.Name + "_IdMirror") != null) return;

        if (csg.Duplicate() is not CsgShape3D mirror) return;
        mirror.Name = csg.Name + "_IdMirror";
        mirror.UseCollision = false;
        mirror.Layers = IdLayer;
        mirror.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        var idMat = IdMaterial(mat);
        mirror.MaterialOverride = idMat;
        ApplyIdMaterialRecursive(mirror, idMat);
        parent.CallDeferred(Node.MethodName.AddChild, mirror);
    }

    private static void ApplyIdMaterialRecursive(Node node, ShaderMaterial idMat)
    {
        if (node is CsgShape3D shape)
        {
            shape.Layers = IdLayer;
            shape.UseCollision = false;
            shape.MaterialOverride = idMat;
            if (shape is CsgPrimitive3D)
                shape.Set("material", idMat);
        }
        foreach (Node child in node.GetChildren())
            ApplyIdMaterialRecursive(child, idMat);
    }

    private static ShaderMaterial IdMaterial(GlyphMat mat)
    {
        if (Cache.TryGetValue(mat, out var m)) return m;
        _idShader ??= GD.Load<Shader>("res://render/shaders/material_id.gdshader");
        m = new ShaderMaterial { Shader = _idShader };
        m.SetShaderParameter("material_id", (int)mat);
        Cache[mat] = m;
        return m;
    }
}
