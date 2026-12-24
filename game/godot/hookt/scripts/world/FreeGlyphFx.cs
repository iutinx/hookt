#nullable enable
using System;
using Godot;
using Hookt.Render;

namespace Hookt.World;

/// <summary>
/// Full-resolution free-glyph FX rendered on GlyphTag.FxLayer:
///  - Swaying grass blades (MultiMesh, vertex-animated wind + campfire warm tint)
///  - Rising campfire glyph sparks ('*', '^', '\'', '.')
///  - Toggleable rain streaks + water splash ripples (R key)
/// </summary>
public partial class FreeGlyphFx : Node3D
{
    [Export] public bool RainEnabled = true;
    [Export] public float WindStrength = 1.0f;
    [Export] public int GrassCount = 1500;
    [Export] public int SparkCount = 32;
    [Export] public int RainCount = 160;
    [Export] public int SplashCount = 32;
    [Export] public Vector3 FirePosition = new(-3f, 0.85f, 4f);

    private WorldLighting? _lighting;
    private IsoCamera? _iso;
    private Node3D? _player;
    private ShaderMaterial _grassMat = null!;
    private MultiMesh _sparkMm = null!, _rainMm = null!, _splashMm = null!;
    private MultiMeshInstance3D _rainNode = null!, _splashNode = null!;

    private struct Spark { public Vector3 Pos, Vel; public float Life, Rate; }
    private struct Drop { public Vector3 Pos; public float Speed, Len; }
    private struct Splash { public Vector3 Pos; public float Life, Rate; }

    private Spark[] _sparks = [];
    private Drop[] _drops = [];
    private Splash[] _splashes = [];
    private readonly Random _rng = new(42);
    private float _time;
    private float _weatherTimer = 45f;
    private bool _weatherLocked;

