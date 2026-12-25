#nullable enable
using System;
using Godot;
using Hookt.Render;

namespace Hookt.World;

/// <summary>
/// Full-resolution free-glyph ASCII rolling wave system on GlyphTag.FxLayer:
///  - Sweeping, continuous white-ish ASCII wave fronts (long undulating multi-row crests of
///    '≈', '~', '=', '-', '.') that roll steadily across the ocean toward the island.
///  - As each rolling wave front approaches a beach, pier, or cliff, it crests brighter into
///    white breaking surf and washes out cleanly at the waterline (never overlapping dry land).
///  - Subtle twinkling sun/moon water glints on open water.
/// </summary>
public partial class WaterWaveFx : Node3D
{
    [Export] public int WaveFrontCount = 26;
    [Export] public int GlyphsPerFront = 26; // 18 crest glyphs + 8 trailing wake glyphs
    [Export] public int GlintCount = 24;
    [Export] public float WaveSpeed = 2.8f;

    private IsoCamera? _iso;
    private WorldLighting? _lighting;
    private FreeGlyphFx? _fx;

    private MultiMesh _waveMm = null!;
    private MultiMesh _glintMm = null!;

    private struct WaveFront
    {
        public Vector3 Center;
        public float Life, Rate, Speed, Length, Curve, WobblePhase, WobbleFreq;
    }

    private struct WaterGlint
    {
        public Vector3 Pos;
        public float Life, Rate, Scale;
    }

    private WaveFront[] _fronts = [];
    private WaterGlint[] _glints = [];
    private readonly Random _rng = new(707);
    private float _time;

    // Swells roll steadily NW across the isometric view so wave motion reads clearly on screen.
    private static readonly Vector3 TravelDir = new Vector3(-0.76f, 0f, -0.65f).Normalized();
    private static readonly Vector3 CrestDir = new Vector3(-TravelDir.Z, 0f, TravelDir.X);

    public override void _Ready()
    {
        AddToGroup("water_wave_fx");
        Vector3 initialCenter = MapQuery.Instance?.SpawnPosition ?? Vector3.Zero;
        BuildWaveFronts(initialCenter);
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

        UpdateWaveFronts(dt, day, wind, camCenter);
        UpdateGlints(dt, day, camCenter);
    }

