#nullable enable
using Godot;
using Hookt.Render;

namespace Hookt.World;

/// <summary>
/// Builds the expanded multi-zone test island using scene-driven MapQuery, GlyphSurface,
/// MapProp, and FishingZoneVolume nodes. Any additional props or terrain placed directly
/// in the Godot 3D Editor under this node automatically participate in ASCII rendering,
/// walking/collision, grass scattering, lighting, and fishing zones.
/// </summary>
public partial class IslandBuilder : Node3D
{
    private MapQuery _map = null!;
    private WorldLighting _lighting = null!;

    public override void _Ready()
    {
        _map = new MapQuery
        {
            Name = "MapQuery",
            SpawnPosition = new Vector3(4.0f, 0.28f, 13.5f),
            ScenicCenter = new Vector3(1.5f, 0f, 4.5f),
        };
        AddChild(_map);

        _lighting = new WorldLighting { Name = "WorldLighting" };
        AddChild(_lighting);

        BuildWaterAndSeabed();
        BuildTerrain();
        BuildDocksAndBridge();
        BuildProps();
        BuildFishingZones();

        // Spawn FX, Player, FishingController, and Camera after MapQuery is populated.
        AddChild(new FreeGlyphFx { Name = "FreeGlyphFx" });
        AddChild(new Gameplay.PlayerController { Name = "Player" });
        AddChild(new Gameplay.FishingController { Name = "FishingController" });
        AddChild(new IsoCamera
        {
            Name = "IsoCamera",
            Position = _map.SpawnPosition,
            ScenicCenter = _map.ScenicCenter,
        });
    }

    private void BuildWaterAndSeabed()
    {
        // Submerged sand shelves around the island, cove, and east islet for shoreline foam & shallows.
        AddDecorBox("SeabedMain", new Vector3(34, 0.4f, 30), new Vector3(-2, -0.95f, 0), "5a523c", GlyphMat.Sand);
        AddDecorBox("SeabedCove", new Vector3(16, 0.4f, 22), new Vector3(-17, -0.95f, 5), "5a523c", GlyphMat.Sand);
        AddDecorBox("SeabedIslet", new Vector3(15, 0.4f, 16), new Vector3(22, -0.95f, 7), "5a523c", GlyphMat.Sand);
        AddDecorBox("SeabedCliff", new Vector3(16, 0.4f, 16), new Vector3(14, -0.95f, -10), "4c4b42", GlyphMat.Stone);

        var waterMat = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://render/shaders/water.gdshader"),
        };
        var mi = new MeshInstance3D
        {
            Name = "Water",
            Mesh = new PlaneMesh { Size = new Vector2(220, 220) },
            Position = new Vector3(0, MapQuery.WaterY, 0),
            MaterialOverride = waterMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(mi);
        GlyphTag.Tag(mi, GlyphMat.Water);
    }

    private void BuildTerrain()
    {
        // --- Base Sand Shorelines (top y = 0.10) ---
        AddSurface("SandCentral", new Vector3(25, 0.8f, 22), new Vector3(-0.5f, -0.3f, 1.0f), "8a7a58", GlyphMat.Sand);
        AddSurface("SandCoveNorth", new Vector3(11, 0.8f, 10), new Vector3(-16.5f, -0.3f, -1.0f), "857554", GlyphMat.Sand);
        AddSurface("SandCoveSpit", new Vector3(9, 0.8f, 5), new Vector3(-15.5f, -0.3f, 12.5f), "8a7a58", GlyphMat.Sand);
        AddSurface("SandEastIslet", new Vector3(8, 0.8f, 10), new Vector3(22.0f, -0.3f, 7.0f), "8a7a58", GlyphMat.Sand);

        // --- Grass Meadows & Knolls (top y = 0.55, auto-scatters ASCII grass) ---
        AddSurface("GrassMeadow", new Vector3(18, 0.5f, 16), new Vector3(-1.0f, 0.30f, 0.0f), "2f6b3f", GlyphMat.Grass, spawnGrass: true);
        AddSurface("GrassCoveKnoll", new Vector3(9, 0.5f, 7), new Vector3(-15.5f, 0.30f, -1.5f), "2c663b", GlyphMat.Grass, spawnGrass: true);
        AddSurface("GrassEastIslet", new Vector3(5, 0.5f, 7), new Vector3(22.0f, 0.30f, 7.0f), "327042", GlyphMat.Grass, spawnGrass: true);

        // Stepping stone trail across the central meadow (Pier -> Campfire -> Merchant -> Cliff).
        AddSurface("PathStep1", new Vector3(2.2f, 0.12f, 2.2f), new Vector3(3.6f, 0.52f, 8.0f), "737b94", GlyphMat.Stone);
        AddSurface("PathStep2", new Vector3(2.0f, 0.12f, 2.0f), new Vector3(1.5f, 0.52f, 6.2f), "6c748c", GlyphMat.Stone);
        AddSurface("PathStep3", new Vector3(2.0f, 0.12f, 2.0f), new Vector3(-0.6f, 0.52f, 5.2f), "737b94", GlyphMat.Stone);
        AddSurface("PathStep4", new Vector3(2.2f, 0.12f, 2.2f), new Vector3(4.2f, 0.52f, 5.6f), "6c748c", GlyphMat.Stone);

        // --- NW Pine Grove Terrace (top y = 1.10) ---
        AddSurface("TerraceStepNW", new Vector3(3.5f, 0.55f, 2.5f), new Vector3(-7.0f, 0.55f, -6.5f), "6a738e", GlyphMat.Stone);
        AddSurface("GrassTerraceNW", new Vector3(13, 0.6f, 10), new Vector3(-9.5f, 0.80f, -11.0f), "285f37", GlyphMat.Grass, spawnGrass: true);

        // --- NE Rocky Headland & Cliff Overlook (step 1.10 -> overlook 1.65) ---
        AddSurface("CliffMidStep", new Vector3(7, 0.7f, 7), new Vector3(8.5f, 0.75f, -8.0f), "636c87", GlyphMat.Stone);
        AddSurface("CliffOverlook", new Vector3(10, 1.2f, 12), new Vector3(14.0f, 1.05f, -10.0f), "6d7694", GlyphMat.Stone);
        // Decorative rocky cliff skirt along the water edge.
        AddDecorBox("CliffBaseNE", new Vector3(11.2f, 1.0f, 13.2f), new Vector3(14.2f, 0.10f, -10.2f), "505872", GlyphMat.Stone);
    }

