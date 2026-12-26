#nullable enable
using System;
using System.Collections.Generic;
using Godot;
using Hookt.Render;

namespace Hookt.World;

/// <summary>
/// Scene-driven spatial query registry for the active island.
/// Supports BOTH:
///  1. Godot 3D Physics trimesh colliders (organic sculpted terrain, Blender .glb maps, curved slopes & cliffs)
///  2. Analytical box/cylinder surfaces (docks, bridges, modular props)
/// </summary>
public partial class MapQuery : Node3D
{
    public const float WaterY = -0.5f;
    public const uint WalkablePhysicsLayer = 1u << 0;
    public const uint ObstaclePhysicsLayer = 1u << 1;
    public const uint GrassPhysicsLayer = 1u << 2;

    public static MapQuery? Instance { get; private set; }

    public readonly struct WalkableSurface
    {
        public readonly Node3D Node;
        public readonly Vector3 HalfExtents;
        public readonly float TopLocalY;
        public readonly GlyphMat Material;
        public readonly bool SpawnGrass;

        public WalkableSurface(Node3D node, Vector3 halfExtents, float topLocalY, GlyphMat mat, bool spawnGrass)
        {
            Node = node;
            HalfExtents = halfExtents;
            TopLocalY = topLocalY;
            Material = mat;
            SpawnGrass = spawnGrass;
        }

        public float Area => HalfExtents.X * 2f * HalfExtents.Z * 2f;

        public bool ContainsXZ(float x, float z, float margin, out float topWorldY)
        {
            var xf = Node.GlobalTransform;
            var local = xf.AffineInverse() * new Vector3(x, xf.Origin.Y, z);
            float hx = Mathf.Max(0.05f, HalfExtents.X - margin);
            float hz = Mathf.Max(0.05f, HalfExtents.Z - margin);
            if (Mathf.Abs(local.X) <= hx && Mathf.Abs(local.Z) <= hz)
            {
                topWorldY = (xf * new Vector3(local.X, TopLocalY, local.Z)).Y;
                return true;
            }
            topWorldY = WaterY;
            return false;
        }

        public Vector3 RandomPointOnTop(Random rng, float edgeInset = 0.25f)
        {
            float hx = Mathf.Max(0.1f, HalfExtents.X - edgeInset);
            float hz = Mathf.Max(0.1f, HalfExtents.Z - edgeInset);
            float lx = ((float)rng.NextDouble() * 2f - 1f) * hx;
            float lz = ((float)rng.NextDouble() * 2f - 1f) * hz;
            return Node.GlobalTransform * new Vector3(lx, TopLocalY, lz);
        }
    }

    public readonly struct ObstacleVolume
    {
        public readonly Node3D Node;
        public readonly Vector3 HalfExtents;
        public readonly bool IsCylinder;

        public ObstacleVolume(Node3D node, Vector3 halfExtents, bool isCylinder)
        {
            Node = node;
            HalfExtents = halfExtents;
            IsCylinder = isCylinder;
        }

        public bool BlocksXZ(float x, float z, float pad = 0.32f)
        {
            var xf = Node.GlobalTransform;
            var local = xf.AffineInverse() * new Vector3(x, xf.Origin.Y, z);
            if (IsCylinder)
            {
                float r = Mathf.Max(HalfExtents.X, HalfExtents.Z) + pad;
                return local.X * local.X + local.Z * local.Z < r * r;
            }
            return Mathf.Abs(local.X) < HalfExtents.X + pad && Mathf.Abs(local.Z) < HalfExtents.Z + pad;
        }
    }

    public readonly struct ZoneVolume
    {
        public readonly Node3D Node;
        public readonly Vector3 HalfExtents;
        public readonly string ZoneName;

        public ZoneVolume(Node3D node, Vector3 halfExtents, string zoneName)
        {
            Node = node;
            HalfExtents = halfExtents;
            ZoneName = zoneName;
        }

        public bool ContainsXZ(float x, float z)
        {
            var xf = Node.GlobalTransform;
            var local = xf.AffineInverse() * new Vector3(x, xf.Origin.Y, z);
            return Mathf.Abs(local.X) <= HalfExtents.X && Mathf.Abs(local.Z) <= HalfExtents.Z;
        }
    }

    private readonly List<WalkableSurface> _walkables = new();
    private readonly List<WalkableSurface> _grassSurfaces = new();
    private readonly List<Aabb> _grassMeshBounds = new();
    private readonly List<ObstacleVolume> _obstacles = new();
    private readonly List<ZoneVolume> _zones = new();
    private readonly List<Vector3> _fires = new();
    private bool _hasTrimeshWalkables;
    private bool _hasTrimeshObstacles;

