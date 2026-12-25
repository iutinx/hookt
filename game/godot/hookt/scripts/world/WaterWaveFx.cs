#nullable enable
using System;
using Godot;
using Hookt.Render;

namespace Hookt.World;

/// <summary>
/// Full-resolution ASCII flowing water system on GlyphTag.FxLayer driven by a 2D fluid flow field:
///  - Curl-noise base current + analytic shoreline deflection so water curves organically around
///    the island, wraps around coves/headlands, and funnels through the East Bridge channel.
///  - 22 history-trailed ASCII streamline ribbons (each 14 glyphs following the curved path of its head).
///  - 180 individual flowing ASCII current glyphs ('~', '≈', '-', '=', ':', '.') drifting along the flow.
///  - Crisp twinkling water glints ('*', '+', '.').
/// </summary>
public partial class WaterWaveFx : Node3D
{
    [Export] public int StreamlineCount = 22;
    [Export] public int TrailLength = 14;
    [Export] public int CurrentParticleCount = 180;
    [Export] public int GlintCount = 24;
    [Export] public float BaseFlowSpeed = 2.6f;

    private IsoCamera? _iso;
    private WorldLighting? _lighting;
    private FreeGlyphFx? _fx;

    private MultiMesh _streamMm = null!;
    private MultiMesh _particleMm = null!;
    private MultiMesh _glintMm = null!;

    private sealed class Streamline
    {
        public Vector3 Head;
        public readonly Vector3[] Trail;
        public int WriteIdx;
        public float SampleTimer;
        public float Life, Rate, SpeedScale;

        public Streamline(int len) => Trail = new Vector3[len];
    }

    private struct CurrentParticle
    {
        public Vector3 Pos;
        public float Life, Rate, SpeedScale, Scale, Phase;
        public float Col;
    }

    private struct WaterGlint
    {
        public Vector3 Pos;
        public float Life, Rate, Scale;
    }

    private Streamline[] _streams = [];
    private CurrentParticle[] _particles = [];
    private WaterGlint[] _glints = [];
    private readonly Random _rng = new(707);
    private float _time;

    // Base ocean current flows diagonally (NE -> SW) across the isometric view, bent by curl + shoreline.
    private static readonly Vector2 BaseFlowDir = new Vector2(-0.78f, 0.62f).Normalized();

    public override void _Ready()
    {
        AddToGroup("water_wave_fx");
        Vector3 initialCenter = MapQuery.Instance?.SpawnPosition ?? Vector3.Zero;
        BuildStreamlines(initialCenter);
        BuildParticles(initialCenter);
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

        UpdateStreamlines(dt, day, wind, camCenter);
        UpdateParticles(dt, day, wind, camCenter);
        UpdateGlints(dt, day, camCenter);
    }

    /// <summary>
    /// 2D fluid flow vector at world (x, z): combines base diagonal current, smooth curl-like
    /// meandering eddies, and shoreline tangential deflection so water wraps naturally around land.
    /// </summary>
    private Vector2 SampleFlow(float x, float z)
    {
        // Smooth organic meandering eddies (non-straight swirling current).
        float s1 = Mathf.Sin(x * 0.16f + z * 0.11f + _time * 0.35f);
        float c1 = Mathf.Cos(x * 0.13f - z * 0.18f - _time * 0.28f);
        float s2 = Mathf.Sin(x * 0.34f - z * 0.29f + _time * 0.52f) * 0.45f;
        Vector2 curl = new(c1 + s2, s1 - s2);
        Vector2 flow = (BaseFlowDir + curl * 0.52f).Normalized();

        // Shoreline deflection: use terrain height gradient near coastlines so current wraps around the island!
        float h = OrganicTerrainBuilder.SampleHeight(x, z);
        if (h > -1.35f)
        {
            float eps = 0.65f;
            float gx = OrganicTerrainBuilder.SampleHeight(x + eps, z) - OrganicTerrainBuilder.SampleHeight(x - eps, z);
            float gz = OrganicTerrainBuilder.SampleHeight(x, z + eps) - OrganicTerrainBuilder.SampleHeight(x, z - eps);
            Vector2 toLand = new(gx, gz);
            float gLen = toLand.Length();
            if (gLen > 0.001f)
            {
                Vector2 nLand = toLand / gLen; // points toward dry land
                float intoLand = flow.Dot(nLand);
                if (intoLand > 0f)
                {
                    // Remove component pointing into shore and redirect tangentially along the coast.
                    float prox = Mathf.Clamp((h + 1.35f) / 0.90f, 0f, 1f);
                    flow -= nLand * (intoLand * (0.65f + 0.55f * prox));
                    // Push slightly away from shore if right at the water's edge.
                    if (h > -0.62f)
                        flow -= nLand * 0.45f;
                }
            }
        }

        return flow.LengthSquared() > 0.001f ? flow.Normalized() : BaseFlowDir;
    }

