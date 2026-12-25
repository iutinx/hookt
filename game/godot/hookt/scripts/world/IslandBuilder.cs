#nullable enable
using Godot;
using Hookt.Render;

namespace Hookt.World;

/// <summary>
/// Builds the organic multi-zone test island (or loads a custom Blender .glb / Godot .tscn map
/// assigned to <see cref="CustomMapScene"/> via <see cref="GlyphMapRoot"/>).
/// </summary>
public partial class IslandBuilder : Node3D
{
	/// <summary>
	/// Optional: assign any Blender .glb or custom Godot .tscn map here to replace the built-in
	/// organic island automatically (see docs/MAP_BUILDING.md for naming conventions).
	/// </summary>
	[Export] public PackedScene? CustomMapScene;

	private MapQuery _map = null!;
	private WorldLighting _lighting = null!;

	public override void _Ready()
	{
		_map = new MapQuery
		{
			Name = "MapQuery",
			SpawnPosition = new Vector3(4.0f, 0.35f, 13.5f),
			ScenicCenter = new Vector3(1.5f, 0f, 4.5f),
		};
		AddChild(_map);

		_lighting = new WorldLighting { Name = "WorldLighting" };
		AddChild(_lighting);

		BuildWater();

		if (CustomMapScene != null)
		{
			var root = new GlyphMapRoot { Name = "CustomMap", MapScene = CustomMapScene };
			AddChild(root);
		}
		else
		{
			OrganicTerrainBuilder.BuildInto(this, _map);
			BuildDocksAndBridge();
			BuildProps();
			BuildFishingZones();
		}

		// Spawn FX, Player, FishingController, and Camera after MapQuery is populated.
		AddChild(new FreeGlyphFx { Name = "FreeGlyphFx" });
		AddChild(new WaterWaveFx { Name = "WaterWaveFx" });
		AddChild(new Gameplay.PlayerController { Name = "Player" });
		AddChild(new Gameplay.FishingController { Name = "FishingController" });
		AddChild(new IsoCamera
		{
			Name = "IsoCamera",
			Position = _map.SpawnPosition,
			ScenicCenter = _map.ScenicCenter,
		});
	}

	private void BuildWater()
	{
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

	private void BuildDocksAndBridge()
	{
		// Main South Pier: z in [6.5, 21.5] — anchored 2.5u solidly into the south beach (top y = 0.35).
		AddSurface("MainPier", new Vector3(3.8f, 0.24f, 15.0f), new Vector3(4.0f, 0.23f, 14.0f), "6b4a2b", GlyphMat.Wood);
		for (int i = 0; i < 6; i++)
		{
			float px = i % 2 == 0 ? 2.3f : 5.7f;
			float pz = 11.5f + (i / 2) * 4.5f;
			AddDecorBox($"PierPost{i}", new Vector3(0.32f, 1.5f, 0.32f), new Vector3(px, -0.15f, pz), "4a331e", GlyphMat.Wood);
		}

		// West Cove Jetty: x in [-16.0, -8.0] — anchored 2.5u solidly into dry land (top y = 0.35).
		AddSurface("WestJetty", new Vector3(8.0f, 0.22f, 2.4f), new Vector3(-12.0f, 0.24f, 5.5f), "684829", GlyphMat.Wood);
		AddDecorBox("WestJettyPost1", new Vector3(0.28f, 1.4f, 0.28f), new Vector3(-15.5f, -0.15f, 4.5f), "4a331e", GlyphMat.Wood);
		AddDecorBox("WestJettyPost2", new Vector3(0.28f, 1.4f, 0.28f), new Vector3(-15.5f, -0.15f, 6.5f), "4a331e", GlyphMat.Wood);

		// East Wooden Footbridge: x in [7.5, 20.5] — anchored 2+ units into both mainland and East Islet (top y = 0.35).
		AddSurface("EastBridge", new Vector3(13.0f, 0.24f, 2.8f), new Vector3(14.0f, 0.23f, 6.8f), "725030", GlyphMat.Wood);
		for (int i = 0; i < 4; i++)
		{
			float bx = i < 2 ? 12.2f : 16.6f;
			float bz = i % 2 == 0 ? 5.6f : 8.0f;
			AddDecorBox($"BridgePost{i}", new Vector3(0.30f, 1.5f, 0.30f), new Vector3(bx, -0.15f, bz), "4a331e", GlyphMat.Wood);
		}
	}

	private void BuildProps()
	{
		// Campfires (warm lights + rising ASCII sparks + nearest-fire crackle audio)
		AddPropOnGround("MainCampfire", MapPropKind.Campfire, -3.5f, 4.5f);
		AddPropOnGround("IsletCampfire", MapPropKind.Campfire, 22.8f, 8.2f, scale: 0.85f);

		// Merchant Stall near the central meadow trail
		AddPropOnGround("MerchantStall", MapPropKind.MerchantStall, 5.2f, 2.6f, rotYDeg: -15f);

		// Lantern Posts marking piers, bridge, and cliff overlook
		AddProp("PierLantern", MapPropKind.LanternPost, new Vector3(5.5f, 0.35f, 20.8f), rotYDeg: 180f);
		AddProp("CoveLantern", MapPropKind.LanternPost, new Vector3(-15.3f, 0.35f, 4.6f), rotYDeg: 180f);
		AddProp("BridgeLantern", MapPropKind.LanternPost, new Vector3(9.6f, 0.35f, 8.0f));
		AddPropOnGround("CliffLantern", MapPropKind.LanternPost, 16.0f, -11.5f, rotYDeg: -90f);

		// Trees (NW Pine Grove, Central Meadow framing, West Cove Knoll, East Islet)
		AddPropOnGround("OakMeadowW", MapPropKind.OakTree, -7.4f, -2.2f);
		AddPropOnGround("OakMeadowE", MapPropKind.OakTree, 5.6f, -3.2f, scale: 0.92f);
		AddPropOnGround("PineGrove1", MapPropKind.PineTree, -13.0f, -13.0f, scale: 1.15f);
		AddPropOnGround("PineGrove2", MapPropKind.PineTree, -8.8f, -13.8f, scale: 1.0f);
		AddPropOnGround("PineGrove3", MapPropKind.PineTree, -5.0f, -11.5f, scale: 1.08f);
		AddPropOnGround("OakGrove", MapPropKind.OakTree, -12.6f, -8.2f, scale: 0.9f);
		AddPropOnGround("PineCove", MapPropKind.PineTree, -17.5f, -2.5f, scale: 0.95f);
		AddPropOnGround("PineIslet", MapPropKind.PineTree, 21.6f, 4.8f, scale: 1.05f);

		// Boulder Clusters framing the cliff, cove spit, and north shore
		AddPropOnGround("BouldersCliffN", MapPropKind.BoulderCluster, 12.2f, -13.5f, rotYDeg: 25f);
		AddPropOnGround("BouldersCliffE", MapPropKind.BoulderCluster, 16.4f, -6.8f, rotYDeg: -40f, scale: 0.9f);
		AddPropOnGround("BouldersCoveSpit", MapPropKind.BoulderCluster, -17.6f, 12.4f, rotYDeg: 15f, scale: 0.85f);
		AddPropOnGround("BouldersNorth", MapPropKind.BoulderCluster, -0.5f, -7.2f, rotYDeg: 60f, scale: 0.85f);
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

	private void AddPropOnGround(string name, MapPropKind kind, float x, float z, float rotYDeg = 0f, float scale = 1f)
	{
		float y = OrganicTerrainBuilder.SampleHeight(x, z);
		AddProp(name, kind, new Vector3(x, y, z), rotYDeg, scale);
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
