#nullable enable
using System;
using Godot;
using Hookt.Render;

namespace Hookt.World;

/// <summary>
/// Full-resolution free-glyph ASCII wave system rendered on GlyphTag.FxLayer on top of the
/// grid water pass:
///  1. Coherent drifting open-water wave ribbons (curved chains of '~', '≈', '-', '.') that
///     swell, crest in seafoam, and dissolve as they travel with the wind/swell.
///  2. Shoreline lapping surf particles ('≈', '~', 'o', '.') that surge gently along curved beaches
///     and docks without ever overlapping dry land.
///  3. Crisp sun/moon water sparkle glints ('*', '+', '.') shimmering briefly on open water.
/// </summary>
public partial class WaterWaveFx : Node3D
{
    [Export] public int WaveRibbonCount = 36;
    [Export] public int GlyphsPerRibbon = 7;
    [Export] public int SurfCount = 56;
    [Export] public int GlintCount = 30;
    [Export] public int WhitecapParticleCount = 200;
    [Export] public float SwellSpeed = 1.65f;

    private IsoCamera? _iso;
    private WorldLighting? _lighting;
    private FreeGlyphFx? _fx;

    private MultiMesh _ribbonMm = null!;
    private MultiMesh _surfMm = null!;
    private MultiMesh _glintMm = null!;
    private MultiMesh _whitecapMm = null!;

    private struct WaveRibbon
    {
        public Vector3 Pos;
        public float Life, Rate, Speed, Width, Curvature, Phase;
    }

    private struct SurfParticle
    {
        public Vector3 Origin, Dir;
        public float Life, Rate, Reach, Scale;
    }

    private struct WaterGlint
    {
        public Vector3 Pos;
        public float Life, Rate, Scale;
    }

    private struct WhitecapParticle
    {
        public Vector3 Pos, Vel;
        public float Life, Rate, Scale, Col, Row;
        public bool Active;
    }

    private WaveRibbon[] _ribbons = [];
    private SurfParticle[] _surf = [];
    private WaterGlint[] _glints = [];
    private WhitecapParticle[] _whitecaps = [];
    private int _whitecapCursor;
    private float _whitecapEmitAccum;
    private readonly Random _rng = new(707);
    private float _time;

    // Swell travels diagonally (SE -> NW) to read clearly in the 45-deg isometric view.
    private static readonly Vector3 SwellDir = new Vector3(-0.78f, 0f, -0.62f).Normalized();
    private static readonly Vector3 SwellPerp = new Vector3(-SwellDir.Z, 0f, SwellDir.X);

    public override void _Ready()
    {
        AddToGroup("water_wave_fx");
        Vector3 initialCenter = MapQuery.Instance?.SpawnPosition ?? Vector3.Zero;
        BuildRibbons(initialCenter);
        BuildSurf(initialCenter);
        BuildGlints(initialCenter);
        BuildWhitecaps();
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

        UpdateRibbons(dt, day, wind, camCenter);
        UpdateSurf(dt, day, wind, camCenter);
        UpdateGlints(dt, day, camCenter);
        UpdateWhitecaps(dt, day, wind, camCenter);
    }

