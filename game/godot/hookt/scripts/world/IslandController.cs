#nullable enable
using Godot;
using Hookt.Render;

namespace Hookt.World;

/// <summary>
/// Runtime controller for any editor-authored island scene (e.g. scenes/island_main.tscn).
/// Creates MapQuery in _EnterTree() (before child GlyphSurface, MapProp, and FishingZoneVolume
/// nodes run _Ready()) and spawns runtime FX, Player, FishingController, and IsoCamera in _Ready().
/// </summary>
[GlobalClass]
public partial class IslandController : Node3D
{
    /// <summary>Optional: assign a Blender .glb or custom Godot .tscn map to load via GlyphMapRoot.</summary>
    [Export] public PackedScene? CustomMapScene;

    private MapQuery? _map;

    public override void _EnterTree()
    {
        if (Engine.IsEditorHint()) return;

        _map = new MapQuery { Name = "MapQuery" };
        AddChild(_map);
    }

    public override void _Ready()
    {
        if (Engine.IsEditorHint()) return;

        _map ??= MapQuery.Instance;
        if (_map == null)
        {
            _map = new MapQuery { Name = "MapQuery" };
            AddChild(_map);
        }

        if (GetNodeOrNull<Marker3D>("SpawnPoint") is { } spawn)
            _map.SpawnPosition = spawn.GlobalPosition;
        if (GetNodeOrNull<Marker3D>("ScenicCamera") is { } scenic)
            _map.ScenicCenter = scenic.GlobalPosition;
        if (GetNodeOrNull<MeshInstance3D>("Water") is { } water)
            GlyphTag.Tag(water, GlyphMat.Water);

        if (CustomMapScene != null)
            AddChild(new GlyphMapRoot { Name = "CustomMap", MapScene = CustomMapScene });

        // Spawn FX, Player, FishingController, and Camera after all scene surfaces have registered.
        if (GetTree().GetFirstNodeInGroup("free_glyph_fx") == null)
            AddChild(new FreeGlyphFx { Name = "FreeGlyphFx" });
        if (GetTree().GetFirstNodeInGroup("water_wave_fx") == null)
            AddChild(new WaterWaveFx { Name = "WaterWaveFx" });
        if (GetTree().GetFirstNodeInGroup("player") == null)
            AddChild(new Gameplay.PlayerController { Name = "Player" });
        if (GetTree().GetFirstNodeInGroup("fishing_controller") == null)
            AddChild(new Gameplay.FishingController { Name = "FishingController" });
        if (GetTree().GetFirstNodeInGroup("iso_camera") == null)
            AddChild(new IsoCamera
            {
                Name = "IsoCamera",
                Position = _map.SpawnPosition,
                ScenicCenter = _map.ScenicCenter,
            });
    }
}