    private void BuildDocksAndBridge()
    {
        // Main South Pier (top y = 0.28)
        AddSurface("MainPier", new Vector3(4.0f, 0.22f, 12.0f), new Vector3(4.0f, 0.17f, 16.0f), "6b4a2b", GlyphMat.Wood);
        for (int i = 0; i < 6; i++)
        {
            float px = i % 2 == 0 ? 2.25f : 5.75f;
            float pz = 11.5f + (i / 2) * 4.5f;
            AddDecorBox($"PierPost{i}", new Vector3(0.32f, 1.5f, 0.32f), new Vector3(px, -0.18f, pz), "4a331e", GlyphMat.Wood);
        }

        // West Cove Jetty (top y = 0.28)
        AddSurface("WestJetty", new Vector3(4.5f, 0.20f, 2.2f), new Vector3(-12.5f, 0.18f, 5.5f), "684829", GlyphMat.Wood);
        AddDecorBox("WestJettyPost1", new Vector3(0.28f, 1.4f, 0.28f), new Vector3(-14.4f, -0.2f, 4.6f), "4a331e", GlyphMat.Wood);
        AddDecorBox("WestJettyPost2", new Vector3(0.28f, 1.4f, 0.28f), new Vector3(-14.4f, -0.2f, 6.4f), "4a331e", GlyphMat.Wood);

        // East Wooden Footbridge across the water channel to the East Islet (top y = 0.28)
        AddSurface("EastBridge", new Vector3(8.5f, 0.22f, 2.6f), new Vector3(15.0f, 0.17f, 7.25f), "725030", GlyphMat.Wood);
        for (int i = 0; i < 4; i++)
        {
            float bx = i < 2 ? 12.6f : 17.4f;
            float bz = i % 2 == 0 ? 6.1f : 8.4f;
            AddDecorBox($"BridgePost{i}", new Vector3(0.30f, 1.5f, 0.30f), new Vector3(bx, -0.15f, bz), "4a331e", GlyphMat.Wood);
        }
    }