    public IReadOnlyList<WalkableSurface> GrassSurfaces => _grassSurfaces;
    public IReadOnlyList<Aabb> GrassMeshBounds => _grassMeshBounds;
    public IReadOnlyList<Vector3> FirePositions => _fires;
    public bool HasTrimeshGrass => _grassMeshBounds.Count > 0;
    public Vector3 SpawnPosition { get; set; } = new(4.0f, 0.28f, 13.5f);
    public Vector3 ScenicCenter { get; set; } = new(1.5f, 0f, 4.5f);

    public override void _EnterTree()
    {
        Instance = this;
        AddToGroup("map_query");
    }

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
    }

    public void RegisterWalkable(Node3D node, Vector3 halfExtents, float topLocalY, GlyphMat mat, bool spawnGrass)
    {
        var s = new WalkableSurface(node, halfExtents, topLocalY, mat, spawnGrass);
        _walkables.Add(s);
        if (spawnGrass) _grassSurfaces.Add(s);
    }

    /// <summary>
    /// Builds a Godot 3D trimesh StaticBody3D for an organic/sculpted MeshInstance3D (e.g. Blender .glb
    /// or heightfield terrain) so walking, slopes, shoreline detection, and grass raycasts conform to its exact shape.
    /// </summary>
    public void RegisterTrimesh(MeshInstance3D mi, bool walkable, bool obstacle, bool spawnGrass)
    {
        if (mi.Mesh == null) return;
        uint mask = 0;
        if (walkable) { mask |= WalkablePhysicsLayer; _hasTrimeshWalkables = true; }
        if (obstacle) { mask |= ObstaclePhysicsLayer; _hasTrimeshObstacles = true; }
        if (spawnGrass) { mask |= GrassPhysicsLayer; }
        if (mask == 0) return;

        var shape = mi.Mesh.CreateTrimeshShape();
        if (shape == null) return;

        var body = new StaticBody3D
        {
            Name = "MapCollider",
            CollisionLayer = mask,
            CollisionMask = 0,
        };
        body.AddChild(new CollisionShape3D { Shape = shape });
        mi.AddChild(body);

        if (spawnGrass)
        {
            var localAabb = mi.Mesh.GetAabb();
            var worldAabb = mi.GlobalTransform * localAabb;
            _grassMeshBounds.Add(worldAabb);
        }
    }

    /// <summary>
    /// Enables native Godot CSG trimesh collision on a CsgShape3D / CsgCombiner3D root so
    /// editor-sculpted CSG terrain (unions, subtractions, polygons, cylinders, spheres) is
    /// automatically walkable and supports grass raycasting.
    /// </summary>
    public void RegisterCsg(CsgShape3D csg, bool walkable, bool obstacle, bool spawnGrass)
    {
        uint mask = 0;
        if (walkable) { mask |= WalkablePhysicsLayer; _hasTrimeshWalkables = true; }
        if (obstacle) { mask |= ObstaclePhysicsLayer; _hasTrimeshObstacles = true; }
        if (spawnGrass) { mask |= GrassPhysicsLayer; }
        if (mask == 0) return;

        csg.UseCollision = true;
        csg.CollisionLayer = mask;
        csg.CollisionMask = 0;

        if (spawnGrass)
            AddCsgGrassBounds(csg);
    }

    private void AddCsgGrassBounds(Node root)
    {
        foreach (Node child in root.GetChildren())
        {
            if (child is CsgShape3D shape && shape.Operation == CsgShape3D.OperationEnum.Union)
            {
                Aabb local = shape switch
                {
                    CsgCylinder3D cyl => new Aabb(
                        new Vector3(-cyl.Radius, -cyl.Height * 0.5f, -cyl.Radius),
                        new Vector3(cyl.Radius * 2f, cyl.Height, cyl.Radius * 2f)),
                    CsgBox3D box => new Aabb(-box.Size * 0.5f, box.Size),
                    CsgSphere3D sph => new Aabb(
                        new Vector3(-sph.Radius, -sph.Radius, -sph.Radius),
                        new Vector3(sph.Radius * 2f, sph.Radius * 2f, sph.Radius * 2f)),
                    CsgMesh3D { Mesh: not null } cm => cm.Mesh.GetAabb(),
                    _ => shape.GetAabb(),
                };
                if (local.Size != Vector3.Zero)
                    _grassMeshBounds.Add(shape.GlobalTransform * local);
            }
            AddCsgGrassBounds(child);
        }
    }

    public void RegisterObstacle(Node3D node, Vector3 halfExtents, bool isCylinder = false)
        => _obstacles.Add(new ObstacleVolume(node, halfExtents, isCylinder));

    public void RegisterZone(Node3D node, Vector3 halfExtents, string zoneName)
        => _zones.Add(new ZoneVolume(node, halfExtents, zoneName));

    public void RegisterFire(Vector3 worldPos) => _fires.Add(worldPos);

    public bool IsBlockedByObstacle(float x, float z, float pad = 0.32f)
    {
        for (int i = 0; i < _obstacles.Count; i++)
            if (_obstacles[i].BlocksXZ(x, z, pad)) return true;

        if (_hasTrimeshObstacles && RaycastLayer(x, z, ObstaclePhysicsLayer, out _, out _))
            return true;

        return false;
    }

    public bool TrySampleGround(float x, float z, float currentY, float margin, float maxStepUp, out float topY)
    {
        bool found = false;
        float bestY = float.NegativeInfinity;

        for (int i = 0; i < _walkables.Count; i++)
        {
            if (_walkables[i].ContainsXZ(x, z, margin, out float y) && y <= currentY + maxStepUp && y > bestY)
            {
                bestY = y;
                found = true;
            }
        }

        if (_hasTrimeshWalkables && RaycastLayer(x, z, WalkablePhysicsLayer, out var hitPos, out var hitNormal))
        {
            // Must be above water, not too steep (blocks sheer cliff faces), and within step-up reach.
            if (hitPos.Y > WaterY + 0.04f && hitNormal.Y >= 0.58f && hitPos.Y <= currentY + maxStepUp && hitPos.Y > bestY)
            {
                bestY = hitPos.Y;
                found = true;
            }
        }

        topY = found ? bestY : WaterY;
        return found;
    }

    public bool IsWalkable(float x, float z, float currentY = 99f, float margin = 0.28f, float maxStepUp = 0.72f)
    {
        if (IsBlockedByObstacle(x, z)) return false;
        return TrySampleGround(x, z, currentY, margin, maxStepUp, out _);
    }

    public float SampleGroundHeight(float x, float z, float currentY = 99f, float maxStepUp = 0.72f)
    {
        if (TrySampleGround(x, z, currentY, margin: 0f, maxStepUp, out float y))
            return y;
        return 0.10f;
    }

    public bool IsOverWater(float x, float z)
    {
        for (int i = 0; i < _walkables.Count; i++)
            if (_walkables[i].ContainsXZ(x, z, margin: 0f, out _)) return false;

        if (_hasTrimeshWalkables && RaycastLayer(x, z, WalkablePhysicsLayer, out var hitPos, out _))
        {
            if (hitPos.Y > WaterY + 0.02f) return false;
        }
        return true;
    }

    /// <summary>
    /// Intersects an isometric camera ray against walkable docks/bridges, CSG terrain, and finally the water plane.
    /// Returns true if the ray hits a valid point and sets <paramref name="hitLand"/> accordingly.
    /// </summary>
    public bool RaycastWorld(Vector3 rayOrigin, Vector3 rayDir, out Vector3 worldPos, out bool hitLand)
    {
        worldPos = Vector3.Zero;
        hitLand = false;
        if (Mathf.Abs(rayDir.Y) < 0.0001f) return false;

        float bestDist = float.PositiveInfinity;

        // 1. Check analytical walkable surfaces (piers, jetties, bridges).
        for (int i = 0; i < _walkables.Count; i++)
        {
            var s = _walkables[i];
            float topWorldY = (s.Node.GlobalTransform * new Vector3(0f, s.TopLocalY, 0f)).Y;
            float t = (topWorldY - rayOrigin.Y) / rayDir.Y;
            if (t <= 0f || t >= bestDist) continue;
            var hit = rayOrigin + rayDir * t;
            if (s.ContainsXZ(hit.X, hit.Z, margin: 0f, out float exactY))
            {
                bestDist = t;
                worldPos = new Vector3(hit.X, exactY, hit.Z);
                hitLand = true;
            }
        }

        // 2. Check Godot 3D physics walkable trimesh / CSG terrain.
        if (_hasTrimeshWalkables)
        {
            var space = GetWorld3D()?.DirectSpaceState;
            if (space != null)
            {
                var query = PhysicsRayQueryParameters3D.Create(rayOrigin, rayOrigin + rayDir * 280f, WalkablePhysicsLayer);
                var hit = space.IntersectRay(query);
                if (hit.Count > 0)
                {
                    var pos = hit["position"].AsVector3();
                    float dist = rayOrigin.DistanceTo(pos);
                    if (pos.Y > WaterY + 0.02f && dist < bestDist)
                    {
                        bestDist = dist;
                        worldPos = pos;
                        hitLand = true;
                    }
                }
            }
        }

        if (hitLand) return true;

        // 3. Fallback to horizontal water plane y = WaterY.
        float tw = (WaterY - rayOrigin.Y) / rayDir.Y;
        if (tw < 0f) return false;
        worldPos = rayOrigin + rayDir * tw;
        hitLand = false;
        return true;
    }

    public bool IsNearWater(float x, float z, float radius = 3.4f)
    {
        for (int i = 0; i < 8; i++)
        {
            float a = i * (Mathf.Tau / 8f);
            if (IsOverWater(x + Mathf.Cos(a) * radius, z + Mathf.Sin(a) * radius))
                return true;
        }
        return false;
    }

    /// <summary>Returns true when a boat hull centered at (x, z) sits cleanly in open water.</summary>
    public bool IsHullClearInWater(float x, float z, float hullRadius = 0.88f)
    {
        if (!IsOverWater(x, z)) return false;
        for (int i = 0; i < 6; i++)
        {
            float a = i * (Mathf.Tau / 6f);
            if (!IsOverWater(x + Mathf.Cos(a) * hullRadius, z + Mathf.Sin(a) * hullRadius))
                return false;
        }
        return true;
    }

    /// <summary>Finds the nearest walkable pier or dry shoreline point within maxRadius for boat disembark.</summary>
    public bool TryFindNearestLanding(Vector3 from, float maxRadius, out Vector3 landPos)
    {
        landPos = Vector3.Zero;
        float[] rings = [1.4f, 2.2f, 3.0f, 3.8f, maxRadius];
        foreach (float r in rings)
        {
            if (r > maxRadius + 0.01f) continue;
            for (int i = 0; i < 16; i++)
            {
                float a = i * (Mathf.Tau / 16f);
                float tx = from.X + Mathf.Cos(a) * r;
                float tz = from.Z + Mathf.Sin(a) * r;
                if (!IsBlockedByObstacle(tx, tz) && TrySampleGround(tx, tz, 99f, margin: 0.35f, maxStepUp: 99f, out float ty) && ty > WaterY + 0.08f)
                {
                    landPos = new Vector3(tx, ty, tz);
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>
    /// Picks a random surface point on any grass-tagged trimesh via downward physics raycast.
    /// Automatically conforms to curved shorelines, hills, and slopes.
    /// </summary>
    public bool TrySampleTrimeshGrassPoint(Random rng, out Vector3 worldPos)
    {
        worldPos = Vector3.Zero;
        if (_grassMeshBounds.Count == 0) return false;

        var box = _grassMeshBounds[rng.Next(_grassMeshBounds.Count)];
        float x = box.Position.X + (float)rng.NextDouble() * box.Size.X;
        float z = box.Position.Z + (float)rng.NextDouble() * box.Size.Z;
        if (!RaycastLayer(x, z, GrassPhysicsLayer, out var hitPos, out var hitNormal))
            return false;
        if (hitPos.Y <= WaterY + 0.12f || hitNormal.Y < 0.72f)
            return false;
        if (IsBlockedByObstacle(hitPos.X, hitPos.Z, pad: 0.35f))
            return false;

        worldPos = hitPos;
        return true;
    }

    public string? GetZoneAt(float x, float z)
    {
        for (int i = 0; i < _zones.Count; i++)
            if (_zones[i].ContainsXZ(x, z)) return _zones[i].ZoneName;
        return null;
    }

    public Vector3 NearestFire(Vector3 from)
    {
        if (_fires.Count == 0) return new Vector3(-3f, 0.85f, 4f);
        Vector3 best = _fires[0];
        float bestDist = from.DistanceSquaredTo(best);
        for (int i = 1; i < _fires.Count; i++)
        {
            float d = from.DistanceSquaredTo(_fires[i]);
            if (d < bestDist)
            {
                bestDist = d;
                best = _fires[i];
            }
        }
        return best;
    }

    private bool RaycastLayer(float x, float z, uint collisionMask, out Vector3 hitPos, out Vector3 hitNormal)
    {
        hitPos = Vector3.Zero;
        hitNormal = Vector3.Up;
        var world3d = GetWorld3D();
        if (world3d == null) return false;

        var space = world3d.DirectSpaceState;
        if (space == null) return false;

        var query = PhysicsRayQueryParameters3D.Create(
            new Vector3(x, 30f, z),
            new Vector3(x, -10f, z),
            collisionMask);
        var hit = space.IntersectRay(query);
        if (hit.Count == 0) return false;

        hitPos = hit["position"].AsVector3();
        hitNormal = hit["normal"].AsVector3();
        return true;
    }
}