    private void BuildWaveFronts(Vector3 initialCenter)
    {
        var mat = MakeFxGlyphMaterial();
        int total = WaveFrontCount * GlyphsPerFront;
        _waveMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = new Vector2(0.42f, 0.58f), Material = mat },
            InstanceCount = total,
        };
        _fronts = new WaveFront[WaveFrontCount];
        for (int i = 0; i < WaveFrontCount; i++)
            ResetFront(ref _fronts[i], initialCenter, prewarm: true);

        AddChild(new MultiMeshInstance3D
        {
            Name = "AsciiRollingWaves",
            Multimesh = _waveMm,
            Layers = GlyphTag.FxLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private void ResetFront(ref WaveFront f, Vector3 camCenter, bool prewarm = false)
    {
        // Distribute wave fronts evenly across the visible ocean around the camera.
        float along = prewarm
            ? ((float)_rng.NextDouble() - 0.5f) * 44f
            : -18f - (float)_rng.NextDouble() * 12f; // spawn upwind so waves roll cleanly into view
        float across = ((float)_rng.NextDouble() - 0.5f) * 46f;

        f.Center = new Vector3(camCenter.X, MapQuery.WaterY + 0.08f, camCenter.Z)
            + TravelDir * along
            + CrestDir * across;
        f.Life = prewarm ? (float)_rng.NextDouble() : 1.0f;
        f.Rate = 0.11f + (float)_rng.NextDouble() * 0.06f; // ~7-10s smooth rolling travel
        f.Speed = WaveSpeed * (0.85f + (float)_rng.NextDouble() * 0.30f);
        f.Length = 5.5f + (float)_rng.NextDouble() * 5.5f;  // tight, continuous sweeping wave lines
        f.Curve = 0.55f + (float)_rng.NextDouble() * 0.65f;
        f.WobblePhase = (float)_rng.NextDouble() * Mathf.Tau;
        f.WobbleFreq = 1.6f + (float)_rng.NextDouble() * 1.4f;
    }

    private void UpdateWaveFronts(float dt, float day, float wind, Vector3 camCenter)
    {
        var hidden = new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Zero);

        // Bright white-ish seafoam crest + pale ice-white trailing wake so waves stand out clearly on dark water.
        Color crestWhite = new Color(0.90f, 0.96f, 1.0f).Lerp(new Color(1.0f, 1.0f, 1.0f), day);
        Color wakeFoam = new Color(0.68f, 0.86f, 0.98f).Lerp(new Color(0.84f, 0.94f, 1.0f), day);

        const int crestCount = 18;
        int wakeCount = GlyphsPerFront - crestCount;

        for (int i = 0; i < WaveFrontCount; i++)
        {
            ref var f = ref _fronts[i];
            f.Life -= dt * f.Rate * wind;
            f.Center += TravelDir * (f.Speed * wind * dt);

            if (f.Life <= 0f || f.Center.DistanceSquaredTo(camCenter) > 34f * 34f)
                ResetFront(ref f, camCenter);

            // Smooth fade-in at birth and fade-out at end of roll.
            float lifeFade = Mathf.Sin(Mathf.Clamp(f.Life, 0f, 1f) * Mathf.Pi);
            float swellPulse = 0.78f + 0.22f * Mathf.Sin(_time * 2.4f + f.WobblePhase);

            // --- Row 1: Primary white-ish rolling crest line (billboarded for crisp ASCII legibility) ---
            for (int g = 0; g < crestCount; g++)
            {
                int idx = i * GlyphsPerFront + g;
                float u = (g / (float)(crestCount - 1)) * 2f - 1f; // -1..+1 along the wave line
                float edge = 1f - u * u;                           // tapers cleanly at both ends

                float bow = edge * f.Curve;
                float undulate = Mathf.Sin(u * f.WobbleFreq * 3.14f + _time * 2.6f + f.WobblePhase) * 0.22f;
                Vector3 wp = f.Center
                    + CrestDir * (u * f.Length * 0.5f)
                    + TravelDir * (bow + undulate);
                wp.Y = MapQuery.WaterY + 0.08f + edge * swellPulse * 0.22f;

                if (!IslandGeometry.IsOverWater(wp.X, wp.Z))
                {
                    _waveMm.SetInstanceTransform(idx, hidden);
                    _waveMm.SetInstanceColor(idx, Colors.Transparent);
                    continue;
                }

                // Brighten into frothy white surf right as the rolling wave approaches dry land!
                Vector3 ahead = wp + TravelDir * 1.25f;
                bool breakingOnShore = !IslandGeometry.IsOverWater(ahead.X, ahead.Z);
                float breakBoost = breakingOnShore ? 1.25f : 1.0f;

                float alpha = Mathf.Min(0.96f, lifeFade * (0.30f + 0.70f * edge) * Mathf.Lerp(0.84f, 0.96f, day) * breakBoost);
                float scale = (0.78f + 0.38f * edge) * (breakingOnShore ? 1.15f : 1.0f);
                _waveMm.SetInstanceTransform(idx, new Transform3D(Basis.FromScale(Vector3.One * scale), wp));

                Color col = wakeFoam.Lerp(crestWhite, Mathf.Clamp(edge * 0.90f + (breakingOnShore ? 0.35f : 0.25f), 0f, 1f));
                col.A = alpha;
                _waveMm.SetInstanceColor(idx, col);

                // Row 3 (water): col 6='=', col 5='≈', col 4='~', col 3='-' (billboard=1 for crispness)
                float glyphCol = breakingOnShore ? 6f
                    : (edge > 0.52f ? 5f : edge > 0.22f ? 4f : 3f);
                _waveMm.SetInstanceCustomData(idx, new Color(glyphCol, 3f, 1f, 0f));
            }

            // --- Row 2: Trailing pale-white seafoam wake right behind the crest ---
            for (int w = 0; w < wakeCount; w++)
            {
                int idx = i * GlyphsPerFront + crestCount + w;
                float u = (w / (float)(wakeCount - 1)) * 1.6f - 0.8f;
                float edge = Mathf.Max(0f, 1f - u * u);

                float bow = edge * f.Curve - (0.62f + 0.16f * Mathf.Sin(w * 1.9f + _time * 3.0f));
                Vector3 wp = f.Center
                    + CrestDir * (u * f.Length * 0.44f)
                    + TravelDir * bow;
                wp.Y = MapQuery.WaterY + 0.05f;

                if (!IslandGeometry.IsOverWater(wp.X, wp.Z))
                {
                    _waveMm.SetInstanceTransform(idx, hidden);
                    _waveMm.SetInstanceColor(idx, Colors.Transparent);
                    continue;
                }

                float alpha = lifeFade * edge * Mathf.Lerp(0.55f, 0.70f, day);
                float scale = 0.68f + 0.26f * edge;
                _waveMm.SetInstanceTransform(idx, new Transform3D(Basis.FromScale(Vector3.One * scale), wp));
                _waveMm.SetInstanceColor(idx, new Color(wakeFoam.R, wakeFoam.G, wakeFoam.B, alpha));

                // Alternating '~', '-', '.' trailing foam wake (billboard=1).
                float glyphCol = (w % 3) switch { 0 => 4f, 1 => 3f, _ => 1f };
                _waveMm.SetInstanceCustomData(idx, new Color(glyphCol, 3f, 1f, 0f));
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
            Mesh = new QuadMesh { Size = new Vector2(0.22f, 0.32f), Material = mat },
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
        Color glintCol = new Color(0.84f, 0.93f, 1.0f).Lerp(new Color(1.0f, 0.98f, 0.88f), day);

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
            _glintMm.SetInstanceColor(i, new Color(glintCol.R, glintCol.G, glintCol.B, twinkle * Mathf.Lerp(0.60f, 0.82f, day)));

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
