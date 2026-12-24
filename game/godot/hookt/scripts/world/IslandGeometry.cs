#nullable enable
using Godot;

namespace Hookt.World;

/// <summary>
/// Shared analytical footprint of the starter island for crisp movement, shoreline detection,
/// and water casting without physics snagging.
/// </summary>
public static class IslandGeometry
{
    public const float WaterY = -0.5f;

    // Sand box: size (14, 0.8, 12) at (0, -0.3, 0) -> x in [-7, 7], z in [-6, 6], top y = 0.10
    // Grass box: size (10, 0.5, 8) at (-1, 0.3, -1) -> x in [-6, 4], z in [-5, 3], top y = 0.55
    // Dock box: size (2, 0.2, 9) at (5, 0.15, 7.5) -> x in [4, 6], z in [3, 12], top y = 0.25

    public static bool IsOnDock(float x, float z, float margin = 0.25f) =>
        x >= 4f + margin && x <= 6f - margin && z >= 3f && z <= 12f - margin;

    public static bool IsOnSand(float x, float z, float margin = 0.35f) =>
        x >= -7f + margin && x <= 7f - margin && z >= -6f + margin && z <= 6f - margin;

    public static bool IsOnGrass(float x, float z) =>
        x >= -6f && x <= 4f && z >= -5f && z <= 3f;

    public static bool IsBlockedObstacle(float x, float z)
    {
        // Tree trunk at (-4, -3)
        if ((x + 4f) * (x + 4f) + (z + 3f) * (z + 3f) < 0.72f * 0.72f) return true;
        // Rocks at (3, -4) and (4.2, -3.2)
        if (x >= 2.0f && x <= 4.9f && z >= -4.9f && z <= -2.5f) return true;
        // Campfire at (-3, 4)
        if ((x + 3f) * (x + 3f) + (z - 4f) * (z - 4f) < 0.85f * 0.85f) return true;
        return false;
    }

    public static bool IsWalkable(float x, float z, float currentY = 99f) =>
        MapQuery.Instance != null
            ? MapQuery.Instance.IsWalkable(x, z, currentY)
            : (IsOnSand(x, z) || IsOnDock(x, z)) && !IsBlockedObstacle(x, z);

    public static bool IsOverWater(float x, float z) =>
        MapQuery.Instance != null
            ? MapQuery.Instance.IsOverWater(x, z)
            : !IsOnSand(x, z, margin: 0f) && !IsOnDock(x, z, margin: 0f);

    public static bool IsNearWater(float x, float z)
    {
        if (MapQuery.Instance != null) return MapQuery.Instance.IsNearWater(x, z);
        if (IsOnDock(x, z, margin: 0f)) return true;
        return Mathf.Abs(x) >= 4.2f || Mathf.Abs(z) >= 3.2f;
    }

    public static float GroundHeight(float x, float z, float currentY = 99f)
    {
        if (MapQuery.Instance != null) return MapQuery.Instance.SampleGroundHeight(x, z, currentY);
        if (IsOnDock(x, z, margin: 0f) && z > 5.8f) return 0.25f;
        if (IsOnGrass(x, z)) return 0.55f;
        if (IsOnDock(x, z, margin: 0f)) return 0.25f;
        return 0.10f;
    }
}
