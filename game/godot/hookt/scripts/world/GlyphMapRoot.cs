#nullable enable
using System;
using Godot;
using Hookt.Render;

namespace Hookt.World;

/// <summary>
/// Auto-importer for Blender (.glb/.gltf) or Godot (.tscn) maps.
/// Attach to the root of any imported 3D map scene (or pass a PackedScene to ProcessMap).
/// Automatically:
///  - Tags meshes with GlyphMat from node/material naming suffixes (_sand, _grass, _stone, _cliff, _wood, _foliage, _fire)
///  - Builds exact trimesh physics colliders in MapQuery (Walkable / Obstacle / Grass raycast)
///  - Spawns Campfire, Lantern, Merchant, Trees, Boulders, SpawnPoint, and FishingZones from Blender Empties / Marker3Ds
/// </summary>
[GlobalClass]
public partial class GlyphMapRoot : Node3D
{
    [Export] public PackedScene? MapScene;

    public override void _Ready()
    {
        if (MapScene != null)
        {
            var inst = MapScene.Instantiate();
            AddChild(inst);
        }
        ProcessHierarchy(this);
    }

    public static void ProcessHierarchy(Node root)
    {
        var mq = MapQuery.Instance;
        if (mq == null) return;

        // Collect children first so spawning props doesn't mutate the iteration list.
        var nodes = new System.Collections.Generic.List<Node>();
        CollectRecursive(root, nodes);

        foreach (var node in nodes)
        {
            string name = node.Name.ToString();
            string lower = name.ToLowerInvariant();

            if (node is MeshInstance3D mi && name != "IdMirror")
            {
                if (lower.Contains("_water") || lower == "water")
                {
                    GlyphTag.Tag(mi, GlyphMat.Water);
                    continue;
                }

                var mat = InferMaterial(mi, lower);
                GlyphTag.Tag(mi, mat);

                bool decor = lower.Contains("_decor") || lower.Contains("_nocollide") || lower.Contains("_seabed");
                if (decor) continue;

                bool obstacle = lower.Contains("_obstacle") || lower.Contains("_solid") || lower.Contains("_wall");
                bool walkable = !obstacle && mat is GlyphMat.Sand or GlyphMat.Grass or GlyphMat.Stone or GlyphMat.Wood;
                bool grass = walkable && mat == GlyphMat.Grass && !lower.Contains("_nograss");

                mq.RegisterTrimesh(mi, walkable, obstacle, grass);
                continue;
            }

            if (node is Node3D n3 && node is not MeshInstance3D && node != root)
            {
                TryProcessMarker(n3, lower, mq);
            }
        }
    }

    private static void TryProcessMarker(Node3D marker, string lower, MapQuery mq)
    {
        if (lower.Contains("spawn"))
        {
            mq.SpawnPosition = marker.GlobalPosition;
            return;
        }
        if (lower.Contains("scenic"))
        {
            mq.ScenicCenter = marker.GlobalPosition;
            return;
        }
        if (lower.StartsWith("zone_") || lower.Contains("_zone_"))
        {
            int idx = lower.IndexOf("zone_", StringComparison.Ordinal);
            string zName = marker.Name.ToString()[(idx + 5)..].Trim('_').ToUpperInvariant();
            if (string.IsNullOrEmpty(zName)) zName = "COVE";
            Vector3 half = marker.Scale == Vector3.One ? new Vector3(6f, 2f, 6f) : marker.Scale.Abs() * 0.5f;
            mq.RegisterZone(marker, half, zName);
            return;
        }

        MapPropKind? propKind = lower switch
        {
            var s when s.Contains("campfire") => MapPropKind.Campfire,
            var s when s.Contains("lantern") => MapPropKind.LanternPost,
            var s when s.Contains("merchant") => MapPropKind.MerchantStall,
            var s when s.Contains("pine") => MapPropKind.PineTree,
            var s when s.Contains("oak") => MapPropKind.OakTree,
            var s when s.Contains("boulder") => MapPropKind.BoulderCluster,
            _ => null,
        };

        if (propKind is { } kind)
        {
            var prop = new MapProp
            {
                Name = $"{marker.Name}_Prop",
                Kind = kind,
                Position = marker.Position,
                Rotation = marker.Rotation,
                PropScale = marker.Scale.X,
            };
            marker.GetParent()?.AddChild(prop);
        }
    }

    private static GlyphMat InferMaterial(MeshInstance3D mi, string lowerName)
    {
        if (TryMatchKeyword(lowerName, out var mat)) return mat;
        if (mi.Mesh != null && mi.Mesh.GetSurfaceCount() > 0)
        {
            var surfMat = mi.GetActiveMaterial(0);
            if (surfMat != null && TryMatchKeyword(surfMat.ResourceName.ToLowerInvariant(), out mat))
                return mat;
        }
        return GlyphMat.Stone;
    }

    private static bool TryMatchKeyword(string s, out GlyphMat mat)
    {
        if (s.Contains("sand") || s.Contains("beach")) { mat = GlyphMat.Sand; return true; }
        if (s.Contains("grass") || s.Contains("meadow")) { mat = GlyphMat.Grass; return true; }
        if (s.Contains("wood") || s.Contains("dock") || s.Contains("pier") || s.Contains("bridge") || s.Contains("plank")) { mat = GlyphMat.Wood; return true; }
        if (s.Contains("foliage") || s.Contains("leaf") || s.Contains("leaves") || s.Contains("canopy")) { mat = GlyphMat.Foliage; return true; }
        if (s.Contains("fire") || s.Contains("ember") || s.Contains("flame")) { mat = GlyphMat.Fire; return true; }
        if (s.Contains("stone") || s.Contains("rock") || s.Contains("cliff") || s.Contains("path")) { mat = GlyphMat.Stone; return true; }
        mat = GlyphMat.Stone;
        return false;
    }

    private static void CollectRecursive(Node n, System.Collections.Generic.List<Node> list)
    {
        list.Add(n);
        foreach (Node c in n.GetChildren())
            CollectRecursive(c, list);
    }
}
