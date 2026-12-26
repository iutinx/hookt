#nullable enable
using Godot;
using Hookt.Render;
using Hookt.World;

namespace Hookt.Gameplay;

/// <summary>
/// Point-and-click drivable open-sea Rowboat controller (attach to rowboat.tscn).
///  - Click the moored Rowboat (or press [E] nearby) to board.
///  - Click or hold Left/Right Mouse Button anywhere on the ocean to row smoothly toward the cursor,
///    complete with nautical inertia, wave bobbing, roll tilt, frothy ASCII wake spray, and oar audio.
///  - Click any island beach/pier (or press [E] near shore) to sail up and disembark onto dry land!
/// </summary>
[GlobalClass]
public partial class BoatController : Node3D
{
    [Export] public float MaxSpeed = 9.8f;
    [Export] public float Acceleration = 11.5f;
    [Export] public float WaterDrag = 2.8f;
    [Export] public float HullRadius = 0.85f;
    [Export] public float InteractRadius = 4.4f;
    [Export] public float DisembarkRadius = 4.8f;

    public bool IsPlayerAboard { get; private set; }
    public bool IsPlayerInRange { get; private set; }
    public bool CanDisembarkNow { get; private set; }
    public Vector3 Velocity { get; private set; }
    public Vector3 SeatWorldPos => GlobalTransform * new Vector3(0f, 0.50f, -0.15f);

    private Vector3? _sailTarget;
    private bool _disembarkOnArrival;
    private Vector3 _landingSpot;
    private float _bobTime;
    private float _wakeCooldown;
    private float _oarSoundCooldown;
    private float _yaw;
    private float _rollTilt;
    private bool _pointerSteerHeld;
    private float _shoreBumpTimer;

    private MultiMeshInstance3D _waypointMarker = null!;
    private MultiMesh _waypointMm = null!;
    private PlayerController? _player;
    private AsciiView? _view;
    private FreeGlyphFx? _fx;
    private UI.MenuOverlay? _menu;
    private UI.QuestBookOverlay? _quests;
    private UI.DialogueOverlay? _dialogue;
    private UI.TitlePauseOverlay? _titlePause;

