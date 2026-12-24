#nullable enable
using Godot;
using Hookt.Render;

namespace Hookt.World;

public enum MapPropKind
{
    OakTree,
    PineTree,
    BoulderCluster,
    Campfire,
    LanternPost,
    MerchantStall,
}

/// <summary>
/// Reusable modular map prop. Drag any prefab from scenes/props/ into an island scene in the
/// Godot 3D Editor (or instantiate from code) — it automatically builds its ASCII-tagged meshes,
/// registers obstacles with MapQuery, and registers campfires/lanterns with WorldLighting.
/// </summary>
[GlobalClass]
public partial class MapProp : Node3D
{
    [Export] public MapPropKind Kind = MapPropKind.OakTree;
    [Export] public float PropScale = 1.0f;

    public override void _Ready()
    {
        Scale = Vector3.One * PropScale;
        switch (Kind)
        {
            case MapPropKind.OakTree: BuildOakTree(); break;
            case MapPropKind.PineTree: BuildPineTree(); break;
            case MapPropKind.BoulderCluster: BuildBoulderCluster(); break;
            case MapPropKind.Campfire: BuildCampfire(); break;
            case MapPropKind.LanternPost: BuildLanternPost(); break;
            case MapPropKind.MerchantStall: BuildMerchantStall(); break;
        }
    }

    private void BuildOakTree()
    {
        AddPart("Trunk", new BoxMesh { Size = new Vector3(0.65f, 3.1f, 0.65f) }, new Vector3(0f, 1.55f, 0f), "5a3d24", GlyphMat.Wood);
        AddPart("Canopy1", new SphereMesh { Radius = 2.0f, Height = 3.6f }, new Vector3(0f, 3.8f, 0f), "2d7a46", GlyphMat.Foliage);
        AddPart("Canopy2", new SphereMesh { Radius = 1.45f, Height = 2.7f }, new Vector3(1.05f, 3.25f, 0.75f), "3a8a50", GlyphMat.Foliage);
        AddPart("Canopy3", new SphereMesh { Radius = 1.25f, Height = 2.4f }, new Vector3(-0.95f, 3.15f, -0.65f), "256a3c", GlyphMat.Foliage);
        MapQuery.Instance?.RegisterObstacle(this, new Vector3(0.55f, 1.5f, 0.55f), isCylinder: true);
    }

