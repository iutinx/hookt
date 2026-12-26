#nullable enable
using Godot;
using Hookt.Render;

namespace Hookt.World;

/// <summary>
/// Attach to any MeshInstance3D, CsgCombiner3D/CsgShape3D, or parent Node3D in the Godot Editor
/// to make it an ASCII-rendered terrain surface, dock, bridge, or obstacle automatically registered
/// with MapQuery and tagged on IdLayer for ascii_grid.gdshader.
/// </summary>
[GlobalClass]
public partial class GlyphSurface : Node3D
{
    [Export] public GlyphMat Material = GlyphMat.Stone;
    [Export] public bool Walkable = true;
    [Export] public bool Obstacle = false;
    [Export] public bool CylinderObstacle = false;
    [Export] public bool SpawnGrass = false;
    [Export] public bool UseTrimesh = false;
    [Export] public Vector3 CustomHalfExtents = Vector3.Zero;

    public override void _Ready()
    {
        if (Engine.IsEditorHint()) return;
        TagRuntime(this);
        RegisterWithMapQuery();
    }

    private void TagRuntime(Node node)
    {
        if (node is CsgShape3D csg)
        {
            GlyphTag.TagCsg(csg, Material);
            return; // TagCsg clones the full CSG subtree
        }
        if (node is MeshInstance3D mi && mi.Name != "IdMirror")
            GlyphTag.Tag(mi, Material);

        foreach (Node child in node.GetChildren())
            TagRuntime(child);
    }

    private void RegisterWithMapQuery()
    {
        var mq = MapQuery.Instance;
        if (mq == null) return;

        if (RegisterCsgRoots(this, mq)) return;

        if (UseTrimesh)
        {
            RegisterTrimeshRecursive(this, mq);
            return;
        }

        Vector3 half = CustomHalfExtents;
        float topY = half.Y;
        if (half == Vector3.Zero && TryGetMeshBounds(this, out var aabb))
        {
            half = aabb.Size * 0.5f;
            topY = aabb.Position.Y + aabb.Size.Y;
        }
        if (half == Vector3.Zero) return;

        if (Walkable)
            mq.RegisterWalkable(this, half, topY, Material, SpawnGrass);
        if (Obstacle)
            mq.RegisterObstacle(this, half, CylinderObstacle);
    }

    private bool RegisterCsgRoots(Node node, MapQuery mq)
    {
        if (node is CsgShape3D csg && !csg.Name.ToString().EndsWith("_IdMirror"))
        {
            mq.RegisterCsg(csg, Walkable, Obstacle, SpawnGrass);
            return true;
        }
        bool any = false;
        foreach (Node child in node.GetChildren())
        {
            if (RegisterCsgRoots(child, mq))
                any = true;
        }
        return any;
    }

    private void RegisterTrimeshRecursive(Node node, MapQuery mq)
    {
        if (node is MeshInstance3D { Mesh: not null } mi && mi.Name != "IdMirror")
            mq.RegisterTrimesh(mi, Walkable, Obstacle, SpawnGrass);
        foreach (Node child in node.GetChildren())
            RegisterTrimeshRecursive(child, mq);
    }

    private static bool TryGetMeshBounds(Node node, out Aabb aabb)
    {
        if (node is MeshInstance3D { Mesh: not null } mi && mi.Name != "IdMirror")
        {
            aabb = mi.Mesh.GetAabb();
            return true;
        }
        foreach (Node child in node.GetChildren())
        {
            if (child is MeshInstance3D { Mesh: not null } cmi && cmi.Name != "IdMirror")
            {
                aabb = cmi.Mesh.GetAabb();
                return true;
            }
        }
        aabb = default;
        return false;
    }
}