    private void BuildRibbons(Vector3 initialCenter)
    {
        var mat = MakeFxGlyphMaterial();
        int total = WaveRibbonCount * GlyphsPerRibbon;
        _ribbonMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = new Vector2(0.44f, 0.52f), Material = mat },
            InstanceCount = total,
        };
        _ribbons = new WaveRibbon[WaveRibbonCount];
        for (int i = 0; i < WaveRibbonCount; i++)
            ResetRibbon(ref _ribbons[i], initialCenter, prewarm: true);

        AddChild(new MultiMeshInstance3D
        {
            Name = "AsciiWaveRibbons",
            Multimesh = _ribbonMm,
            Layers = GlyphTag.FxLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private void ResetRibbon(ref WaveRibbon r, Vector3 center, bool prewarm = false)
    {
        float x = center.X, z = center.Z;
        for (int tries = 0; tries < 12; tries++)
        {
            x = center.X + ((float)_rng.NextDouble() - 0.5f) * 42f;
            z = center.Z + ((float)_rng.NextDouble() - 0.5f) * 42f;
            if (IslandGeometry.IsOverWater(x, z)) break;
        }
        r.Pos = new Vector3(x, MapQuery.WaterY + 0.04f, z);
        r.Life = prewarm ? (float)_rng.NextDouble() : 1.0f;
        r.Rate = 0.24f + (float)_rng.NextDouble() * 0.16f;
        r.Speed = SwellSpeed * (0.78f + (float)_rng.NextDouble() * 0.44f);
        r.Width = 1.6f + (float)_rng.NextDouble() * 1.4f;
        r.Curvature = 0.22f + (float)_rng.NextDouble() * 0.28f;
        r.Phase = (float)_rng.NextDouble() * Mathf.Tau;
    }

    private void UpdateRibbons(float dt, float day, float wind, Vector3 center)
    {
        var flat = Basis.FromEuler(new Vector3(-Mathf.Pi * 0.5f, Mathf.DegToRad(45f), 0f));
        var hidden = new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Zero);

        // Palette shifts smoothly from moonlit silver-blue at night to crisp turquoise seafoam by day.
        Color baseTint = new Color(0.45f, 0.72f, 0.94f).Lerp(new Color(0.66f, 0.86f, 0.94f), day);
        Color crestTint = new Color(0.76f, 0.90f, 1.0f).Lerp(new Color(0.92f, 0.98f, 1.0f), day);

        for (int i = 0; i < WaveRibbonCount; i++)
        {
            ref var r = ref _ribbons[i];
            r.Life -= dt * r.Rate * wind;
            r.Pos += SwellDir * (r.Speed * wind * dt);

            if (r.Life <= 0f || r.Pos.DistanceSquaredTo(center) > 30f * 30f)
                ResetRibbon(ref r, center);

            // Smooth swell envelope: 0 -> 1 -> 0 over lifetime.
            float env = Mathf.Sin(Mathf.Clamp(r.Life, 0f, 1f) * Mathf.Pi);
            float crestBoost = Mathf.Pow(env, 1.4f);

            for (int g = 0; g < GlyphsPerRibbon; g++)
            {
                int idx = i * GlyphsPerRibbon + g;
                float u = (g / (float)(GlyphsPerRibbon - 1)) * 2f - 1f; // -1..+1 across ribbon
                float edgeFade = 1f - u * u; // strongest in center, soft at ribbon tips

                // Slight forward bow in the center of the wave crest.
                float bow = (1f - u * u) * r.Curvature;
                float ripple = Mathf.Sin(_time * 3.0f + r.Phase + u * 2.5f) * 0.08f;
                Vector3 wp = r.Pos
                    + SwellPerp * (u * r.Width * 0.5f)
                    + SwellDir * (bow + ripple);
                wp.Y = MapQuery.WaterY + 0.03f + crestBoost * edgeFade * 0.06f;

                if (!IslandGeometry.IsOverWater(wp.X, wp.Z))
                {
                    _ribbonMm.SetInstanceTransform(idx, hidden);
                    _ribbonMm.SetInstanceColor(idx, Colors.Transparent);
                    continue;
                }

                float alpha = env * (0.32f + 0.68f * edgeFade) * Mathf.Lerp(0.75f, 0.88f, day);
                float scale = (0.80f + 0.44f * edgeFade) * (0.88f + 0.25f * crestBoost);
                _ribbonMm.SetInstanceTransform(idx, new Transform3D(flat.Scaled(Vector3.One * scale), wp));

                Color col = baseTint.Lerp(crestTint, crestBoost * edgeFade);
                col.A = alpha;
                _ribbonMm.SetInstanceColor(idx, col);

                // Row 3 (water): col 5='≈' at bright center peak, col 4='~' mid, col 3='-' / 1='.' at tips.
                float glyphCol = (crestBoost * edgeFade > 0.52f) ? 5f
                    : (edgeFade > 0.35f) ? 4f
                    : (env > 0.45f ? 3f : 1f);
                _ribbonMm.SetInstanceCustomData(idx, new Color(glyphCol, 3f, 0f, 0f));
            }
        }
    }

    private void BuildSurf(Vector3 initialCenter)
    {
        var mat = MakeFxGlyphMaterial();
        _surfMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = new Vector2(0.32f, 0.38f), Material = mat },
            InstanceCount = SurfCount,
        };
        _surf = new SurfParticle[SurfCount];
        for (int i = 0; i < SurfCount; i++)
            ResetSurf(ref _surf[i], initialCenter, prewarm: true);

        AddChild(new MultiMeshInstance3D
        {
            Name = "AsciiShoreSurf",
            Multimesh = _surfMm,
            Layers = GlyphTag.FxLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private void ResetSurf(ref SurfParticle s, Vector3 center, bool prewarm = false)
    {
        // Search for a water point right next to dry land (shoreline / pier / cove edge).
        Vector3 found = new(center.X, MapQuery.WaterY + 0.04f, center.Z);
        Vector3 shoreDir = SwellDir;
        bool ok = false;

        for (int tries = 0; tries < 18; tries++)
        {
            float x = center.X + ((float)_rng.NextDouble() - 0.5f) * 34f;
            float z = center.Z + ((float)_rng.NextDouble() - 0.5f) * 34f;
            if (!IslandGeometry.IsOverWater(x, z)) continue;

            // Check 4 cardinal offsets at 1.4u to see if dry land is right next to this water cell.
            for (int d = 0; d < 4; d++)
            {
                float a = d * Mathf.Pi * 0.5f;
                float nx = x + Mathf.Cos(a) * 1.4f;
                float nz = z + Mathf.Sin(a) * 1.4f;
                if (!IslandGeometry.IsOverWater(nx, nz))
                {
                    found = new Vector3(x, MapQuery.WaterY + 0.045f, z);
                    shoreDir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    ok = true;
                    break;
                }
            }
            if (ok) break;
        }

        s.Origin = found;
        s.Dir = shoreDir;
        s.Life = prewarm ? (float)_rng.NextDouble() : 1.0f;
        s.Rate = ok ? (0.48f + (float)_rng.NextDouble() * 0.32f) : 1.5f;
        s.Reach = 0.45f + (float)_rng.NextDouble() * 0.40f;
        s.Scale = ok ? (0.75f + (float)_rng.NextDouble() * 0.45f) : 0f;
    }

    private void UpdateSurf(float dt, float day, float wind, Vector3 center)
    {
        var flat = Basis.FromEuler(new Vector3(-Mathf.Pi * 0.5f, Mathf.DegToRad(45f), 0f));
        var hidden = new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Zero);
        Color foamCol = new Color(0.76f, 0.90f, 1.0f).Lerp(new Color(0.95f, 0.99f, 1.0f), day);

        for (int i = 0; i < SurfCount; i++)
        {
            ref var s = ref _surf[i];
            s.Life -= dt * s.Rate * wind;
            if (s.Life <= 0f)
                ResetSurf(ref s, center);

            if (s.Scale <= 0.01f)
            {
                _surfMm.SetInstanceTransform(i, hidden);
                _surfMm.SetInstanceColor(i, Colors.Transparent);
                continue;
            }

            // Surge forward toward shore, pause briefly at crest, then recede.
            float progress = 1f - Mathf.Clamp(s.Life, 0f, 1f);
            float surge = Mathf.Sin(progress * Mathf.Pi);
            Vector3 pos = s.Origin + s.Dir * (surge * s.Reach);

            if (!IslandGeometry.IsOverWater(pos.X, pos.Z))
            {
                _surfMm.SetInstanceTransform(i, hidden);
                _surfMm.SetInstanceColor(i, Colors.Transparent);
                continue;
            }

            float sc = s.Scale * (0.65f + 0.55f * surge);
            _surfMm.SetInstanceTransform(i, new Transform3D(flat.Scaled(Vector3.One * sc), pos));
            _surfMm.SetInstanceColor(i, new Color(foamCol.R, foamCol.G, foamCol.B, surge * Mathf.Lerp(0.68f, 0.80f, day)));

            // Crest as '≈' / '~', dissolve into 'o' (row 2, col 11) or '.' (row 3, col 1).
            float col = progress < 0.45f ? 5f : progress < 0.72f ? 4f : (i % 2 == 0 ? 11f : 1f);
            float row = (progress >= 0.72f && i % 2 == 0) ? 2f : 3f;
            _surfMm.SetInstanceCustomData(i, new Color(col, row, 0f, 0f));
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
            Mesh = new QuadMesh { Size = new Vector2(0.24f, 0.34f), Material = mat },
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
        g.Scale = 0.60f + (float)_rng.NextDouble() * 0.45f;
    }

    private void UpdateGlints(float dt, float day, Vector3 center)
    {
        var hidden = new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Zero);
        Color glintCol = new Color(0.82f, 0.92f, 1.0f).Lerp(new Color(1.0f, 0.98f, 0.86f), day);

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

            // Row 0: col 5='+', col 6='*', col 1='.'
            float col = twinkle > 0.65f ? 6f : twinkle > 0.30f ? 5f : 1f;
            _glintMm.SetInstanceCustomData(i, new Color(col, 0f, 1f, 0f));
        }
    }

    private void BuildWhitecaps()
    {
        var mat = MakeFxGlyphMaterial();
        _whitecapMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = new Vector2(0.26f, 0.36f), Material = mat },
            InstanceCount = WhitecapParticleCount,
        };
        _whitecaps = new WhitecapParticle[WhitecapParticleCount];
        var hidden = new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Zero);
        for (int i = 0; i < WhitecapParticleCount; i++)
        {
            _whitecapMm.SetInstanceTransform(i, hidden);
            _whitecapMm.SetInstanceColor(i, Colors.Transparent);
        }

        AddChild(new MultiMeshInstance3D
        {
            Name = "AsciiWhitecapParticles",
            Multimesh = _whitecapMm,
            Layers = GlyphTag.FxLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private void UpdateWhitecaps(float dt, float day, float wind, Vector3 center)
    {
        // Shed white-ish breaking seafoam particles along active wave crests.
        // Row 7: 4='*', 2='\''; Row 2: 11='o'; Row 3: 5='≈', 4='~', 1='.'
        (float col, float row)[] foamGlyphs = [(4f, 7f), (11f, 2f), (5f, 3f), (4f, 3f), (2f, 7f), (1f, 3f)];

        _whitecapEmitAccum += dt * (55f * wind);
        int emitCount = (int)_whitecapEmitAccum;
        _whitecapEmitAccum -= emitCount;

        for (int e = 0; e < emitCount; e++)
        {
            // Pick a ribbon currently near its cresting peak and shed foam along its arc.
            ref var r = ref _ribbons[_rng.Next(_ribbons.Length)];
            float env = Mathf.Sin(Mathf.Clamp(r.Life, 0f, 1f) * Mathf.Pi);
            if (env < 0.35f) continue;

            float u = ((float)_rng.NextDouble() * 2f - 1f) * 0.85f;
            float bow = (1f - u * u) * r.Curvature;
            Vector3 spawn = r.Pos + SwellPerp * (u * r.Width * 0.5f) + SwellDir * bow;
            spawn.Y = MapQuery.WaterY + 0.05f;
            if (!IslandGeometry.IsOverWater(spawn.X, spawn.Z)) continue;

            var g = foamGlyphs[_rng.Next(foamGlyphs.Length)];
            ref var p = ref _whitecaps[_whitecapCursor];
            _whitecapCursor = (_whitecapCursor + 1) % _whitecaps.Length;
            p.Active = true;
            p.Pos = spawn;
            // Small frothy hop upward + gentle tumble behind the moving wave crest.
            float sideJitter = ((float)_rng.NextDouble() - 0.5f) * 0.7f;
            p.Vel = SwellDir * (r.Speed * (0.25f + (float)_rng.NextDouble() * 0.45f))
                + SwellPerp * sideJitter
                + new Vector3(0f, 0.75f + (float)_rng.NextDouble() * 1.15f, 0f);
            p.Life = 1.0f;
            p.Rate = 0.95f + (float)_rng.NextDouble() * 0.75f;
            p.Scale = 0.62f + (float)_rng.NextDouble() * 0.52f;
            p.Col = g.col;
            p.Row = g.row;
        }

        var hidden = new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Zero);
        float waterY = MapQuery.WaterY + 0.04f;
        // Crisp white-ish seafoam tint (cool silver-white at night, pure bright white-cyan by day).
        Color peakWhite = new Color(0.90f, 0.96f, 1.0f).Lerp(new Color(0.98f, 1.0f, 1.0f), day);
        Color fadeFoam = new Color(0.68f, 0.85f, 0.98f).Lerp(new Color(0.84f, 0.94f, 0.99f), day);

        for (int i = 0; i < WhitecapParticleCount; i++)
        {
            ref var p = ref _whitecaps[i];
            if (!p.Active) continue;

            p.Life -= dt * p.Rate;
            if (p.Life <= 0f || p.Pos.DistanceSquaredTo(center) > 32f * 32f)
            {
                p.Active = false;
                _whitecapMm.SetInstanceTransform(i, hidden);
                _whitecapMm.SetInstanceColor(i, Colors.Transparent);
                continue;
            }

            p.Vel.Y -= 5.2f * dt; // light frothy arc
            p.Pos += p.Vel * dt;
            if (p.Pos.Y < waterY)
            {
                p.Pos.Y = waterY;
                p.Vel.Y = 0f;
                p.Vel.X *= Mathf.Max(0f, 1f - 2.4f * dt);
                p.Vel.Z *= Mathf.Max(0f, 1f - 2.4f * dt);
            }

            if (!IslandGeometry.IsOverWater(p.Pos.X, p.Pos.Z))
            {
                p.Active = false;
                _whitecapMm.SetInstanceTransform(i, hidden);
                _whitecapMm.SetInstanceColor(i, Colors.Transparent);
                continue;
            }

            float s = p.Scale * (0.50f + 0.60f * p.Life);
            _whitecapMm.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.One * s), p.Pos));
            Color col = fadeFoam.Lerp(peakWhite, p.Life);
            col.A = Mathf.Min(1f, p.Life * 1.35f) * Mathf.Lerp(0.78f, 0.92f, day);
            _whitecapMm.SetInstanceColor(i, col);

            // Settle into tiny '.' foam bubble as particle fades out.
            float gCol = p.Life > 0.30f ? p.Col : 1f;
            float gRow = p.Life > 0.30f ? p.Row : 3f;
            _whitecapMm.SetInstanceCustomData(i, new Color(gCol, gRow, 1f, 0f));
        }
    }

    private static ShaderMaterial MakeFxGlyphMaterial()
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://render/shaders/fx_glyph.gdshader") };
        m.SetShaderParameter("atlas", GD.Load<Texture2D>("res://render/glyph_atlas.png"));
        return m;
    }
}