    private void BuildPineTree()
    {
        AddPart("Trunk", new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.34f, Height = 2.6f }, new Vector3(0f, 1.3f, 0f), "4f3520", GlyphMat.Wood);
        AddPart("Tier1", new CylinderMesh { TopRadius = 0.25f, BottomRadius = 1.65f, Height = 2.0f }, new Vector3(0f, 2.3f, 0f), "24683b", GlyphMat.Foliage);
        AddPart("Tier2", new CylinderMesh { TopRadius = 0.18f, BottomRadius = 1.30f, Height = 1.8f }, new Vector3(0f, 3.55f, 0f), "2d7845", GlyphMat.Foliage);
        AddPart("Tier3", new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.85f, Height = 1.5f }, new Vector3(0f, 4.65f, 0f), "388852", GlyphMat.Foliage);
        MapQuery.Instance?.RegisterObstacle(this, new Vector3(0.52f, 1.5f, 0.52f), isCylinder: true);
    }

    private void BuildBoulderCluster()
    {
        AddPart("RockMain", new BoxMesh { Size = new Vector3(1.7f, 1.35f, 1.45f) }, new Vector3(0f, 0.65f, 0f), "6a7390", GlyphMat.Stone);
        AddPart("RockSide", new BoxMesh { Size = new Vector3(1.05f, 0.85f, 0.95f) }, new Vector3(1.1f, 0.40f, 0.65f), "58627e", GlyphMat.Stone);
        AddPart("RockSmall", new BoxMesh { Size = new Vector3(0.75f, 0.55f, 0.70f) }, new Vector3(-0.85f, 0.28f, 0.75f), "747e9c", GlyphMat.Stone);
        MapQuery.Instance?.RegisterObstacle(this, new Vector3(1.35f, 0.8f, 1.15f), isCylinder: false);
    }

    private void BuildCampfire()
    {
        // Stone ring + crossed logs + glowing embers.
        for (int i = 0; i < 6; i++)
        {
            float a = i * (Mathf.Tau / 6f);
            AddPart($"Stone{i}", new BoxMesh { Size = new Vector3(0.32f, 0.24f, 0.32f) },
                new Vector3(Mathf.Cos(a) * 0.68f, 0.12f, Mathf.Sin(a) * 0.68f), "646d88", GlyphMat.Stone);
        }
        AddPart("LogA", new BoxMesh { Size = new Vector3(1.0f, 0.22f, 0.24f) }, new Vector3(0f, 0.16f, 0f), "583a22", GlyphMat.Wood, rotYDeg: 30f);
        AddPart("LogB", new BoxMesh { Size = new Vector3(1.0f, 0.22f, 0.24f) }, new Vector3(0f, 0.18f, 0f), "4c321d", GlyphMat.Wood, rotYDeg: -35f);
        var fireMat = AddPart("Embers", new BoxMesh { Size = new Vector3(0.78f, 0.36f, 0.78f) }, new Vector3(0f, 0.30f, 0f), "e88232", GlyphMat.Fire, emissive: true);

        Vector3 fireWorld = GlobalPosition + new Vector3(0f, 0.45f, 0f);
        MapQuery.Instance?.RegisterFire(fireWorld);
        MapQuery.Instance?.RegisterObstacle(this, new Vector3(0.85f, 0.6f, 0.85f), isCylinder: true);

        var lighting = GetTree().GetFirstNodeInGroup("world_lighting") as WorldLighting;
        lighting?.RegisterPointLight(GlobalPosition + new Vector3(0f, 1.0f, 0f), fireMat, baseEnergy: 3.8f, baseRange: 10.5f, hexColor: "ff9b4a");
    }

    private void BuildLanternPost()
    {
        AddPart("Post", new BoxMesh { Size = new Vector3(0.22f, 2.3f, 0.22f) }, new Vector3(0f, 1.15f, 0f), "523923", GlyphMat.Wood);
        AddPart("Arm", new BoxMesh { Size = new Vector3(0.65f, 0.14f, 0.14f) }, new Vector3(0.25f, 2.18f, 0f), "523923", GlyphMat.Wood);
        var glowMat = AddPart("Lantern", new BoxMesh { Size = new Vector3(0.34f, 0.42f, 0.34f) }, new Vector3(0.48f, 1.92f, 0f), "f4b860", GlyphMat.Fire, emissive: true);
        MapQuery.Instance?.RegisterObstacle(this, new Vector3(0.28f, 1.2f, 0.28f), isCylinder: true);

        var lighting = GetTree().GetFirstNodeInGroup("world_lighting") as WorldLighting;
        lighting?.RegisterPointLight(GlobalPosition + new Vector3(0.48f, 1.95f, 0f), glowMat, baseEnergy: 2.3f, baseRange: 7.5f, hexColor: "ffc570");
    }

    private void BuildMerchantStall()
    {
        // Cozy wooden fish-monger stall with counter, posts, awning, and warm hanging lantern.
        AddPart("Counter", new BoxMesh { Size = new Vector3(3.0f, 1.05f, 1.2f) }, new Vector3(0f, 0.52f, 0f), "6e4c2e", GlyphMat.Wood);
        AddPart("PostFL", new BoxMesh { Size = new Vector3(0.20f, 2.4f, 0.20f) }, new Vector3(-1.35f, 1.2f, 0.48f), "4e341e", GlyphMat.Wood);
        AddPart("PostFR", new BoxMesh { Size = new Vector3(0.20f, 2.4f, 0.20f) }, new Vector3(1.35f, 1.2f, 0.48f), "4e341e", GlyphMat.Wood);
        AddPart("PostBL", new BoxMesh { Size = new Vector3(0.20f, 2.2f, 0.20f) }, new Vector3(-1.35f, 1.1f, -0.48f), "4e341e", GlyphMat.Wood);
        AddPart("PostBR", new BoxMesh { Size = new Vector3(0.20f, 2.2f, 0.20f) }, new Vector3(1.35f, 1.1f, -0.48f), "4e341e", GlyphMat.Wood);
        AddPart("Awning", new BoxMesh { Size = new Vector3(3.3f, 0.20f, 1.85f) }, new Vector3(0f, 2.38f, 0.05f), "b85242", GlyphMat.Wood, rotXDeg: 10f);
        AddPart("Crate", new BoxMesh { Size = new Vector3(0.65f, 0.65f, 0.65f) }, new Vector3(1.85f, 0.32f, 0.1f), "7c5a38", GlyphMat.Wood);
        var lampMat = AddPart("StallLamp", new BoxMesh { Size = new Vector3(0.32f, 0.36f, 0.32f) }, new Vector3(-1.05f, 2.05f, 0.52f), "ffd078", GlyphMat.Fire, emissive: true);

        MapQuery.Instance?.RegisterObstacle(this, new Vector3(1.75f, 1.2f, 0.85f), isCylinder: false);

        var lighting = GetTree().GetFirstNodeInGroup("world_lighting") as WorldLighting;
        lighting?.RegisterPointLight(GlobalPosition + new Vector3(-1.05f, 2.1f, 0.8f), lampMat, baseEnergy: 2.5f, baseRange: 8.5f, hexColor: "ffc878");
    }

    private StandardMaterial3D AddPart(string name, Mesh mesh, Vector3 pos, string hex, GlyphMat mat, bool emissive = false, float rotXDeg = 0f, float rotYDeg = 0f)
    {
        var c = new Color(hex);
        var std = new StandardMaterial3D
        {
            AlbedoColor = c,
            Roughness = 1f,
            EmissionEnabled = emissive,
            Emission = c,
            EmissionEnergyMultiplier = 1.5f,
        };
        var mi = new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            Position = pos,
            RotationDegrees = new Vector3(rotXDeg, rotYDeg, 0f),
            MaterialOverride = std,
        };
        AddChild(mi);
        GlyphTag.Tag(mi, mat);
        return std;
    }
}
