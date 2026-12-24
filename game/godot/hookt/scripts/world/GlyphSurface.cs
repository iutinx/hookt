#nullable enable
using Godot;
using Hookt.Render;

namespace Hookt.World;

/// <summary>
/// Attach to any MeshInstance3D (or parent Node3D) in the Godot Editor to make it an
/// ASCII-rendered terrain surface, dock, bridge, or obstacle automatically registered with MapQuery.
/// </summary>
[GlobalClass]
public partial class GlyphSurface : Node3D
{
    [Export] public GlyphMat Material = GlyphMat.Stone;
    [Export] public bool Walkable = true;
    [Export] public bool Obstacle = false;
    [Export] public bool CylinderObstacle = false;
    [Export] public bool SpawnGrass = false;
    [Export] public Vector3 CustomHalfExtents = Vector3.Zero;

    public override void _Ready()
    {
        TagMeshesRecursive(this);
        RegisterWithMapQuery();
    }

    private void TagMeshesRecursive(Node node)
    {
        if (node is MeshInstance3D mi && mi.Name != "IdMirror")
            GlyphTag.Tag(mi, Material);
        foreach (Node child in node.GetChildren())
            TagMeshesRecursive(child);
    }

    private void RegisterWithMapQuery()
    {
        var mq = MapQuery.Instance;
        if (mq == null) return;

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

    private static bool TryGetMeshBounds(Node node, out Aabb aabb)
    {
        if (node is MeshInstance3D { Mesh: not null } mi)
        {
            aabb = mi.Mesh.GetAabb();
            return true;
        }
        foreach (Node child in node.GetChildren())
        {
            if (child is MeshInstance3D { Mesh: not null } cmi)
            {
                aabb = cmi.Mesh.GetAabb();
                return true;
            }
        }
        aabb = default;
        return false;
    }
}
