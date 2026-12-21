using Godot;
using Hookt.Render;

namespace Hookt.World;

/// <summary>
/// Blockout test island built from primitives. Every mesh is tagged with a glyph material.
/// </summary>
public partial class IslandBuilder : Node3D
{
    public override void _Ready()
    {
        BuildEnvironment();
        BuildTerrain();
        AddChild(new IsoCamera { Name = "IsoCamera", Position = new Vector3(1, 0, 2) });
    }

    private void BuildEnvironment()
    {
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color("050714"),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("2a3550"),
            AmbientLightEnergy = 0.8f,
        };
        AddChild(new WorldEnvironment { Environment = env });

        AddChild(new DirectionalLight3D
        {
            Name = "Moon",
            LightColor = new Color("9fb4e8"),
            LightEnergy = 0.9f,
            ShadowEnabled = true,
            RotationDegrees = new Vector3(-50, -30, 0),
        });

        AddChild(new OmniLight3D
        {
            Name = "FireLight",
            LightColor = new Color("ff9b4a"),
            LightEnergy = 3f,
            OmniRange = 9f,
            Position = new Vector3(-3, 1.2f, 4),
        });
    }

    private void BuildTerrain()
    {
        Box("Water", new Vector3(120, 0.2f, 120), new Vector3(0, -0.6f, 0), "0e2a44", GlyphMat.Water);
        Box("Sand", new Vector3(14, 0.8f, 12), new Vector3(0, -0.3f, 0), "8a7a58", GlyphMat.Sand);
        Box("Grass", new Vector3(10, 0.5f, 8), new Vector3(-1, 0.3f, -1), "2f6b3f", GlyphMat.Grass);

        Box("Dock", new Vector3(2, 0.2f, 9), new Vector3(5, 0.15f, 7.5f), "6b4a2b", GlyphMat.Wood);
        for (int i = 0; i < 4; i++)
            Box($"DockPost{i}", new Vector3(0.3f, 1.2f, 0.3f),
                new Vector3(i % 2 == 0 ? 4.1f : 5.9f, -0.1f, 4.5f + (i / 2) * 6f), "4a331e", GlyphMat.Wood);

        Box("Trunk", new Vector3(0.6f, 3f, 0.6f), new Vector3(-4, 2f, -3), "5a3d24", GlyphMat.Wood);
        Sphere("Foliage1", 2.0f, new Vector3(-4, 4.5f, -3), "2d7a46", GlyphMat.Foliage);
        Sphere("Foliage2", 1.4f, new Vector3(-3.0f, 3.9f, -2.2f), "3a8a50", GlyphMat.Foliage);

        Box("Rock", new Vector3(1.5f, 1.2f, 1.2f), new Vector3(3, 0.9f, -4), "6a7390", GlyphMat.Stone);
        Box("Rock2", new Vector3(0.9f, 0.7f, 0.8f), new Vector3(4.2f, 0.6f, -3.2f), "5d6684", GlyphMat.Stone);
        Box("Fire", new Vector3(0.8f, 0.3f, 0.8f), new Vector3(-3, 0.7f, 4), "e07a30", GlyphMat.Fire, emissive: true);
    }

    private void Box(string name, Vector3 size, Vector3 pos, string color, GlyphMat mat, bool emissive = false) =>
        Add(name, new BoxMesh { Size = size }, pos, color, mat, emissive);

    private void Sphere(string name, float r, Vector3 pos, string color, GlyphMat mat) =>
        Add(name, new SphereMesh { Radius = r, Height = r * 2 }, pos, color, mat, false);

    private void Add(string name, Mesh mesh, Vector3 pos, string color, GlyphMat mat, bool emissive)
    {
        var c = new Color(color);
        var mi = new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            Position = pos,
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = c,
                Roughness = 1f,
                EmissionEnabled = emissive,
                Emission = c,
                EmissionEnergyMultiplier = 1.5f,
            },
        };
        AddChild(mi);
        GlyphTag.Tag(mi, mat);
    }
}