    public override void _Ready()
    {
        AddToGroup("free_glyph_fx");
        ParseCliArgs();
        BuildGrass();
        BuildSparks();
        BuildRain();
        BuildSplashes();
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.R })
        {
            SetRain(!RainEnabled);
            _weatherTimer = 60f;
        }
    }

    public void SetRain(bool enabled)
    {
        RainEnabled = enabled;
        _rainNode.Visible = RainEnabled;
        _splashNode.Visible = RainEnabled;
    }

    public override void _Process(double delta)
    {
        float dt = Mathf.Min(0.05f, (float)delta);
        _time += dt;
        _lighting ??= GetTree().GetFirstNodeInGroup("world_lighting") as WorldLighting;
        _iso ??= GetTree().GetFirstNodeInGroup("iso_camera") as IsoCamera;
        _player ??= GetTree().GetFirstNodeInGroup("player") as Node3D;

        float flicker = _lighting?.CurrentFireFlicker ?? 1f;
        float day = _lighting?.DayFactor ?? 0f;

        _grassMat.SetShaderParameter("wind_strength", WindStrength);
        _grassMat.SetShaderParameter("fire_flicker", flicker);
        _grassMat.SetShaderParameter("day_factor", day);
        _grassMat.SetShaderParameter("fire_pos", FirePosition);
        if (_player != null)
            _grassMat.SetShaderParameter("player_pos", _player.GlobalPosition);

        UpdateSparks(dt);
        if (!_weatherLocked && GameSession.Instance != null)
        {
            _weatherTimer -= dt;
            if (_weatherTimer <= 0f)
            {
                _weatherTimer = 40f + (float)_rng.NextDouble() * 35f;
                var picked = Core.Rng.WeightedPicker.Pick(
                    GameSession.Instance.CurrentRegion.Weather,
                    w => w.Weight,
                    GameSession.Instance.Rng);
                SetRain(picked.Weather == Core.Stats.Weather.Rain);
            }
        }
        if (RainEnabled)
        {
            UpdateRain(dt);
            UpdateSplashes(dt);
        }
    }

    private void BuildGrass()
    {
        _grassMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://render/shaders/grass_blade.gdshader") };
        var quad = new QuadMesh { Size = new Vector2(0.055f, 1.0f), Material = _grassMat };
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = quad,
            InstanceCount = GrassCount,
        };

        Color[] greens =
        [
            new(38 / 255f, 118 / 255f, 78 / 255f),
            new(32 / 255f, 140 / 255f, 88 / 255f),
            new(64 / 255f, 128 / 255f, 68 / 255f),
        ];

        // Grass plateau is Box("Grass", size 10x0.5x8 at (-1, 0.3, -1)) => top at y=0.55, x in [-6,4], z in [-5,3].
        for (int i = 0; i < GrassCount; i++)
        {
            float x, z;
            int tries = 0;
            do
            {
                x = -5.75f + (float)_rng.NextDouble() * 9.5f;
                z = -4.75f + (float)_rng.NextDouble() * 7.5f;
                tries++;
            } while (tries < 6 && IsBlockedForGrass(x, z));

            mm.SetInstanceTransform(i, new Transform3D(Basis.Identity, new Vector3(x, 0.54f, z)));
            mm.SetInstanceColor(i, greens[_rng.Next(greens.Length)]);
            float phase = (float)_rng.NextDouble();
            float len = 0.28f + (float)_rng.NextDouble() * 0.42f;
            mm.SetInstanceCustomData(i, new Color(phase, len, 0f, 0f));
        }

        AddChild(new MultiMeshInstance3D
        {
            Name = "GrassBlades",
            Multimesh = mm,
            Layers = GlyphTag.FxLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private static bool IsBlockedForGrass(float x, float z)
    {
        // Skip tree trunk (-4, -3) and stone rocks (3..4.5, -4..-3).
        if ((x + 4f) * (x + 4f) + (z + 3f) * (z + 3f) < 0.7f) return true;
        if (x > 2.0f && z < -2.6f) return true;
        return false;
    }

    private void BuildSparks()
    {
        var mat = MakeFxGlyphMaterial();
        _sparkMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = new Vector2(0.42f, 0.84f), Material = mat },
            InstanceCount = SparkCount,
        };
        _sparks = new Spark[SparkCount];
        for (int i = 0; i < SparkCount; i++)
            ResetSpark(ref _sparks[i], prewarm: true);

        AddChild(new MultiMeshInstance3D
        {
            Name = "FireSparks",
            Multimesh = _sparkMm,
            Layers = GlyphTag.FxLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private void ResetSpark(ref Spark s, bool prewarm = false)
    {
        s.Pos = FirePosition + new Vector3(
            ((float)_rng.NextDouble() - 0.5f) * 0.65f,
            (float)_rng.NextDouble() * (prewarm ? 2.4f : 0.2f),
            ((float)_rng.NextDouble() - 0.5f) * 0.65f);
        s.Vel = new Vector3(
            ((float)_rng.NextDouble() - 0.5f) * 0.45f,
            1.1f + (float)_rng.NextDouble() * 1.4f,
            ((float)_rng.NextDouble() - 0.5f) * 0.45f);
        s.Life = prewarm ? (float)_rng.NextDouble() : 1.0f;
        s.Rate = 0.55f + (float)_rng.NextDouble() * 0.55f;
    }

    private void UpdateSparks(float dt)
    {
        // Fire ramp (row 7): " .'^*#@" -> col 4='*', col 3='^', col 2='\'', col 1='.'
        for (int i = 0; i < SparkCount; i++)
        {
            ref var s = ref _sparks[i];
            s.Life -= dt * s.Rate;
            if (s.Life <= 0f) ResetSpark(ref s);

            s.Pos += s.Vel * dt;
            s.Pos.X += Mathf.Sin(_time * 5.5f + s.Pos.Y * 2.5f + i) * 0.35f * dt * WindStrength;

            float col = s.Life > 0.72f ? 4f : s.Life > 0.45f ? 3f : s.Life > 0.22f ? 2f : 1f;
            float scale = 0.65f + 0.45f * s.Life;
            _sparkMm.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.One * scale), s.Pos));
            _sparkMm.SetInstanceColor(i, new Color(1.0f, 0.28f + s.Life * 0.65f, s.Life * 0.22f, Mathf.Min(1f, s.Life * 1.4f)));
            _sparkMm.SetInstanceCustomData(i, new Color(col, 7f, 1f, 0f));
        }
    }

    private void BuildRain()
    {
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.72f, 0.82f, 0.98f, 0.48f),
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Disabled,
        };
        _rainMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new QuadMesh { Size = new Vector2(0.042f, 1.0f), Material = mat },
            InstanceCount = RainCount,
        };
        _drops = new Drop[RainCount];
        for (int i = 0; i < RainCount; i++)
        {
            _drops[i] = new Drop
            {
                Pos = new Vector3(((float)_rng.NextDouble() - 0.5f) * 34f, (float)_rng.NextDouble() * 14f, ((float)_rng.NextDouble() - 0.5f) * 34f),
                Speed = 14f + (float)_rng.NextDouble() * 8f,
                Len = 0.55f + (float)_rng.NextDouble() * 0.55f,
            };
        }

        _rainNode = new MultiMeshInstance3D
        {
            Name = "RainStreaks",
            Multimesh = _rainMm,
            Layers = GlyphTag.FxLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = RainEnabled,
        };
        AddChild(_rainNode);
    }

    private void UpdateRain(float dt)
    {
        Vector3 center = _iso?.GlobalPosition ?? Vector3.Zero;
        // Tilt streaks slightly with wind and face the 45-degree isometric yaw.
        var baseRot = Basis.FromEuler(new Vector3(0f, Mathf.DegToRad(45f), Mathf.DegToRad(-12f * WindStrength)));
        Vector3 drift = new Vector3(-2.8f * WindStrength, -1f, 2.8f * WindStrength).Normalized();

        for (int i = 0; i < RainCount; i++)
        {
            ref var d = ref _drops[i];
            d.Pos += drift * (d.Speed * dt);
            if (d.Pos.Y < -0.5f)
            {
                d.Pos = new Vector3(
                    center.X + ((float)_rng.NextDouble() - 0.5f) * 36f,
                    11f + (float)_rng.NextDouble() * 4f,
                    center.Z + ((float)_rng.NextDouble() - 0.5f) * 36f);
            }
            var basis = baseRot.Scaled(new Vector3(1f, d.Len, 1f));
            _rainMm.SetInstanceTransform(i, new Transform3D(basis, d.Pos));
        }
    }

    private void BuildSplashes()
    {
        var mat = MakeFxGlyphMaterial();
        _splashMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = new Vector2(0.42f, 0.42f), Material = mat },
            InstanceCount = SplashCount,
        };
        _splashes = new Splash[SplashCount];
        for (int i = 0; i < SplashCount; i++)
            ResetSplash(ref _splashes[i], prewarm: true);

        _splashNode = new MultiMeshInstance3D
        {
            Name = "WaterSplashes",
            Multimesh = _splashMm,
            Layers = GlyphTag.FxLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = RainEnabled,
        };
        AddChild(_splashNode);
    }

    private void ResetSplash(ref Splash sp, bool prewarm = false)
    {
        Vector3 center = _iso?.GlobalPosition ?? Vector3.Zero;
        float x, z;
        int tries = 0;
        do
        {
            x = center.X + ((float)_rng.NextDouble() - 0.5f) * 30f;
            z = center.Z + ((float)_rng.NextDouble() - 0.5f) * 30f;
            tries++;
        } while (tries < 8 && MathF.Abs(x) < 7.5f && MathF.Abs(z) < 6.5f); // stay over water

        sp.Pos = new Vector3(x, -0.46f, z);
        sp.Life = prewarm ? (float)_rng.NextDouble() : 1.0f;
        sp.Rate = 1.4f + (float)_rng.NextDouble() * 1.1f;
    }

    private void UpdateSplashes(float dt)
    {
        // Flat on the water plane (rotated -90 deg around X).
        // Row 3 (water): col 1='.', col 4='~'; Row 2 (foliage): col 11='o'
        var flat = Basis.FromEuler(new Vector3(-Mathf.Pi * 0.5f, Mathf.DegToRad(45f), 0f));
        for (int i = 0; i < SplashCount; i++)
        {
            ref var sp = ref _splashes[i];
            sp.Life -= dt * sp.Rate;
            if (sp.Life <= 0f) ResetSplash(ref sp);

            float expand = 0.6f + (1f - sp.Life) * 1.1f;
            float col = sp.Life > 0.65f ? 1f : sp.Life > 0.30f ? 11f : 4f;
            float row = sp.Life > 0.65f ? 3f : sp.Life > 0.30f ? 2f : 3f;
            _splashMm.SetInstanceTransform(i, new Transform3D(flat.Scaled(Vector3.One * expand), sp.Pos));
            _splashMm.SetInstanceColor(i, new Color(0.62f, 0.80f, 0.96f, sp.Life * 0.55f));
            _splashMm.SetInstanceCustomData(i, new Color(col, row, 0f, 0f));
        }
    }

    private static ShaderMaterial MakeFxGlyphMaterial()
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://render/shaders/fx_glyph.gdshader") };
        m.SetShaderParameter("atlas", GD.Load<Texture2D>("res://render/glyph_atlas.png"));
        return m;
    }

    private void ParseCliArgs()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.Equals("--rain=off", StringComparison.OrdinalIgnoreCase)) { RainEnabled = false; _weatherLocked = true; }
            else if (arg.Equals("--rain=on", StringComparison.OrdinalIgnoreCase)) { RainEnabled = true; _weatherLocked = true; }
        }
    }
}
