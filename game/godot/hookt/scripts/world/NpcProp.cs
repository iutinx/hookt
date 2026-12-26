#nullable enable
using System.Collections.Generic;
using Godot;
using Hookt.Gameplay;
using Hookt.Render;

namespace Hookt.World;

public enum NpcRole
{
    Merchant,
    OldAngler,
}

/// <summary>
/// Placeable micro-ASCII NPC (Merchant, Old Angler, etc.) rendered on CharLayer
/// with gentle idle breathing, player look-at turn, and proximity [E] Talk interaction.
/// </summary>
[GlobalClass]
public partial class NpcProp : Node3D
{
    [Export] public NpcRole Role = NpcRole.Merchant;
    [Export] public string DisplayName = "Dockside Merchant";
    [Export] public string Greeting = "Welcome to Hookt Dockside! What can I do for you?";
    [Export] public float InteractRadius = 3.6f;

    public bool IsPlayerInRange { get; private set; }

    private Node3D _visual = null!;
    private readonly List<ShaderMaterial> _mats = new();
    private Node3D? _player;
    private WorldLighting? _lighting;
    private float _time;

    public override void _Ready()
    {
        if (Engine.IsEditorHint()) return;
        AddToGroup("npcs");

        _visual = new Node3D { Name = "NpcVisual", Scale = Vector3.One * 1.15f };
        AddChild(_visual);

        _visual.AddChild(new MeshInstance3D
        {
            Name = "GroundShadow",
            Mesh = new CapsuleMesh { Radius = 0.30f, Height = 1.60f },
            Position = new Vector3(0f, 0.80f, 0f),
            Layers = GlyphTag.WorldLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly,
        });

        var shader = GD.Load<Shader>("res://render/shaders/character_ascii.gdshader");
        // Distinct palettes: Merchant wears warm crimson-amber trader robes; Old Angler wears deep weathered teal.
        int cloakStyle = Role == NpcRole.Merchant ? 2 : 0;
        string cloakHex = Role == NpcRole.Merchant ? "8e4438" : "2c4f58";
        string shawlHex = Role == NpcRole.Merchant ? "f0c47a" : "c6d6de";
        string hatHex = Role == NpcRole.Merchant ? "d8b482" : "c2c8b0";

        AddPart(shader, "Cloak", CloakedTravelerMesh.BuildCloakMesh(), cloakHex, cloakStyle, rim: 0.95f);
        AddPart(shader, "Shawl", CloakedTravelerMesh.BuildFrontShawlMesh(), shawlHex, Role == NpcRole.Merchant ? 3 : 2, rim: 0.78f);
        AddPart(shader, "Hat", CloakedTravelerMesh.BuildKasaHatMesh(), hatHex, 1, rim: 1.15f);

        MapQuery.Instance?.RegisterObstacle(this, new Vector3(0.45f, 1.4f, 0.45f), isCylinder: true);
    }

    public override void _Process(double delta)
    {
        if (Engine.IsEditorHint()) return;
        float dt = Mathf.Min(0.05f, (float)delta);
        _time += dt;

        _player ??= GetTree().GetFirstNodeInGroup("player") as Node3D;
        _lighting ??= GetTree().GetFirstNodeInGroup("world_lighting") as WorldLighting;

        if (_player != null)
        {
            float dist = GlobalPosition.DistanceTo(_player.GlobalPosition);
            IsPlayerInRange = dist <= InteractRadius;
            if (dist <= InteractRadius * 1.5f)
            {
                var toP = _player.GlobalPosition - GlobalPosition;
                toP.Y = 0f;
                if (toP.LengthSquared() > 0.01f)
                {
                    float targetYaw = Mathf.Atan2(toP.X, toP.Z) - GlobalRotation.Y;
                    _visual.Rotation = new Vector3(0f, Mathf.LerpAngle(_visual.Rotation.Y, targetYaw, Mathf.Min(1f, dt * 6f)), 0f);
                }
            }
        }

        float day = _lighting?.DayFactor ?? 0f;
        float flick = _lighting?.CurrentFireFlicker ?? 1f;
        Vector3 fire = MapQuery.Instance?.NearestFire(GlobalPosition) ?? new Vector3(-3.5f, 1.0f, 4.5f);
        for (int i = 0; i < _mats.Count; i++)
        {
            var m = _mats[i];
            m.SetShaderParameter("day_factor", day);
            m.SetShaderParameter("fire_flicker", flick);
            m.SetShaderParameter("fire_pos", fire);
            m.SetShaderParameter("breath_phase", _time * 1.9f + (Role == NpcRole.Merchant ? 0f : 1.7f));
        }
    }

    private void AddPart(Shader shader, string name, Mesh mesh, string hex, int clothStyle, float rim)
    {
        var mat = new ShaderMaterial { Shader = shader };
        mat.SetShaderParameter("base_color", new Color(hex));
        mat.SetShaderParameter("cloth_style", clothStyle);
        mat.SetShaderParameter("rim_strength", rim);
        mat.SetShaderParameter("emission_boost", 0.03f);
        mat.SetShaderParameter("procedural_deform", true);
        mat.SetShaderParameter("char_height", 1.85f);
        _mats.Add(mat);

        _visual.AddChild(new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            MaterialOverride = mat,
            Layers = GlyphTag.CharLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }
}
