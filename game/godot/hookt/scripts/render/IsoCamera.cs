#nullable enable
using Godot;

namespace Hookt.Render;

/// <summary>
/// Logical isometric camera: its position is the focus point on the ground.
/// The actual Camera3D nodes live in AsciiView, which snaps them to the glyph grid.
/// Pan with WASD / arrows. Pass "-- --autopan" on the command line for a slow automatic pan.
/// </summary>
public partial class IsoCamera : Node3D
{
    [Export] public float Pitch = -35.264f; // true isometric
    [Export] public float Yaw = 45f;
    [Export] public float Distance = 60f;
    [Export] public float PanSpeed = 10f;

    private bool _autoPan;
    private Node3D? _follow;

    public Basis ViewBasis => Basis.FromEuler(new Vector3(Mathf.DegToRad(Pitch), Mathf.DegToRad(Yaw), 0));
    public Vector3 EyePosition => GlobalPosition + ViewBasis.Z * Distance;

    public override void _Ready()
    {
        AddToGroup("iso_camera");
        _autoPan = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--autopan") >= 0;
    }

    public override void _Process(double delta)
    {
        if (!_autoPan)
        {
            _follow ??= GetTree().GetFirstNodeInGroup("player") as Node3D;
            if (_follow != null)
            {
                var target = new Vector3(_follow.GlobalPosition.X, 0f, _follow.GlobalPosition.Z);
                GlobalPosition = GlobalPosition.Lerp(target, Mathf.Min(1f, (float)delta * 7f));
                return;
            }
        }

        var input = Vector2.Zero;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) input.Y -= 1;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) input.Y += 1;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) input.X -= 1;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) input.X += 1;
        if (_autoPan) input = new Vector2(1, 0.35f);

        if (input != Vector2.Zero)
        {
            // Screen-relative panning: rotate input by camera yaw.
            var dir = new Vector3(input.X, 0, input.Y).Rotated(Vector3.Up, Mathf.DegToRad(Yaw));
            float speed = _autoPan ? PanSpeed * 0.15f : PanSpeed;
            GlobalPosition += dir.Normalized() * speed * (float)delta;
        }
    }
}
