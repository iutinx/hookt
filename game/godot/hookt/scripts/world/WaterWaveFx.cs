#nullable enable
using System;
using Godot;
using Hookt.Render;

namespace Hookt.World;

/// <summary>
/// Full-resolution free-glyph water FX on GlyphTag.FxLayer matching the reference river/water look:
///  1. Wispy, organic pale blue-white flowing foam streaks / wave veins meandering across the dark water
///     and hugging shorelines (continuous smooth curved ribbons of overlapping soft glowing glyphs).
///  2. Soft horizontal silver-white ripple shimmer patches ('-', '=', ':', '.') drifting smoothly
///     across the dark glossy water surface.
///  3. Crisp sparkling water glints ('*', '+', '.').
/// </summary>
public partial class WaterWaveFx : Node3D
{
    [Export] public int FoamStreakCount = 16;
    [Export] public int GlyphsPerStreak = 24;
    [Export] public int ShimmerClusterCount = 54;
    [Export] public int GlyphsPerShimmer = 4;
    [Export] public int GlintCount = 26;
    [Export] public float CurrentSpeed = 2.1f;

    private IsoCamera? _iso;
    private WorldLighting? _lighting;
    private FreeGlyphFx? _fx;

    private MultiMesh _streakMm = null!;
    private MultiMesh _shimmerMm = null!;
    private MultiMesh _glintMm = null!;

    private struct FoamStreak
    {
        public Vector3 Center;
        public float Life, Rate, Speed, Length, Curve, WavePhase, WaveAmp;
    }

    private struct ShimmerCluster
    {
        public Vector3 Pos;
        public float Life, Rate, Speed, Width, Phase;
    }

    private struct WaterGlint
    {
        public Vector3 Pos;
        public float Life, Rate, Scale;
    }

    private FoamStreak[] _streaks = [];
    private ShimmerCluster[] _shimmers = [];
    private WaterGlint[] _glints = [];
    private readonly Random _rng = new(707);
    private float _time;

    // Coherent diagonal flow direction across the isometric screen.
    private static readonly Vector3 FlowDir = new Vector3(-0.76f, 0f, -0.65f).Normalized();
    private static readonly Vector3 FlowPerp = new Vector3(-FlowDir.Z, 0f, FlowDir.X);

    public override void _Ready()
    {
        AddToGroup("water_wave_fx");
        Vector3 initialCenter = MapQuery.Instance?.SpawnPosition ?? Vector3.Zero;
        BuildFoamStreaks(initialCenter);
        BuildShimmers(initialCenter);
        BuildGlints(initialCenter);
    }

    public override void _Process(double delta)
    {
        float dt = Mathf.Min(0.05f, (float)delta);
        _time += dt;
        _iso ??= GetTree().GetFirstNodeInGroup("iso_camera") as IsoCamera;
        _lighting ??= GetTree().GetFirstNodeInGroup("world_lighting") as WorldLighting;
        _fx ??= GetTree().GetFirstNodeInGroup("free_glyph_fx") as FreeGlyphFx;

        float day = _lighting?.DayFactor ?? 0f;
        float wind = (_fx?.WindStrength ?? 1.0f) * ((_fx?.RainEnabled ?? false) ? 1.25f : 1.0f);
        Vector3 camCenter = _iso?.GlobalPosition ?? Vector3.Zero;

        UpdateFoamStreaks(dt, day, wind, camCenter);
        UpdateShimmers(dt, day, wind, camCenter);
        UpdateGlints(dt, day, camCenter);
    }

