#nullable enable
using Godot;
using Hookt.Render;
using Hookt.World;

namespace Hookt.Gameplay;

/// <summary>
/// 3D blockout character rendered through the ASCII glyph pass (GlyphMat.Character).
/// Moves with WASD / arrows along the isometric ground plane, slides along island/dock edges,
/// and locks movement while casting or reeling.
/// </summary>
public partial class PlayerController : Node3D
{
    [Export] public float MoveSpeed = 5.5f;

    public bool MovementLocked { get; set; }
    public Vector3 FacingDir { get; private set; } = new(0f, 0f, 1f);
    public Vector3 RodTipWorldPos => _rodTip.GlobalPosition;

    private Node3D _visual = null!;
    private Node3D _rodTip = null!;
    private UI.MenuOverlay? _menu;
    private UI.TitlePauseOverlay? _titlePause;
    private float _walkCycle;

    public override void _Ready()
    {
        AddToGroup("player");
        var spawn = MapQuery.Instance?.SpawnPosition ?? new Vector3(4.8f, IslandGeometry.GroundHeight(4.8f, 7.2f), 7.2f);
        Position = new Vector3(spawn.X, IslandGeometry.GroundHeight(spawn.X, spawn.Z), spawn.Z);
        BuildMesh();
    }

    public void FacePoint(Vector3 worldPoint)
    {
        var d = new Vector3(worldPoint.X - GlobalPosition.X, 0f, worldPoint.Z - GlobalPosition.Z);
        if (d.LengthSquared() > 0.001f)
        {
            FacingDir = d.Normalized();
            _visual.Rotation = new Vector3(0f, Mathf.Atan2(FacingDir.X, FacingDir.Z), 0f);
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _menu ??= GetTree().GetFirstNodeInGroup("menu_overlay") as UI.MenuOverlay;
        _titlePause ??= GetTree().GetFirstNodeInGroup("title_pause_overlay") as UI.TitlePauseOverlay;
        if (MovementLocked || (_menu?.IsOpen ?? false) || (_titlePause?.IsBlockingGameplay ?? false))
        {
            _visual.Position = new Vector3(0f, Mathf.Lerp(_visual.Position.Y, 0f, dt * 12f), 0f);
            return;
        }

        var input = Vector2.Zero;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) input.Y -= 1;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) input.Y += 1;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) input.X -= 1;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) input.X += 1;

        if (input != Vector2.Zero)
        {
            var dir = new Vector3(input.X, 0f, input.Y).Rotated(Vector3.Up, Mathf.DegToRad(45f)).Normalized();
            var step = dir * MoveSpeed * dt;
            var p = Position;

            // Axis-separated slide along island, dock, bridge, and cliff edges (respecting step height).
            if (IslandGeometry.IsWalkable(p.X + step.X, p.Z, p.Y)) p.X += step.X;
            if (IslandGeometry.IsWalkable(p.X, p.Z + step.Z, p.Y)) p.Z += step.Z;
            p.Y = Mathf.Lerp(p.Y, IslandGeometry.GroundHeight(p.X, p.Z, p.Y), Mathf.Min(1f, dt * 18f));
            Position = p;

            FacingDir = dir;
            float targetYaw = Mathf.Atan2(dir.X, dir.Z);
            _visual.Rotation = new Vector3(0f, Mathf.LerpAngle(_visual.Rotation.Y, targetYaw, Mathf.Min(1f, dt * 14f)), 0f);

            _walkCycle += dt * 11f;
            _visual.Position = new Vector3(0f, Mathf.Abs(Mathf.Sin(_walkCycle)) * 0.10f, 0f);
        }
        else
        {
            _visual.Position = new Vector3(0f, Mathf.Lerp(_visual.Position.Y, 0f, Mathf.Min(1f, dt * 12f)), 0f);
        }
    }

    private void BuildMesh()
    {
        _visual = new Node3D { Name = "Visual" };
        AddChild(_visual);

        // High-contrast warm lantern-lit figure so it pops clearly in both night and day glyphs.
        AddPart("Legs", new BoxMesh { Size = new Vector3(0.42f, 0.55f, 0.34f) }, new Vector3(0f, 0.28f, 0f), "4b5d7a", 0.25f);
        AddPart("Torso", new BoxMesh { Size = new Vector3(0.58f, 0.72f, 0.42f) }, new Vector3(0f, 0.90f, 0f), "d9a05b", 0.45f);
        AddPart("Head", new SphereMesh { Radius = 0.26f, Height = 0.52f }, new Vector3(0f, 1.48f, 0f), "f2d2a9", 0.55f);
        AddPart("HatBrim", new CylinderMesh { TopRadius = 0.46f, BottomRadius = 0.48f, Height = 0.08f }, new Vector3(0f, 1.68f, 0f), "8c5838", 0.35f);
        AddPart("HatTop", new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.28f, Height = 0.26f }, new Vector3(0f, 1.82f, 0f), "7a4a2e", 0.35f);

        // Angled fishing rod held on the right side.
        var rodPivot = new Node3D { Name = "RodPivot", Position = new Vector3(0.32f, 1.02f, 0.25f), RotationDegrees = new Vector3(-42f, 0f, 0f) };
        _visual.AddChild(rodPivot);
        var rodMesh = new MeshInstance3D
        {
            Name = "Rod",
            Mesh = new BoxMesh { Size = new Vector3(0.07f, 2.2f, 0.07f) },
            Position = new Vector3(0f, 1.0f, 0f),
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color("d6b485"),
                EmissionEnabled = true,
                Emission = new Color("d6b485"),
                EmissionEnergyMultiplier = 0.4f,
            },
        };
        rodPivot.AddChild(rodMesh);
        GlyphTag.Tag(rodMesh, GlyphMat.Character);

        _rodTip = new Node3D { Name = "RodTip", Position = new Vector3(0f, 2.1f, 0f) };
        rodPivot.AddChild(_rodTip);
    }

    private void AddPart(string name, Mesh mesh, Vector3 pos, string hex, float emission)
    {
        var c = new Color(hex);
        var mi = new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            Position = pos,
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = c,
                Roughness = 0.9f,
                EmissionEnabled = true,
                Emission = c,
                EmissionEnergyMultiplier = emission,
            },
        };
        _visual.AddChild(mi);
        GlyphTag.Tag(mi, GlyphMat.Character);
    }
}
