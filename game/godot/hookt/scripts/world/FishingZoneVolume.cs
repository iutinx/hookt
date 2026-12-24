#nullable enable
using Godot;

namespace Hookt.World;

/// <summary>
/// Placeable fishing zone volume (e.g., SHALLOWS, DEEP, COVE, CLIFF_DROP).
/// Resize HalfExtents in the Godot Editor to paint custom fishing areas over water.
/// </summary>
[GlobalClass]
public partial class FishingZoneVolume : Node3D
{
    [Export] public string ZoneName = "COVE";
    [Export] public Vector3 HalfExtents = new(6f, 2f, 6f);

    public override void _Ready()
    {
        MapQuery.Instance?.RegisterZone(this, HalfExtents, ZoneName);
    }
}
