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
/// Render layers: world meshes draw on <see cref="WorldLayer"/> (seen by the colour camera),
/// and each gets an invisible-to-colour mirror on <see cref="IdLayer"/> that writes its material id.
/// </summary>
public static class GlyphTag
{
    public const uint WorldLayer = 1u << 0;
    public const uint IdLayer = 1u << 1;
    public const uint FxLayer = 1u << 2;

    private static Shader? _idShader;
    private static readonly System.Collections.Generic.Dictionary<GlyphMat, ShaderMaterial> Cache = new();

    public static void Tag(MeshInstance3D mesh, GlyphMat mat)
    {
        mesh.Layers = WorldLayer;
        var mirror = new MeshInstance3D
        {
            Name = "IdMirror",
            Mesh = mesh.Mesh,
            Layers = IdLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = IdMaterial(mat),
        };
        mesh.AddChild(mirror);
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
