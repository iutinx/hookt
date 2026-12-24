#nullable enable
using System.Collections.Generic;
using Godot;
using Hookt.Render;

namespace Hookt.World;

/// <summary>
/// Scene-driven spatial query registry for the active island.
/// Terrain blocks, docks, bridges, obstacles, campfires, and fishing zones register themselves
/// from the Godot scene tree so zero island coordinates are hardcoded in gameplay or FX scripts.
/// </summary>
public partial class MapQuery : Node
{
    public const float WaterY = -0.5f;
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

        public Vector3 RandomPointOnTop(System.Random rng, float edgeInset = 0.25f)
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
    private readonly List<ObstacleVolume> _obstacles = new();
    private readonly List<ZoneVolume> _zones = new();
    private readonly List<Vector3> _fires = new();

    public IReadOnlyList<WalkableSurface> GrassSurfaces => _grassSurfaces;
    public IReadOnlyList<Vector3> FirePositions => _fires;
    public Vector3 SpawnPosition { get; set; } = new(4.8f, 0.25f, 7.2f);
    public Vector3 ScenicCenter { get; set; } = new(0f, 0f, 2f);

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

    public void RegisterObstacle(Node3D node, Vector3 halfExtents, bool isCylinder = false)
        => _obstacles.Add(new ObstacleVolume(node, halfExtents, isCylinder));

    public void RegisterZone(Node3D node, Vector3 halfExtents, string zoneName)
        => _zones.Add(new ZoneVolume(node, halfExtents, zoneName));

    public void RegisterFire(Vector3 worldPos) => _fires.Add(worldPos);

    public bool IsBlockedByObstacle(float x, float z, float pad = 0.32f)
    {
        for (int i = 0; i < _obstacles.Count; i++)
            if (_obstacles[i].BlocksXZ(x, z, pad)) return true;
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
        return true;
    }

    public bool IsNearWater(float x, float z, float radius = 3.2f)
    {
        // 8-direction ring check works on any coastline, cove, dock, bridge, or cliff overlook.
        for (int i = 0; i < 8; i++)
        {
            float a = i * (Mathf.Tau / 8f);
            if (IsOverWater(x + Mathf.Cos(a) * radius, z + Mathf.Sin(a) * radius))
                return true;
        }
        return false;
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
}