    private void BuildStreamlines(Vector3 initialCenter)
    {
        var mat = MakeFxGlyphMaterial();
        _streamMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = new Vector2(0.36f, 0.44f), Material = mat },
            InstanceCount = StreamlineCount * TrailLength,
        };
        _streams = new Streamline[StreamlineCount];
        for (int i = 0; i < StreamlineCount; i++)
        {
            _streams[i] = new Streamline(TrailLength);
            ResetStreamline(_streams[i], initialCenter, prewarm: true);
        }

        AddChild(new MultiMeshInstance3D
        {
            Name = "AsciiFlowStreamlines",
            Multimesh = _streamMm,
            Layers = GlyphTag.FxLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private void ResetStreamline(Streamline s, Vector3 camCenter, bool prewarm = false)
    {
        float x = camCenter.X, z = camCenter.Z;
        for (int tries = 0; tries < 16; tries++)
        {
            if (prewarm)
            {
                x = camCenter.X + ((float)_rng.NextDouble() - 0.5f) * 38f;
                z = camCenter.Z + ((float)_rng.NextDouble() - 0.5f) * 38f;
            }
            else
            {
                // Spawn mostly upstream so ribbons flow steadily across the view.
                float along = -16f - (float)_rng.NextDouble() * 10f;
                float across = ((float)_rng.NextDouble() - 0.5f) * 40f;
                Vector2 perp = new(-BaseFlowDir.Y, BaseFlowDir.X);
                x = camCenter.X + BaseFlowDir.X * along + perp.X * across;
                z = camCenter.Z + BaseFlowDir.Y * along + perp.Y * across;
            }
            if (IslandGeometry.IsOverWater(x, z)) break;
        }

        s.Head = new Vector3(x, MapQuery.WaterY + 0.06f, z);
        s.WriteIdx = 0;
        s.SampleTimer = 0f;
        s.Life = prewarm ? (0.25f + (float)_rng.NextDouble() * 0.75f) : 1.0f;
        s.Rate = 0.11f + (float)_rng.NextDouble() * 0.06f;
        s.SpeedScale = 0.80f + (float)_rng.NextDouble() * 0.40f;

        // Pre-fill the trail by stepping backward along the flow field so prewarmed streams are immediately curved.
        Vector3 p = s.Head;
        for (int k = 0; k < TrailLength; k++)
        {
            s.Trail[(TrailLength - 1 - k)] = p;
            if (prewarm)
            {
                Vector2 f = SampleFlow(p.X, p.Z);
                p -= new Vector3(f.X, 0f, f.Y) * 0.34f;
            }
        }
        s.WriteIdx = TrailLength - 1;
    }

    private void UpdateStreamlines(float dt, float day, float wind, Vector3 camCenter)
    {
        var hidden = new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Zero);
        Color headCol = new Color(0.84f, 0.94f, 1.0f).Lerp(new Color(0.98f, 1.0f, 1.0f), day);
        Color tailCol = new Color(0.46f, 0.70f, 0.92f).Lerp(new Color(0.68f, 0.85f, 0.96f), day);

        for (int i = 0; i < StreamlineCount; i++)
        {
            var s = _streams[i];
            s.Life -= dt * s.Rate * wind;

            Vector2 flow = SampleFlow(s.Head.X, s.Head.Z);
            s.Head += new Vector3(flow.X, 0f, flow.Y) * (BaseFlowSpeed * s.SpeedScale * wind * dt);
            s.Head.Y = MapQuery.WaterY + 0.06f;

            if (s.Life <= 0f || s.Head.DistanceSquaredTo(camCenter) > 34f * 34f)
            {
                ResetStreamline(s, camCenter);
            }
            else
            {
                s.SampleTimer += dt;
                if (s.SampleTimer >= 0.11f)
                {
                    s.SampleTimer = 0f;
                    s.WriteIdx = (s.WriteIdx + 1) % TrailLength;
                    s.Trail[s.WriteIdx] = s.Head;
                }
            }

            float lifeEnv = Mathf.Sin(Mathf.Clamp(s.Life, 0f, 1f) * Mathf.Pi);

            for (int k = 0; k < TrailLength; k++)
            {
                int idx = i * TrailLength + k;
                // k = 0 is the newest head segment, k = TrailLength-1 is the oldest tail tip.
                int ringIdx = (s.WriteIdx - k + TrailLength) % TrailLength;
                Vector3 wp = k == 0 ? s.Head : s.Trail[ringIdx];

                if (!IslandGeometry.IsOverWater(wp.X, wp.Z))
                {
                    _streamMm.SetInstanceTransform(idx, hidden);
                    _streamMm.SetInstanceColor(idx, Colors.Transparent);
                    continue;
                }

                float frac = 1f - k / (float)(TrailLength - 1); // 1 at head, 0 at tail
                float taper = Mathf.Sin(frac * Mathf.Pi);      // smooth taper at both head & tail
                float alpha = lifeEnv * (0.20f + 0.80f * taper) * Mathf.Lerp(0.75f, 0.90f, day);
                float sc = 0.65f + 0.42f * taper;

                _streamMm.SetInstanceTransform(idx, new Transform3D(Basis.FromScale(Vector3.One * sc), wp));
                Color col = tailCol.Lerp(headCol, frac * 0.85f);
                col.A = alpha;
                _streamMm.SetInstanceColor(idx, col);

                // Row 3 (water): '≈' (5) in bright mid-head, '~' (4) along body, '-' (3) & '.' (1) at tail.
                float gCol = frac > 0.65f ? 5f : frac > 0.35f ? 4f : frac > 0.15f ? 3f : 1f;
                _streamMm.SetInstanceCustomData(idx, new Color(gCol, 3f, 1f, 0f));
            }
        }
    }

    private void BuildParticles(Vector3 initialCenter)
    {
        var mat = MakeFxGlyphMaterial();
        _particleMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = new Vector2(0.28f, 0.36f), Material = mat },
            InstanceCount = CurrentParticleCount,
        };
        _particles = new CurrentParticle[CurrentParticleCount];
        for (int i = 0; i < CurrentParticleCount; i++)
            ResetParticle(ref _particles[i], initialCenter, prewarm: true);

        AddChild(new MultiMeshInstance3D
        {
            Name = "AsciiFlowParticles",
            Multimesh = _particleMm,
            Layers = GlyphTag.FxLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private void ResetParticle(ref CurrentParticle p, Vector3 camCenter, bool prewarm = false)
    {
        float x = camCenter.X, z = camCenter.Z;
        for (int tries = 0; tries < 12; tries++)
        {
            x = camCenter.X + ((float)_rng.NextDouble() - 0.5f) * 40f;
            z = camCenter.Z + ((float)_rng.NextDouble() - 0.5f) * 40f;
            if (IslandGeometry.IsOverWater(x, z)) break;
        }
        p.Pos = new Vector3(x, MapQuery.WaterY + 0.05f, z);
        p.Life = prewarm ? (float)_rng.NextDouble() : 1.0f;
        p.Rate = 0.18f + (float)_rng.NextDouble() * 0.22f;
        p.SpeedScale = 0.65f + (float)_rng.NextDouble() * 0.65f;
        p.Scale = 0.65f + (float)_rng.NextDouble() * 0.45f;
        p.Phase = (float)_rng.NextDouble() * Mathf.Tau;
        // Row 3 (water): '~' (4), '≈' (5), '-' (3), '=' (6), '.' (1)
        float[] choices = [4f, 4f, 3f, 5f, 6f, 1f];
        p.Col = choices[_rng.Next(choices.Length)];
    }

    private void UpdateParticles(float dt, float day, float wind, Vector3 camCenter)
    {
        var hidden = new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Zero);
        Color baseCol = new Color(0.66f, 0.84f, 0.98f).Lerp(new Color(0.86f, 0.95f, 1.0f), day);

        for (int i = 0; i < CurrentParticleCount; i++)
        {
            ref var p = ref _particles[i];
            p.Life -= dt * p.Rate * wind;

            Vector2 flow = SampleFlow(p.Pos.X, p.Pos.Z);
            p.Pos += new Vector3(flow.X, 0f, flow.Y) * (BaseFlowSpeed * p.SpeedScale * wind * dt);
            p.Pos.Y = MapQuery.WaterY + 0.05f;

            if (p.Life <= 0f || p.Pos.DistanceSquaredTo(camCenter) > 32f * 32f || !IslandGeometry.IsOverWater(p.Pos.X, p.Pos.Z))
            {
                ResetParticle(ref p, camCenter);
                if (!IslandGeometry.IsOverWater(p.Pos.X, p.Pos.Z))
                {
                    _particleMm.SetInstanceTransform(i, hidden);
                    _particleMm.SetInstanceColor(i, Colors.Transparent);
                    continue;
                }
            }

            float env = Mathf.Sin(Mathf.Clamp(p.Life, 0f, 1f) * Mathf.Pi);
            float shimmer = 0.70f + 0.30f * Mathf.Sin(_time * 4.0f + p.Phase);
            float s = p.Scale * (0.75f + 0.30f * env);
            _particleMm.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.One * s), p.Pos));
            _particleMm.SetInstanceColor(i, new Color(baseCol.R, baseCol.G, baseCol.B, env * shimmer * Mathf.Lerp(0.62f, 0.78f, day)));
            _particleMm.SetInstanceCustomData(i, new Color(p.Col, 3f, 1f, 0f));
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