    private void BuildFoamStreaks(Vector3 initialCenter)
    {
        var mat = MakeFxGlyphMaterial();
        int total = FoamStreakCount * GlyphsPerStreak;
        _streakMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = new Vector2(0.46f, 0.34f), Material = mat },
            InstanceCount = total,
        };
        _streaks = new FoamStreak[FoamStreakCount];
        for (int i = 0; i < FoamStreakCount; i++)
            ResetStreak(ref _streaks[i], initialCenter, prewarm: true);

        AddChild(new MultiMeshInstance3D
        {
            Name = "AsciiFoamStreaks",
            Multimesh = _streakMm,
            Layers = GlyphTag.FxLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private void ResetStreak(ref FoamStreak s, Vector3 camCenter, bool prewarm = false)
    {
        float along = prewarm
            ? ((float)_rng.NextDouble() - 0.5f) * 40f
            : -18f - (float)_rng.NextDouble() * 10f;
        float across = ((float)_rng.NextDouble() - 0.5f) * 42f;

        s.Center = new Vector3(camCenter.X, MapQuery.WaterY + 0.06f, camCenter.Z)
            + FlowDir * along
            + FlowPerp * across;
        s.Life = prewarm ? (float)_rng.NextDouble() : 1.0f;
        s.Rate = 0.09f + (float)_rng.NextDouble() * 0.05f;
        s.Speed = CurrentSpeed * (0.80f + (float)_rng.NextDouble() * 0.35f);
        s.Length = 6.5f + (float)_rng.NextDouble() * 6.0f;
        s.Curve = ((float)_rng.NextDouble() - 0.5f) * 1.4f;
        s.WavePhase = (float)_rng.NextDouble() * Mathf.Tau;
        s.WaveAmp = 0.25f + (float)_rng.NextDouble() * 0.35f;
    }

    private void UpdateFoamStreaks(float dt, float day, float wind, Vector3 camCenter)
    {
        var hidden = new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Zero);
        // Pale glowing ice-blue-white foam veins like the reference river streaks.
        Color veinCore = new Color(0.78f, 0.90f, 1.0f).Lerp(new Color(0.96f, 0.99f, 1.0f), day);
        Color veinEdge = new Color(0.45f, 0.68f, 0.92f).Lerp(new Color(0.68f, 0.85f, 0.96f), day);

        for (int i = 0; i < FoamStreakCount; i++)
        {
            ref var s = ref _streaks[i];
            s.Life -= dt * s.Rate * wind;
            s.Center += FlowDir * (s.Speed * wind * dt);

            if (s.Life <= 0f || s.Center.DistanceSquaredTo(camCenter) > 34f * 34f)
                ResetStreak(ref s, camCenter);

            float lifeFade = Mathf.Sin(Mathf.Clamp(s.Life, 0f, 1f) * Mathf.Pi);

            for (int g = 0; g < GlyphsPerStreak; g++)
            {
                int idx = i * GlyphsPerStreak + g;
                float u = (g / (float)(GlyphsPerStreak - 1)) * 2f - 1f; // -1..+1 along meandering vein
                float taper = 1f - u * u;

                // Sinuous organic S-curve meandering along the water current.
                float meander = Mathf.Sin(u * 4.2f + _time * 1.8f + s.WavePhase) * s.WaveAmp + taper * s.Curve;
                Vector3 wp = s.Center
                    + FlowDir * (u * s.Length * 0.5f)
                    + FlowPerp * meander;
                wp.Y = MapQuery.WaterY + 0.06f + taper * 0.05f;

                if (!IslandGeometry.IsOverWater(wp.X, wp.Z))
                {
                    _streakMm.SetInstanceTransform(idx, hidden);
                    _streakMm.SetInstanceColor(idx, Colors.Transparent);
                    continue;
                }

                bool nearShore = !IslandGeometry.IsOverWater(wp.X + FlowPerp.X * 1.3f, wp.Z + FlowPerp.Z * 1.3f)
                    || !IslandGeometry.IsOverWater(wp.X - FlowPerp.X * 1.3f, wp.Z - FlowPerp.Z * 1.3f);

                float alpha = Mathf.Min(0.95f, lifeFade * (0.22f + 0.78f * taper) * (nearShore ? 0.95f : 0.72f));
                float sc = (0.62f + 0.45f * taper) * (nearShore ? 1.15f : 1.0f);
                _streakMm.SetInstanceTransform(idx, new Transform3D(Basis.FromScale(Vector3.One * sc), wp));

                Color col = veinEdge.Lerp(veinCore, Mathf.Clamp(taper * 0.85f + (nearShore ? 0.25f : 0.1f), 0f, 1f));
                col.A = alpha;
                _streakMm.SetInstanceColor(idx, col);

                // Dense '~' / '≈' / '=' in the core of the foam vein, softening to '-' / '.' at tips.
                float glyphCol = taper > 0.58f ? 5f : taper > 0.28f ? 4f : 3f;
                _streakMm.SetInstanceCustomData(idx, new Color(glyphCol, 3f, 1f, 0f));
            }
        }
    }

    private void BuildShimmers(Vector3 initialCenter)
    {
        var mat = MakeFxGlyphMaterial();
        int total = ShimmerClusterCount * GlyphsPerShimmer;
        _shimmerMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = new Vector2(0.28f, 0.34f), Material = mat },
            InstanceCount = total,
        };
        _shimmers = new ShimmerCluster[ShimmerClusterCount];
        for (int i = 0; i < ShimmerClusterCount; i++)
            ResetShimmer(ref _shimmers[i], initialCenter, prewarm: true);

        AddChild(new MultiMeshInstance3D
        {
            Name = "AsciiWaterShimmers",
            Multimesh = _shimmerMm,
            Layers = GlyphTag.FxLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private void ResetShimmer(ref ShimmerCluster sh, Vector3 camCenter, bool prewarm = false)
    {
        float x = camCenter.X, z = camCenter.Z;
        for (int tries = 0; tries < 10; tries++)
        {
            x = camCenter.X + ((float)_rng.NextDouble() - 0.5f) * 40f;
            z = camCenter.Z + ((float)_rng.NextDouble() - 0.5f) * 40f;
            if (IslandGeometry.IsOverWater(x, z)) break;
        }
        sh.Pos = new Vector3(x, MapQuery.WaterY + 0.05f, z);
        sh.Life = prewarm ? (float)_rng.NextDouble() : 1.0f;
        sh.Rate = 0.28f + (float)_rng.NextDouble() * 0.24f;
        sh.Speed = CurrentSpeed * (0.45f + (float)_rng.NextDouble() * 0.45f);
        sh.Width = 0.85f + (float)_rng.NextDouble() * 0.95f;
        sh.Phase = (float)_rng.NextDouble() * Mathf.Tau;
    }

    private void UpdateShimmers(float dt, float day, float wind, Vector3 camCenter)
    {
        var hidden = new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Zero);
        // Horizontal screen-right axis in 45-deg isometric view: (1, 0, -1).Normalized()
        Vector3 screenRight = new Vector3(1f, 0f, -1f).Normalized();
        Color silver = new Color(0.76f, 0.84f, 0.94f).Lerp(new Color(0.92f, 0.96f, 1.0f), day);

        for (int i = 0; i < ShimmerClusterCount; i++)
        {
            ref var sh = ref _shimmers[i];
            sh.Life -= dt * sh.Rate * wind;
            sh.Pos += FlowDir * (sh.Speed * wind * dt);
            if (sh.Life <= 0f || sh.Pos.DistanceSquaredTo(camCenter) > 32f * 32f)
                ResetShimmer(ref sh, camCenter);

            float env = Mathf.Sin(Mathf.Clamp(sh.Life, 0f, 1f) * Mathf.Pi);
            float flicker = 0.65f + 0.35f * Mathf.Sin(_time * 4.5f + sh.Phase);

            for (int g = 0; g < GlyphsPerShimmer; g++)
            {
                int idx = i * GlyphsPerShimmer + g;
                float u = (g / (float)(GlyphsPerShimmer - 1)) * 2f - 1f;
                float edge = 1f - u * u * 0.7f;
                Vector3 wp = sh.Pos + screenRight * (u * sh.Width * 0.5f);

                if (!IslandGeometry.IsOverWater(wp.X, wp.Z))
                {
                    _shimmerMm.SetInstanceTransform(idx, hidden);
                    _shimmerMm.SetInstanceColor(idx, Colors.Transparent);
                    continue;
                }

                float alpha = env * flicker * edge * Mathf.Lerp(0.52f, 0.70f, day);
                float sc = 0.75f + 0.30f * edge;
                _shimmerMm.SetInstanceTransform(idx, new Transform3D(Basis.FromScale(Vector3.One * sc), wp));
                _shimmerMm.SetInstanceColor(idx, new Color(silver.R, silver.G, silver.B, alpha));

                // Horizontal shimmer characters: '=', '-', '~', '.' (row 3)
                float glyphCol = (g == 1 || g == 2) ? (flicker > 0.82f ? 6f : 3f) : 1f;
                _shimmerMm.SetInstanceCustomData(idx, new Color(glyphCol, 3f, 1f, 0f));
            }
        }
    }

    private void BuildGlints(Vector3 initialCenter)
    {
        var mat = MakeFxGlyphMaterial();
        _glintMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = new Vector2(0.20f, 0.28f), Material = mat },
            InstanceCount = GlintCount,
        };
        _glints = new WaterGlint[GlintCount];
        for (int i = 0; i < GlintCount; i++)
            ResetGlint(ref _glints[i], initialCenter, prewarm: true);

        AddChild(new MultiMeshInstance3D
        {
            Name = "AsciiWaterGlints",
            Multimesh = _glintMm,
            Layers = GlyphTag.FxLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private void ResetGlint(ref WaterGlint g, Vector3 center, bool prewarm = false)
    {
        float x = center.X, z = center.Z;
        for (int tries = 0; tries < 10; tries++)
        {
            x = center.X + ((float)_rng.NextDouble() - 0.5f) * 38f;
            z = center.Z + ((float)_rng.NextDouble() - 0.5f) * 38f;
            if (IslandGeometry.IsOverWater(x, z)) break;
        }
        g.Pos = new Vector3(x, MapQuery.WaterY + 0.06f, z);
        g.Life = prewarm ? (float)_rng.NextDouble() : 1.0f;
        g.Rate = 0.85f + (float)_rng.NextDouble() * 0.95f;
        g.Scale = 0.55f + (float)_rng.NextDouble() * 0.40f;
    }

    private void UpdateGlints(float dt, float day, Vector3 center)
    {
        var hidden = new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Zero);
        Color glintCol = new Color(0.86f, 0.94f, 1.0f).Lerp(new Color(1.0f, 0.98f, 0.90f), day);

        for (int i = 0; i < GlintCount; i++)
        {
            ref var g = ref _glints[i];
            g.Life -= dt * g.Rate;
            if (g.Life <= 0f)
                ResetGlint(ref g, center);

            if (!IslandGeometry.IsOverWater(g.Pos.X, g.Pos.Z))
            {
                _glintMm.SetInstanceTransform(i, hidden);
                _glintMm.SetInstanceColor(i, Colors.Transparent);
                continue;
            }

            float twinkle = Mathf.Sin(Mathf.Clamp(g.Life, 0f, 1f) * Mathf.Pi);
            twinkle *= twinkle;
            float s = g.Scale * (0.6f + 0.5f * twinkle);
            _glintMm.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.One * s), g.Pos));
            _glintMm.SetInstanceColor(i, new Color(glintCol.R, glintCol.G, glintCol.B, twinkle * Mathf.Lerp(0.65f, 0.85f, day)));

            float col = twinkle > 0.65f ? 6f : twinkle > 0.30f ? 5f : 1f;
            _glintMm.SetInstanceCustomData(i, new Color(col, 0f, 1f, 0f));
        }
    }

    private static ShaderMaterial MakeFxGlyphMaterial()
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://render/shaders/fx_glyph.gdshader") };
        m.SetShaderParameter("atlas", GD.Load<Texture2D>("res://render/glyph_atlas.png"));
        return m;
    }
}
