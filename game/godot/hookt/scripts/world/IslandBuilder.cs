using Godot;

namespace Hookt;

/// <summary>
/// Phase 1, step 1: builds a blockout test island from primitives and sets up
/// a fixed isometric orthographic camera. Pan with WASD / arrows.
/// </summary>
public partial class IslandBuilder : Node3D
{
    [Export] public float CameraSize = 22f;
    [Export] public float PanSpeed = 10f;

    private Camera3D _camera = null!;
    private Node3D _cameraRig = null!;

    public override void _Ready()
    {
        BuildEnvironment();
        BuildTerrain();
        BuildCamera();
    }

    public override void _Process(double delta)
    {
        var input = Vector2.Zero;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) input.Y -= 1;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) input.Y += 1;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) input.X -= 1;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) input.X += 1;
        if (input != Vector2.Zero)
        {
            // Move relative to the 45 degree camera yaw.
            var dir = new Vector3(input.X, 0, input.Y).Rotated(Vector3.Up, Mathf.DegToRad(45));
            _cameraRig.Position += dir.Normalized() * PanSpeed * (float)delta;
        }
    }

    private void BuildEnvironment()
    {
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color("050714"),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("2a3550"),
            AmbientLightEnergy = 0.8f,
        };
        AddChild(new WorldEnvironment { Environment = env });

        var moon = new DirectionalLight3D
        {
            LightColor = new Color("9fb4e8"),
            LightEnergy = 1.1f,
            ShadowEnabled = true,
            RotationDegrees = new Vector3(-50, -30, 0),
        };
        AddChild(moon);

        // Warm "campfire" light near the shore.
        AddChild(new OmniLight3D
        {
            LightColor = new Color("ff9b4a"),
            LightEnergy = 3f,
            OmniRange = 9f,
            Position = new Vector3(-3, 1, 4),
        });
    }

    private void BuildTerrain()
    {
        // Water: large flat plane.
        AddBox("Water", new Vector3(80, 0.2f, 80), new Vector3(0, -0.6f, 0), new Color("123a5a"));
        // Island: stacked boxes for a blocky shape.
        AddBox("Sand", new Vector3(14, 0.8f, 12), new Vector3(0, -0.3f, 0), new Color("b8a273"));
        AddBox("Grass", new Vector3(10, 0.5f, 8), new Vector3(-1, 0.3f, -1), new Color("2f6b3f"));
        // Dock: planks extending into the water.
        AddBox("Dock", new Vector3(2, 0.2f, 9), new Vector3(5, 0.15f, 7.5f), new Color("6b4a2b"));
        for (int i = 0; i < 4; i++)
            AddBox($"DockPost{i}", new Vector3(0.3f, 1.2f, 0.3f),
                new Vector3(i % 2 == 0 ? 4.1f : 5.9f, -0.1f, 4.5f + (i / 2) * 6f), new Color("4a331e"));
        // Tree: trunk + foliage blobs.
        AddBox("Trunk", new Vector3(0.6f, 3f, 0.6f), new Vector3(-4, 2f, -3), new Color("5a3d24"));
        AddSphere("Foliage1", 2.0f, new Vector3(-4, 4.5f, -3), new Color("2d7a46"));
        AddSphere("Foliage2", 1.4f, new Vector3(-3.0f, 3.9f, -2.2f), new Color("3a8a50"));
        // Rock + campfire logs.
        AddBox("Rock", new Vector3(1.5f, 1.2f, 1.2f), new Vector3(3, 0.9f, -4), new Color("6a7390"));
        AddBox("Fire", new Vector3(0.8f, 0.3f, 0.8f), new Vector3(-3, 0.7f, 4), new Color("e07a30"));
    }

    private void AddBox(string name, Vector3 size, Vector3 pos, Color color)
    {
        AddChild(new MeshInstance3D
        {
            Name = name,
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = color, Roughness = 1f },
            Position = pos,
        });
    }

    private void AddSphere(string name, float radius, Vector3 pos, Color color)
    {
        AddChild(new MeshInstance3D
        {
            Name = name,
            Mesh = new SphereMesh { Radius = radius, Height = radius * 2 },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = color, Roughness = 1f },
            Position = pos,
        });
    }

    private void BuildCamera()
    {
        _cameraRig = new Node3D { Name = "CameraRig" };
        AddChild(_cameraRig);

        _camera = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal,
            Size = CameraSize,
            Near = 0.1f,
            Far = 200f,
            // Classic isometric: yaw 45, pitch ~35.264 (true iso).
            RotationDegrees = new Vector3(-35.264f, 45f, 0f),
            Position = new Vector3(40, 40, 40),
        };
        _cameraRig.AddChild(_camera);
        _camera.Current = true;
    }
}