    private void BuildProps()
    {
        // Campfires (warm lights + rising ASCII sparks + nearest-fire crackle audio)
        AddProp("MainCampfire", MapPropKind.Campfire, new Vector3(-3.5f, 0.55f, 4.5f));
        AddProp("IsletCampfire", MapPropKind.Campfire, new Vector3(22.4f, 0.55f, 8.6f), scale: 0.85f);

        // Merchant Stall near the meadow trail
        AddProp("MerchantStall", MapPropKind.MerchantStall, new Vector3(5.2f, 0.55f, 2.8f), rotYDeg: -15f);

        // Lantern Posts marking piers, bridge, and cliff overlook
        AddProp("PierLantern", MapPropKind.LanternPost, new Vector3(5.55f, 0.28f, 21.0f), rotYDeg: 180f);
        AddProp("CoveLantern", MapPropKind.LanternPost, new Vector3(-11.2f, 0.28f, 4.7f), rotYDeg: 180f);
        AddProp("BridgeLantern", MapPropKind.LanternPost, new Vector3(11.3f, 0.28f, 8.3f));
        AddProp("CliffLantern", MapPropKind.LanternPost, new Vector3(17.2f, 1.65f, -13.5f), rotYDeg: -90f);

        // Trees (NW Pine Grove, Central Meadow framing, West Cove Knoll, East Islet)
        AddProp("OakMeadowW", MapPropKind.OakTree, new Vector3(-7.2f, 0.55f, -2.5f));
        AddProp("OakMeadowE", MapPropKind.OakTree, new Vector3(5.5f, 0.55f, -3.5f), scale: 0.92f);
        AddProp("PineGrove1", MapPropKind.PineTree, new Vector3(-13.5f, 1.10f, -13.5f), scale: 1.15f);
        AddProp("PineGrove2", MapPropKind.PineTree, new Vector3(-9.0f, 1.10f, -14.2f), scale: 1.0f);
        AddProp("PineGrove3", MapPropKind.PineTree, new Vector3(-5.2f, 1.10f, -12.0f), scale: 1.08f);
        AddProp("OakGrove", MapPropKind.OakTree, new Vector3(-13.2f, 1.10f, -8.5f), scale: 0.9f);
        AddProp("PineCove", MapPropKind.PineTree, new Vector3(-17.8f, 0.55f, -2.8f), scale: 0.95f);
        AddProp("PineIslet", MapPropKind.PineTree, new Vector3(21.4f, 0.55f, 4.6f), scale: 1.05f);

        // Boulder Clusters framing the cliff, cove spit, and north shore
        AddProp("BouldersCliffN", MapPropKind.BoulderCluster, new Vector3(12.2f, 1.65f, -14.0f), rotYDeg: 25f);
        AddProp("BouldersCliffE", MapPropKind.BoulderCluster, new Vector3(16.8f, 1.65f, -6.5f), rotYDeg: -40f, scale: 0.9f);
        AddProp("BouldersCoveSpit", MapPropKind.BoulderCluster, new Vector3(-18.2f, 0.10f, 12.8f), rotYDeg: 15f, scale: 0.85f);
        AddProp("BouldersNorth", MapPropKind.BoulderCluster, new Vector3(-0.5f, 0.55f, -7.2f), rotYDeg: 60f, scale: 0.85f);
    }

    private void BuildFishingZones()
    {
        AddZone("ZoneCove", "COVE", new Vector3(-17.0f, 0f, 7.5f), new Vector3(5.0f, 2f, 3.8f));
        AddZone("ZoneCliffDeep", "DEEP", new Vector3(23.5f, 0f, -13.5f), new Vector3(9.0f, 2f, 9.0f));
        AddZone("ZoneIsletDeep", "DEEP", new Vector3(31.5f, 0f, 7.0f), new Vector3(7.5f, 2f, 9.0f));
    }

    private void AddSurface(string name, Vector3 size, Vector3 pos, string color, GlyphMat mat, bool spawnGrass = false)
    {
        var surf = new GlyphSurface
        {
            Name = name,
            Position = pos,
            Material = mat,
            Walkable = true,
            Obstacle = false,
            SpawnGrass = spawnGrass,
            CustomHalfExtents = size * 0.5f,
        };
        var mi = MakeBoxMesh(name + "Mesh", size, color);
        surf.AddChild(mi);
        AddChild(surf);
    }

    private void AddDecorBox(string name, Vector3 size, Vector3 pos, string color, GlyphMat mat)
    {
        var mi = MakeBoxMesh(name, size, color);
        mi.Position = pos;
        AddChild(mi);
        GlyphTag.Tag(mi, mat);
    }

    private void AddProp(string name, MapPropKind kind, Vector3 pos, float rotYDeg = 0f, float scale = 1f)
    {
        var prop = new MapProp
        {
            Name = name,
            Kind = kind,
            Position = pos,
            RotationDegrees = new Vector3(0f, rotYDeg, 0f),
            PropScale = scale,
        };
        AddChild(prop);
    }

    private void AddZone(string name, string zoneName, Vector3 pos, Vector3 halfExtents)
    {
        var z = new FishingZoneVolume
        {
            Name = name,
            ZoneName = zoneName,
            Position = pos,
            HalfExtents = halfExtents,
        };
        AddChild(z);
    }

    private static MeshInstance3D MakeBoxMesh(string name, Vector3 size, string hex)
    {
        var c = new Color(hex);
        return new MeshInstance3D
        {
            Name = name,
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = c,
                Roughness = 1f,
            },
        };
    }
}
