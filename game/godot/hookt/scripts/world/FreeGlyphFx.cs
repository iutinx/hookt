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
    [Export] public int GrassCount = 3400;
    [Export] public int DewSpeckCount = 190;
    [Export] public int SparkCount = 44;
    [Export] public int RainCount = 160;
    [Export] public int SplashCount = 32;
    [Export] public int BurstGlyphCount = 260;
    [Export] public int FireflyCount = 28;
    [Export] public Vector3 FirePosition = new(-3f, 0.85f, 4f);

    private WorldLighting? _lighting;
    private IsoCamera? _iso;
    private Node3D? _player;
    private ShaderMaterial _grassMat = null!;
    private MultiMesh _grassMm = null!;
    private MultiMesh _dewMm = null!;
    private MultiMesh _sparkMm = null!, _rainMm = null!, _splashMm = null!, _burstMm = null!, _fireflyMm = null!;
    private MultiMeshInstance3D _rainNode = null!, _splashNode = null!, _fireflyNode = null!;

    public float GrassDensity { get; private set; } = 1.0f;

    public void SetGrassDensity(float density)
    {
        GrassDensity = Mathf.Clamp(density, 0f, 1f);
        if (_grassMm != null)
            _grassMm.VisibleInstanceCount = Mathf.RoundToInt(GrassCount * GrassDensity);
        if (_dewMm != null)
            _dewMm.VisibleInstanceCount = Mathf.RoundToInt(DewSpeckCount * GrassDensity);
    }

    private struct Spark { public Vector3 Pos, Vel; public float Life, Rate; }
    private struct Drop { public Vector3 Pos; public float Speed, Len; }
    private struct Splash { public Vector3 Pos; public float Life, Rate; }
    private struct Firefly { public Vector3 Anchor; public float Phase, Speed, Radius; }
    private struct BurstGlyph
    {
        public Vector3 Pos, Vel;
        public float Life, Rate, Scale;
        public float Col, Row, Billboard;
        public bool Active;
    }

    private Spark[] _sparks = [];
    private Drop[] _drops = [];
    private Splash[] _splashes = [];
    private Firefly[] _fireflies = [];
    private BurstGlyph[] _bursts = [];
    private int _burstCursor;
    private readonly Random _rng = new(42);
    private float _time;
    private float _weatherTimer = 45f;
    private bool _weatherLocked;
    private bool _grassBuilt;
    private int _physicsFrames;

    public override void _Ready()
    {
        AddToGroup("free_glyph_fx");
        ParseCliArgs();
        BuildSparks();
        BuildRain();
        BuildSplashes();
        BuildBurstGlyphs();
        BuildFireflies();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_grassBuilt)
        {
            _physicsFrames++;
            if (_physicsFrames < 2) return;
            _grassBuilt = true;
            BuildGrass();
        }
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

        Vector3 activeFire = MapQuery.Instance != null && _player != null
            ? MapQuery.Instance.NearestFire(_player.GlobalPosition)
            : FirePosition;

        if (_grassMat != null)
        {
            _grassMat.SetShaderParameter("wind_strength", WindStrength);
            _grassMat.SetShaderParameter("fire_flicker", flicker);
            _grassMat.SetShaderParameter("day_factor", day);
            _grassMat.SetShaderParameter("fire_pos", activeFire);
            if (_player != null)
                _grassMat.SetShaderParameter("player_pos", _player.GlobalPosition);
        }

        UpdateSparks(dt);
        UpdateBurstGlyphs(dt);
        UpdateFireflies(day);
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
        var quad = new QuadMesh { Size = new Vector2(0.062f, 1.0f), Material = _grassMat };
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = quad,
            InstanceCount = GrassCount,
        };

        // Velvety dark-emerald meadow palette matching the reference screenshots.
        Color[] greens =
        [
            new(26 / 255f, 68 / 255f, 40 / 255f),
            new(32 / 255f, 82 / 255f, 48 / 255f),
            new(42 / 255f, 78 / 255f, 42 / 255f),
            new(22 / 255f, 58 / 255f, 36 / 255f),
        ];

        var mq = MapQuery.Instance;
        var grassSurfaces = mq?.GrassSurfaces;
        float totalArea = 0f;
        if (grassSurfaces != null)
        {
            for (int s = 0; s < grassSurfaces.Count; s++)
                totalArea += grassSurfaces[s].Area;
        }

        var dewPositions = new System.Collections.Generic.List<Vector3>(DewSpeckCount);

        for (int i = 0; i < GrassCount; i++)
        {
            Vector3 pos = Vector3.Zero;
            float patch = 0.5f;
            bool placed = false;
            int tries = 0;
            do
            {
                if (mq != null && mq.HasTrimeshGrass)
                {
                    if (mq.TrySampleTrimeshGrassPoint(_rng, out pos))
                    {
                        pos.Y -= 0.02f;
                        patch = GrassPatchWeight(pos.X, pos.Z);
                        // Organic soft fadeout pockets reveal the underlying ASCII ground without bald holes.
                        if (_rng.NextDouble() <= Mathf.Lerp(0.18f, 1.0f, patch))
                        {
                            placed = true;
                            break;
                        }
                    }
                }
                else if (grassSurfaces != null && grassSurfaces.Count > 0 && totalArea > 0f)
                {
                    float pick = (float)_rng.NextDouble() * totalArea;
                    float acc = 0f;
                    int chosen = 0;
                    for (int s = 0; s < grassSurfaces.Count; s++)
                    {
                        acc += grassSurfaces[s].Area;
                        if (pick <= acc) { chosen = s; break; }
                    }
                    pos = grassSurfaces[chosen].RandomPointOnTop(_rng, edgeInset: 0.30f);
                    pos.Y -= 0.02f;
                    patch = GrassPatchWeight(pos.X, pos.Z);
                    bool blocked = mq != null ? mq.IsBlockedByObstacle(pos.X, pos.Z, pad: 0.35f) : IsBlockedForGrass(pos.X, pos.Z);
                    if (!blocked && _rng.NextDouble() <= Mathf.Lerp(0.18f, 1.0f, patch))
                    {
                        placed = true;
                        break;
                    }
                }
                else
                {
                    float x = -5.75f + (float)_rng.NextDouble() * 9.5f;
                    float z = -4.75f + (float)_rng.NextDouble() * 7.5f;
                    pos = new Vector3(x, 0.54f, z);
                    patch = GrassPatchWeight(pos.X, pos.Z);
                    if (!IsBlockedForGrass(x, z) && _rng.NextDouble() <= Mathf.Lerp(0.18f, 1.0f, patch))
                    {
                        placed = true;
                        break;
                    }
                }
                tries++;
            } while (tries < 14);

            if (!placed)
            {
                mm.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Zero));
                mm.SetInstanceColor(i, Colors.Transparent);
                mm.SetInstanceCustomData(i, new Color(0f, 0f, 0f, 0f));
                continue;
            }

            mm.SetInstanceTransform(i, new Transform3D(Basis.Identity, pos));
            mm.SetInstanceColor(i, greens[_rng.Next(greens.Length)]);
            float phase = (float)_rng.NextDouble();
            float len = Mathf.Lerp(0.18f, 0.44f, patch) * (0.78f + (float)_rng.NextDouble() * 0.44f);
            float lean = ((float)_rng.NextDouble() * 2f - 1f);
            float alpha = Mathf.Lerp(0.30f, 0.94f, patch);
            mm.SetInstanceCustomData(i, new Color(phase, len, lean, alpha));

            if (dewPositions.Count < DewSpeckCount && patch > 0.35f && _rng.NextDouble() < 0.08)
                dewPositions.Add(pos + new Vector3(0f, len * 0.72f, 0f));
        }

        _grassMm = mm;
        _grassMm.VisibleInstanceCount = Mathf.RoundToInt(GrassCount * GrassDensity);

        AddChild(new MultiMeshInstance3D
        {
            Name = "GrassBlades",
            Multimesh = mm,
            Layers = GlyphTag.FxLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        // Delicate pale-white/cream ASCII flower & dew specks ('o', '.') scattered over the grass carpet.
        var dewMat = MakeFxGlyphMaterial();
        _dewMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = new Vector2(0.18f, 0.24f), Material = dewMat },
            InstanceCount = DewSpeckCount,
        };
        var hidden = new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Zero);
        for (int i = 0; i < DewSpeckCount; i++)
        {
            if (i >= dewPositions.Count)
            {
                _dewMm.SetInstanceTransform(i, hidden);
                _dewMm.SetInstanceColor(i, Colors.Transparent);
                continue;
            }
            float sc = 0.65f + (float)_rng.NextDouble() * 0.50f;
            _dewMm.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.One * sc), dewPositions[i]));
            bool isCircle = i % 3 == 0;
            var tint = isCircle ? new Color(0.88f, 0.94f, 0.90f, 0.80f) : new Color(0.82f, 0.90f, 0.86f, 0.68f);
            _dewMm.SetInstanceColor(i, tint);
            // Row 2 col 11='o', Row 3 col 1='.'
            _dewMm.SetInstanceCustomData(i, new Color(isCircle ? 11f : 1f, isCircle ? 2f : 3f, 1f, 0f));
        }
        _dewMm.VisibleInstanceCount = Mathf.RoundToInt(DewSpeckCount * GrassDensity);

        AddChild(new MultiMeshInstance3D
        {
            Name = "GrassDewSpecks",
            Multimesh = _dewMm,
            Layers = GlyphTag.FxLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private static float GrassPatchWeight(float x, float z)
    {
        // Smooth two-octave organic patchiness (0..1) so grass breathes in soft clusters without bald holes.
        float w1 = Mathf.Sin(x * 0.72f + Mathf.Cos(z * 0.58f) * 1.4f) * Mathf.Cos(z * 0.68f - Mathf.Sin(x * 0.45f));
        float w2 = Mathf.Sin(x * 1.45f - z * 1.15f + 1.3f) * 0.35f;
        return Mathf.Clamp(0.54f + w1 * 0.38f + w2 * 0.22f, 0.08f, 1.0f);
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
        Vector3 fireOrigin = FirePosition;
        var fires = MapQuery.Instance?.FirePositions;
        if (fires != null && fires.Count > 0)
            fireOrigin = fires[_rng.Next(fires.Count)];

        s.Pos = fireOrigin + new Vector3(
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
            x = center.X + ((float)_rng.NextDouble() - 0.5f) * 34f;
            z = center.Z + ((float)_rng.NextDouble() - 0.5f) * 34f;
            tries++;
        } while (tries < 10 && !IslandGeometry.IsOverWater(x, z));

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

    /// <summary>
    /// Emits a realistic fine-grained ASCII water splash spray (many small arcing droplets +
    /// fine expanding water-surface ripple glyphs) at the given world position.
    /// </summary>
    public void SpawnWaterSplash(Vector3 worldPos, float intensity = 1.0f)
    {
        float waterY = MapQuery.WaterY + 0.04f;
        int drops = Mathf.Clamp(Mathf.RoundToInt(42 * intensity), 24, 64);
        // Fine spray droplets: '.' (3,1), ',' (3,2), '\'' (7,2), 'o' (2,11), '~' (3,4), '*' (7,4)
        (float col, float row)[] plumeGlyphs = [(1f, 3f), (2f, 3f), (2f, 7f), (11f, 2f), (4f, 3f), (4f, 7f)];
        (float col, float row)[] mistGlyphs = [(1f, 3f), (2f, 3f), (2f, 7f)];

        float spreadScale = Mathf.Lerp(0.80f, 1.30f, intensity * 0.65f);
        for (int i = 0; i < drops; i++)
        {
            bool isPlume = i < (drops * 3) / 5;
            float angle = (float)(_rng.NextDouble() * Math.PI * 2.0);
            float rOff = (float)_rng.NextDouble() * (isPlume ? 0.18f : 0.30f);
            float speed = isPlume
                ? (0.45f + (float)_rng.NextDouble() * 1.45f) * spreadScale
                : (1.50f + (float)_rng.NextDouble() * 1.85f) * spreadScale;
            float up = isPlume
                ? (2.5f + (float)_rng.NextDouble() * 3.1f) * spreadScale
                : (1.1f + (float)_rng.NextDouble() * 1.9f) * spreadScale;
            var g = isPlume
                ? plumeGlyphs[_rng.Next(plumeGlyphs.Length)]
                : mistGlyphs[_rng.Next(mistGlyphs.Length)];

            ref var b = ref _bursts[_burstCursor];
            _burstCursor = (_burstCursor + 1) % _bursts.Length;
            b.Active = true;
            b.Pos = new Vector3(
                worldPos.X + Mathf.Cos(angle) * rOff,
                waterY + (float)_rng.NextDouble() * 0.08f,
                worldPos.Z + Mathf.Sin(angle) * rOff);
            b.Vel = new Vector3(Mathf.Cos(angle) * speed, up, Mathf.Sin(angle) * speed);
            b.Life = 1.0f;
            b.Rate = isPlume
                ? 1.15f + (float)_rng.NextDouble() * 0.65f
                : 1.55f + (float)_rng.NextDouble() * 0.85f;
            b.Scale = isPlume
                ? (0.72f + (float)_rng.NextDouble() * 0.48f)
                : (0.55f + (float)_rng.NextDouble() * 0.35f);
            b.Col = g.col;
            b.Row = g.row;
            b.Billboard = 1f;
        }

        // Fine concentric expanding ASCII ripple ring on the water plane.
        int ripples = Mathf.Clamp(Mathf.RoundToInt(14 * intensity), 10, 20);
        for (int i = 0; i < ripples; i++)
        {
            float angle = (i / (float)ripples) * Mathf.Tau + (float)_rng.NextDouble() * 0.20f;
            float speed = (1.35f + (float)_rng.NextDouble() * 0.55f) * Mathf.Lerp(0.85f, 1.25f, intensity * 0.6f);

            ref var b = ref _bursts[_burstCursor];
            _burstCursor = (_burstCursor + 1) % _bursts.Length;
            b.Active = true;
            b.Pos = new Vector3(worldPos.X + Mathf.Cos(angle) * 0.22f, waterY, worldPos.Z + Mathf.Sin(angle) * 0.22f);
            b.Vel = new Vector3(Mathf.Cos(angle) * speed, 0f, Mathf.Sin(angle) * speed);
            b.Life = 1.0f;
            b.Rate = 1.05f + (float)_rng.NextDouble() * 0.35f;
            b.Scale = 0.78f + (float)_rng.NextDouble() * 0.32f;
            b.Col = (i % 3) switch { 0 => 4f, 1 => 3f, _ => 1f }; // '~', '-', '.'
            b.Row = 3f;
            b.Billboard = 0f;
        }
    }

    /// <summary>Spawns soft sand/earth ASCII dust puffs behind the player's footsteps.</summary>
    public void SpawnFootstepDust(Vector3 worldPos)
    {
        for (int i = 0; i < 2; i++)
        {
            ref var b = ref _bursts[_burstCursor];
            _burstCursor = (_burstCursor + 1) % BurstGlyphCount;
            float a = (float)_rng.NextDouble() * Mathf.Tau;
            float sp = 0.35f + (float)_rng.NextDouble() * 0.45f;
            b.Active = true;
            b.Pos = worldPos + new Vector3(Mathf.Cos(a) * 0.14f, 0.08f, Mathf.Sin(a) * 0.14f);
            b.Vel = new Vector3(Mathf.Cos(a) * sp, 0.65f + (float)_rng.NextDouble() * 0.45f, Mathf.Sin(a) * sp);
            b.Life = 1f;
            b.Rate = 2.2f + (float)_rng.NextDouble() * 0.7f;
            b.Scale = 0.44f + (float)_rng.NextDouble() * 0.16f;
            b.Col = 1f; // '.'
            b.Row = 4f; // sand row
            b.Billboard = 1f;
        }
    }

    private void BuildBurstGlyphs()
    {
        var mat = MakeFxGlyphMaterial();
        _burstMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = new Vector2(0.24f, 0.36f), Material = mat },
            InstanceCount = BurstGlyphCount,
        };
        _bursts = new BurstGlyph[BurstGlyphCount];
        var hidden = new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Zero);
        for (int i = 0; i < BurstGlyphCount; i++)
        {
            _burstMm.SetInstanceTransform(i, hidden);
            _burstMm.SetInstanceColor(i, new Color(1f, 1f, 1f, 0f));
        }

        AddChild(new MultiMeshInstance3D
        {
            Name = "WaterSplashBursts",
            Multimesh = _burstMm,
            Layers = GlyphTag.FxLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private void UpdateBurstGlyphs(float dt)
    {
        var flat = Basis.FromEuler(new Vector3(-Mathf.Pi * 0.5f, Mathf.DegToRad(45f), 0f));
        var hidden = new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Zero);
        float waterY = IslandGeometry.WaterY + 0.03f;

        for (int i = 0; i < BurstGlyphCount; i++)
        {
            ref var b = ref _bursts[i];
            if (!b.Active) continue;

            b.Life -= dt * b.Rate;
            if (b.Life <= 0f)
            {
                b.Active = false;
                _burstMm.SetInstanceTransform(i, hidden);
                _burstMm.SetInstanceColor(i, new Color(1f, 1f, 1f, 0f));
                continue;
            }

            if (b.Billboard > 0.5f)
            {
                b.Vel.Y -= 12.5f * dt; // realistic gravity arc with subtle horizontal air drag
                float drag = Mathf.Max(0f, 1f - 1.5f * dt);
                b.Vel.X *= drag;
                b.Vel.Z *= drag;
                b.Pos += b.Vel * dt;
                if (b.Pos.Y < waterY)
                {
                    b.Pos.Y = waterY;
                    b.Vel.X *= 0.25f;
                    b.Vel.Z *= 0.25f;
                    b.Vel.Y = 0f;
                    b.Life -= dt * 1.8f;
                }
                float s = b.Scale * (0.55f + 0.55f * b.Life);
                _burstMm.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.One * s), b.Pos));
                var col = new Color(
                    Mathf.Lerp(0.56f, 0.96f, b.Life),
                    Mathf.Lerp(0.82f, 0.99f, b.Life),
                    1.0f,
                    Mathf.Min(1f, b.Life * 1.4f));
                _burstMm.SetInstanceColor(i, col);
                float glyphCol = b.Life > 0.35f ? b.Col : 1f; // settle to '.' as droplet fades
                float glyphRow = b.Life > 0.35f ? b.Row : 3f;
                _burstMm.SetInstanceCustomData(i, new Color(glyphCol, glyphRow, 1f, 0f));
            }
            else
            {
                b.Pos += b.Vel * (dt * (0.35f + 0.65f * b.Life));
                float s = b.Scale * (0.75f + (1f - b.Life) * 0.90f);
                _burstMm.SetInstanceTransform(i, new Transform3D(flat.Scaled(Vector3.One * s), b.Pos));
                _burstMm.SetInstanceColor(i, new Color(0.72f, 0.90f, 1.0f, b.Life * 0.80f));
                float glyphCol = b.Life > 0.40f ? b.Col : 1f;
                _burstMm.SetInstanceCustomData(i, new Color(glyphCol, 3f, 0f, 0f));
            }
        }
    }

    private void BuildFireflies()
    {
        var mat = MakeFxGlyphMaterial();
        _fireflyMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = new Vector2(0.24f, 0.36f), Material = mat },
            InstanceCount = FireflyCount,
        };
        _fireflies = new Firefly[FireflyCount];
        var lampAnchors = new System.Collections.Generic.List<Vector3>();
        CollectLampAnchors(GetParent(), lampAnchors);

        for (int i = 0; i < FireflyCount; i++)
        {
            bool isMoth = i < FireflyCount / 2 && lampAnchors.Count > 0;
            if (isMoth)
            {
                var anchor = lampAnchors[i % lampAnchors.Count];
                _fireflies[i] = new Firefly
                {
                    Anchor = anchor + new Vector3(0f, 0.15f, 0f),
                    Phase = (float)_rng.NextDouble() * Mathf.Tau,
                    Speed = 2.1f + (float)_rng.NextDouble() * 1.4f,
                    Radius = 0.45f + (float)_rng.NextDouble() * 0.55f,
                };
            }
            else
            {
                float x = -14f + (float)_rng.NextDouble() * 34f;
                float z = -12f + (float)_rng.NextDouble() * 22f;
                float y = MathF.Max(0.45f, OrganicTerrainBuilder.SampleHeight(x, z)) + 0.55f + (float)_rng.NextDouble() * 1.15f;
                _fireflies[i] = new Firefly
                {
                    Anchor = new Vector3(x, y, z),
                    Phase = (float)_rng.NextDouble() * Mathf.Tau,
                    Speed = 0.55f + (float)_rng.NextDouble() * 0.65f,
                    Radius = 0.6f + (float)_rng.NextDouble() * 1.1f,
                };
            }
        }

        _fireflyNode = new MultiMeshInstance3D
        {
            Name = "NightFireflies",
            Multimesh = _fireflyMm,
            Layers = GlyphTag.FxLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_fireflyNode);
    }

    private void UpdateFireflies(float dayFactor)
    {
        float nightVis = Mathf.Clamp(1f - dayFactor * 1.6f, 0f, 1f);
        _fireflyNode.Visible = nightVis > 0.02f;
        if (!_fireflyNode.Visible) return;

        for (int i = 0; i < FireflyCount; i++)
        {
            ref var ff = ref _fireflies[i];
            bool isMoth = i < FireflyCount / 2;
            float t = _time * ff.Speed + ff.Phase;
            var pos = ff.Anchor + new Vector3(
                Mathf.Sin(t) * ff.Radius,
                Mathf.Sin(t * (isMoth ? 3.2f : 1.7f) + 0.5f) * (isMoth ? 0.22f : 0.28f),
                Mathf.Cos(t * (isMoth ? 1.15f : 0.85f)) * ff.Radius);
            float pulse = isMoth
                ? 0.65f + 0.35f * Mathf.Sin(t * 7.0f)
                : 0.30f + 0.70f * (0.5f + 0.5f * Mathf.Sin(t * 2.4f));
            float s = (isMoth ? 0.58f : 0.65f) + 0.35f * pulse;
            _fireflyMm.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.One * s), pos));
            Color col = isMoth
                ? new Color(0.98f, 0.90f, 0.72f, pulse * nightVis * 0.88f)
                : new Color(0.95f, 0.96f, 0.52f, pulse * nightVis * 0.85f);
            _fireflyMm.SetInstanceColor(i, col);
            if (isMoth)
                _fireflyMm.SetInstanceCustomData(i, new Color(Mathf.Sin(_time * 16f + ff.Phase) > 0f ? 7f : 3f, 6f, 1f, 0f));
            else
                _fireflyMm.SetInstanceCustomData(i, new Color(pulse > 0.62f ? 4f : 1f, 7f, 1f, 0f));
        }
    }

    private static void CollectLampAnchors(Node? root, System.Collections.Generic.List<Vector3> anchors)
    {
        if (root == null) return;
        foreach (Node child in root.GetChildren())
        {
            if (child is OmniLight3D omni)
                anchors.Add(omni.GlobalPosition);
            else
                CollectLampAnchors(child, anchors);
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