    public override void _Ready()
    {
        if (Engine.IsEditorHint()) return;
        AddToGroup("boats");
        _yaw = Rotation.Y;

        TagMeshes(this);
        var lighting = GetTree().GetFirstNodeInGroup("world_lighting") as WorldLighting;
        if (lighting != null) RegisterLights(this, lighting);
        BuildWaypointVisual();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (Engine.IsEditorHint() || !IsPlayerAboard) return;
        if (IsUiBlocking()) return;

        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right } mb)
        {
            if (mb.Pressed)
            {
                _pointerSteerHeld = true;
                UpdateSailTargetFromScreen(mb.Position);
                GetViewport().SetInputAsHandled();
            }
            else
            {
                _pointerSteerHeld = false;
            }
        }
        else if (e is InputEventMouseMotion mm && _pointerSteerHeld)
        {
            UpdateSailTargetFromScreen(mm.Position);
        }
    }

    public override void _Process(double delta)
    {
        if (Engine.IsEditorHint()) return;
        float dt = Mathf.Min(0.05f, (float)delta);
        _bobTime += dt;

        _player ??= GetTree().GetFirstNodeInGroup("player") as PlayerController;
        _view ??= GetTree().GetFirstNodeInGroup("ascii_view") as AsciiView;
        _fx ??= GetTree().GetFirstNodeInGroup("free_glyph_fx") as FreeGlyphFx;
        _menu ??= GetTree().GetFirstNodeInGroup("menu_overlay") as UI.MenuOverlay;
        _quests ??= GetTree().GetFirstNodeInGroup("quest_book_overlay") as UI.QuestBookOverlay;
        _dialogue ??= GetTree().GetFirstNodeInGroup("dialogue_overlay") as UI.DialogueOverlay;
        _titlePause ??= GetTree().GetFirstNodeInGroup("title_pause_overlay") as UI.TitlePauseOverlay;

        if (!IsPlayerAboard)
        {
            if (_player != null)
                IsPlayerInRange = GlobalPosition.DistanceTo(_player.GlobalPosition) <= InteractRadius;

            Velocity = Velocity.Lerp(Vector3.Zero, Mathf.Min(1f, dt * WaterDrag * 1.4f));
            ApplyHorizontalMove(dt);
            ApplyWaveBob(dt, steerBank: 0f);
            CanDisembarkNow = false;
            _waypointMarker.Visible = false;
            return;
        }

        IsPlayerInRange = false;
        if (IsUiBlocking())
        {
            _pointerSteerHeld = false;
        }
        else if (_pointerSteerHeld)
        {
            UpdateSailTargetFromScreen(GetViewport().GetMousePosition());
        }

        // Check whether close enough to any island shore/pier to disembark.
        CanDisembarkNow = MapQuery.Instance != null
            && MapQuery.Instance.TryFindNearestLanding(GlobalPosition, DisembarkRadius, out _landingSpot);

        float steerBank = 0f;
        if (_sailTarget is { } target)
        {
            Vector3 toTarget = new(target.X - GlobalPosition.X, 0f, target.Z - GlobalPosition.Z);
            float dist = toTarget.Length();

            // If the player clicked dry land/pier and we reached shore (or bumped the beach), automatically disembark!
            if (_disembarkOnArrival && CanDisembarkNow && (dist <= DisembarkRadius + 1.8f || _shoreBumpTimer >= 0.14f) && _player != null)
            {
                _sailTarget = null;
                _disembarkOnArrival = false;
                _pointerSteerHeld = false;
                _shoreBumpTimer = 0f;
                _player.DisembarkFromBoat();
                _waypointMarker.Visible = false;
                return;
            }

            if (dist < 0.85f)
            {
                _sailTarget = null;
                _disembarkOnArrival = false;
            }
            else
            {
                var desiredDir = toTarget / dist;
                float arriveScale = Mathf.Clamp(dist / 3.5f, 0.28f, 1.0f);
                Vector3 desiredVel = desiredDir * (MaxSpeed * arriveScale);
                Velocity = Velocity.Lerp(desiredVel, Mathf.Min(1f, dt * 3.8f));

                float targetYaw = Mathf.Atan2(desiredDir.X, desiredDir.Z);
                float yawDelta = Mathf.AngleDifference(_yaw, targetYaw);
                _yaw = Mathf.LerpAngle(_yaw, targetYaw, Mathf.Min(1f, dt * 5.2f));
                steerBank = Mathf.Clamp(yawDelta * 0.22f, -0.14f, 0.14f);
            }
        }
        else
        {
            Velocity = Velocity.Lerp(Vector3.Zero, Mathf.Min(1f, dt * WaterDrag));
            if (Velocity.LengthSquared() < 0.01f) Velocity = Vector3.Zero;
        }

        Vector3 beforeMove = GlobalPosition;
        ApplyHorizontalMove(dt);
        if (_disembarkOnArrival && CanDisembarkNow && _sailTarget != null)
        {
            float moved = new Vector2(GlobalPosition.X - beforeMove.X, GlobalPosition.Z - beforeMove.Z).Length();
            _shoreBumpTimer = moved < 0.02f ? _shoreBumpTimer + dt : 0f;
        }
        else
        {
            _shoreBumpTimer = 0f;
        }
        ApplyWaveBob(dt, steerBank);
        UpdateWaypointVisual();

        float speed = Velocity.Length();
        if (speed > 1.2f)
        {
            _wakeCooldown -= dt;
            if (_wakeCooldown <= 0f)
            {
                Vector3 stern = GlobalTransform * new Vector3(0f, 0.06f, -1.65f);
                _fx?.SpawnWaterSplash(stern, intensity: Mathf.Clamp(speed / MaxSpeed * 0.78f, 0.30f, 0.80f));
                _wakeCooldown = Mathf.Lerp(0.24f, 0.11f, speed / MaxSpeed);
            }

            _oarSoundCooldown -= dt;
            if (_oarSoundCooldown <= 0f)
            {
                AudioManager.Instance?.PlaySfx("splash", volumeDb: -10f, pitchScale: 0.78f + (speed / MaxSpeed) * 0.22f);
                _oarSoundCooldown = 0.62f;
            }
        }
    }

    public bool Board(PlayerController player)
    {
        if (IsPlayerAboard) return false;
        IsPlayerAboard = true;
        _player = player;
        _sailTarget = null;
        _disembarkOnArrival = false;
        _pointerSteerHeld = false;
        AudioManager.Instance?.PlaySfx("splash", volumeDb: -5f, pitchScale: 0.90f);
        return true;
    }

    public bool TryDisembark(out Vector3 landPos)
    {
        landPos = Vector3.Zero;
        if (!IsPlayerAboard || MapQuery.Instance == null) return false;
        if (!MapQuery.Instance.TryFindNearestLanding(GlobalPosition, DisembarkRadius, out landPos))
            return false;

        IsPlayerAboard = false;
        CanDisembarkNow = false;
        _sailTarget = null;
        _disembarkOnArrival = false;
        _pointerSteerHeld = false;
        _waypointMarker.Visible = false;
        AudioManager.Instance?.PlaySfx("splash", volumeDb: -6f, pitchScale: 1.05f);
        return true;
    }

    private void UpdateSailTargetFromScreen(Vector2 screenPos)
    {
        _view ??= GetTree().GetFirstNodeInGroup("ascii_view") as AsciiView;
        if (_view == null) return;
        if (_view.ScreenToWorld(screenPos, out Vector3 hit, out bool hitLand))
        {
            _sailTarget = new Vector3(hit.X, MapQuery.WaterY, hit.Z);
            _disembarkOnArrival = hitLand;
        }
    }

    private bool IsUiBlocking() =>
        (_menu?.IsOpen ?? false)
        || (_quests?.IsOpen ?? false)
        || (_dialogue?.IsOpen ?? false)
        || (_titlePause?.IsBlockingGameplay ?? false);

    private void ApplyHorizontalMove(float dt)
    {
        if (Velocity.LengthSquared() < 0.0001f) return;
        var mq = MapQuery.Instance;
        var p = GlobalPosition;
        float nx = p.X + Velocity.X * dt;
        float nz = p.Z + Velocity.Z * dt;

        if (mq == null || mq.IsHullClearInWater(nx, p.Z, HullRadius))
            p.X = nx;
        else
            Velocity = new Vector3(0f, 0f, Velocity.Z);

        if (mq == null || mq.IsHullClearInWater(p.X, nz, HullRadius))
            p.Z = nz;
        else
            Velocity = new Vector3(Velocity.X, 0f, 0f);

        p.X = Mathf.Clamp(p.X, -150f, 175f);
        p.Z = Mathf.Clamp(p.Z, -150f, 175f);
        GlobalPosition = new Vector3(p.X, GlobalPosition.Y, p.Z);
    }

    private void ApplyWaveBob(float dt, float steerBank)
    {
        float speedFrac = Mathf.Clamp(Velocity.Length() / Mathf.Max(1f, MaxSpeed), 0f, 1f);
        float bobY = MapQuery.WaterY + 0.03f + Mathf.Sin(_bobTime * 2.4f) * 0.045f;
        GlobalPosition = new Vector3(GlobalPosition.X, bobY, GlobalPosition.Z);

        float pitch = Mathf.Sin(_bobTime * 1.9f + 0.6f) * 0.035f - speedFrac * 0.055f;
        _rollTilt = Mathf.Lerp(_rollTilt, steerBank + Mathf.Cos(_bobTime * 2.1f) * 0.03f, Mathf.Min(1f, dt * 6f));
        Rotation = new Vector3(pitch, _yaw, _rollTilt);
    }

    private void BuildWaypointVisual()
    {
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://render/shaders/fx_glyph.gdshader") };
        mat.SetShaderParameter("atlas", GD.Load<Texture2D>("res://render/glyph_atlas.png"));
        _waypointMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = new Vector2(0.32f, 0.44f), Material = mat },
            InstanceCount = 7,
        };
        _waypointMarker = new MultiMeshInstance3D
        {
            Name = "SeaWaypoint",
            Multimesh = _waypointMm,
            Layers = GlyphTag.FxLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
            TopLevel = true,
        };
        AddChild(_waypointMarker);
    }

    private void UpdateWaypointVisual()
    {
        if (_sailTarget is not { } target)
        {
            _waypointMarker.Visible = false;
            return;
        }
        _waypointMarker.Visible = true;
        var flat = Basis.FromEuler(new Vector3(-Mathf.Pi * 0.5f, Mathf.DegToRad(45f), 0f));
        Color col = _disembarkOnArrival ? new Color("ffd166", 0.92f) : new Color("6ff2e0", 0.90f);
        float y = MapQuery.WaterY + 0.08f;

        _waypointMm.SetInstanceTransform(0, new Transform3D(flat.Scaled(Vector3.One * 1.0f), new Vector3(target.X, y, target.Z)));
        _waypointMm.SetInstanceColor(0, col);
        _waypointMm.SetInstanceCustomData(0, new Color(5f, 0f, 0f, 0f)); // '+'

        float r = 0.65f + 0.12f * Mathf.Sin(_bobTime * 5f);
        for (int i = 0; i < 6; i++)
        {
            float a = _bobTime * 1.4f + i * (Mathf.Tau / 6f);
            Vector3 pos = new(target.X + Mathf.Cos(a) * r, y, target.Z + Mathf.Sin(a) * r);
            _waypointMm.SetInstanceTransform(i + 1, new Transform3D(flat.Scaled(Vector3.One * 0.78f), pos));
            _waypointMm.SetInstanceColor(i + 1, new Color(col.R, col.G, col.B, 0.72f));
            _waypointMm.SetInstanceCustomData(i + 1, new Color(4f, 3f, 0f, 0f)); // '~'
        }
    }

    private static void TagMeshes(Node node)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is MeshInstance3D mi && mi.Name != "IdMirror")
            {
                GlyphMat mat = GlyphMat.Wood;
                if (mi.MaterialOverride is ShaderMaterial sm)
                {
                    var v = sm.GetShaderParameter("material_row");
                    if (v.VariantType == Variant.Type.Int)
                    {
                        int row = v.AsInt32();
                        if (row >= 1 && row <= 8) mat = (GlyphMat)row;
                    }
                }
                GlyphTag.Tag(mi, mat);
            }
            else
            {
                TagMeshes(child);
            }
        }
    }

    private static void RegisterLights(Node node, WorldLighting lighting)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is OmniLight3D omni)
                lighting.RegisterExistingPointLight(omni);
            else
                RegisterLights(child, lighting);
        }
    }
}
