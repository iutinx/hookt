#nullable enable
using System;
using System.Collections.Generic;
using Godot;
using Hookt.Render;

namespace Hookt.World;

/// <summary>
/// Builds a sculpted, non-boxy multi-lobe organic island as 3 material-separated ArrayMeshes
/// (Sand, Grass, Stone) with smooth vertex normals, curved shorelines, sloped beaches,
/// a sheltered West Cove, rolling NW meadow hill, NE rocky cliff headland, and East Islet.
/// Registers exact Godot 3D trimesh colliders with MapQuery.
/// </summary>
public static class OrganicTerrainBuilder
{
    private const float MinX = -26f;
    private const float MaxX = 29f;
    private const float MinZ = -21f;
    private const float MaxZ = 18f;
    private const float Step = 0.75f;

    public static void BuildInto(Node3D parent, MapQuery map)
    {
        int nx = Mathf.CeilToInt((MaxX - MinX) / Step) + 1;
        int nz = Mathf.CeilToInt((MaxZ - MinZ) / Step) + 1;

        var heights = new float[nx, nz];
        var normals = new Vector3[nx, nz];

        for (int ix = 0; ix < nx; ix++)
        {
            float x = MinX + ix * Step;
            for (int iz = 0; iz < nz; iz++)
            {
                float z = MinZ + iz * Step;
                heights[ix, iz] = SampleHeight(x, z);
            }
        }

        // Smooth central-difference vertex normals.
        for (int ix = 0; ix < nx; ix++)
        {
            int x0 = Math.Max(0, ix - 1), x1 = Math.Min(nx - 1, ix + 1);
            for (int iz = 0; iz < nz; iz++)
            {
                int z0 = Math.Max(0, iz - 1), z1 = Math.Min(nz - 1, iz + 1);
                float dx = (heights[x1, iz] - heights[x0, iz]) / ((x1 - x0) * Step);
                float dz = (heights[ix, z1] - heights[ix, z0]) / ((z1 - z0) * Step);
                normals[ix, iz] = new Vector3(-dx, 1f, -dz).Normalized();
            }
        }

        var sandSt = StartTool();
        var grassSt = StartTool();
        var stoneSt = StartTool();

        for (int ix = 0; ix < nx - 1; ix++)
        {
            float x0 = MinX + ix * Step;
            float x1 = x0 + Step;
            for (int iz = 0; iz < nz - 1; iz++)
            {
                float z0 = MinZ + iz * Step;
                float z1 = z0 + Step;

                float h00 = heights[ix, iz];
                float h10 = heights[ix + 1, iz];
                float h01 = heights[ix, iz + 1];
                float h11 = heights[ix + 1, iz + 1];

                // Skip deep ocean floor cells well below shoreline foam range.
                if (h00 < -1.35f && h10 < -1.35f && h01 < -1.35f && h11 < -1.35f)
                    continue;

                var v00 = new Vector3(x0, h00, z0);
                var v10 = new Vector3(x1, h10, z0);
                var v01 = new Vector3(x0, h01, z1);
                var v11 = new Vector3(x1, h11, z1);

                var n00 = normals[ix, iz];
                var n10 = normals[ix + 1, iz];
                var n01 = normals[ix, iz + 1];
                var n11 = normals[ix + 1, iz + 1];

                EmitTri(v00, v10, v11, n00, n10, n11, sandSt, grassSt, stoneSt);
                EmitTri(v00, v11, v01, n00, n11, n01, sandSt, grassSt, stoneSt);
            }
        }

        AddTerrainMesh(parent, map, "Island_sand", sandSt.Commit(), GlyphMat.Sand, spawnGrass: false);
        AddTerrainMesh(parent, map, "Island_grass", grassSt.Commit(), GlyphMat.Grass, spawnGrass: true);
        AddTerrainMesh(parent, map, "Island_stone", stoneSt.Commit(), GlyphMat.Stone, spawnGrass: false);
    }

    public static float SampleHeight(float x, float z)
    {
        // Subtle organic coastline warp so no lobe is a geometric ellipse or rectangle.
        float wx = x + Mathf.Sin(z * 0.24f) * 1.15f + Mathf.Cos(z * 0.52f + 1.2f) * 0.45f;
        float wz = z + Mathf.Cos(x * 0.22f + 0.7f) * 1.10f + Mathf.Sin(x * 0.48f) * 0.40f;

        // 1. Main central island body
        float mainBody = Lobe(wx, wz, -0.5f, 1.0f, 13.5f, 11.8f);
        // 2. West Cove North Arm & South Spit (leaves a curved sheltered cove around (-16.5, 7.5))
        float coveNorth = Lobe(wx, wz, -15.5f, -1.2f, 7.2f, 5.4f);
        float coveSpit = Lobe(wx, wz, -14.8f, 12.2f, 6.2f, 3.4f);
        // 3. NW Pine Grove lobe
        float nwGrove = Lobe(wx, wz, -9.5f, -10.8f, 8.2f, 6.8f);
        // 4. NE Rocky Cliff headland
        float neCliff = Lobe(wx, wz, 13.8f, -9.6f, 6.8f, 6.8f);
        // 5. Separate East Islet across the east water channel
        float eastIslet = Lobe(wx, wz, 22.4f, 6.8f, 4.9f, 5.6f);

        // Combine mainland lobes smoothly; keep East Islet cleanly separated by water channel.
        float mainland = SmoothMax(mainBody, SmoothMax(coveNorth, coveSpit, 0.14f), 0.14f);
        mainland = SmoothMax(mainland, SmoothMax(nwGrove, neCliff, 0.12f), 0.14f);

        // Carve the sheltered West Cove inlet gently so the bay curves inward.
        float coveCarve = Lobe(x, z, -17.0f, 7.3f, 5.2f, 3.8f);
        mainland -= coveCarve * 0.95f;

        float land = MathF.Max(mainland, eastIslet);

        // Base seabed to sloped beach & meadow height.
        float h = -1.65f + SmoothStep(0.02f, 0.42f, land) * 1.85f; // seabed -> sand beach (+0.20)
        h += SmoothStep(0.36f, 0.72f, land) * 0.42f;                // beach -> rolling meadow (+0.62)

        // Elevated NW grassy hill
        h += SmoothStep(0.28f, 0.80f, nwGrove) * 0.65f;

        // Dramatic NE rocky cliff headland (smooth ramp from SW side, steeper on outer ocean side)
        float cliffRamp = Lobe(x, z, 8.6f, -6.2f, 4.8f, 4.4f);
        h += SmoothStep(0.20f, 0.75f, cliffRamp) * 0.45f;
        h += SmoothStep(0.26f, 0.72f, neCliff) * 1.18f;

        // Gentle organic micro-undulation on land
        if (h > -0.45f)
            h += (Mathf.Sin(x * 0.38f + z * 0.27f) * 0.055f + Mathf.Cos(x * 0.65f - z * 0.55f) * 0.035f) * SmoothStep(-0.45f, 0.35f, h);

        return h;
    }

    private static void EmitTri(
        Vector3 a, Vector3 b, Vector3 c,
        Vector3 na, Vector3 nb, Vector3 nc,
        SurfaceTool sandSt, SurfaceTool grassSt, SurfaceTool stoneSt)
    {
        Vector3 center = (a + b + c) / 3f;
        Vector3 avgN = (na + nb + nc).Normalized();
        var mat = ClassifySurface(center, avgN);

        var st = mat switch
        {
            GlyphMat.Grass => grassSt,
            GlyphMat.Stone => stoneSt,
            _ => sandSt,
        };

        Color col = SurfaceColor(mat, center, avgN);
        st.SetColor(col);
        st.SetNormal(na);
        st.AddVertex(a);
        st.SetColor(col);
        st.SetNormal(nb);
        st.AddVertex(b);
        st.SetColor(col);
        st.SetNormal(nc);
        st.AddVertex(c);
    }

    private static GlyphMat ClassifySurface(Vector3 p, Vector3 n)
    {
        // Steep slopes or NE rocky headland become Stone.
        bool onCliffZone = p.X > 6.5f && p.Z < -3.5f && p.Y > 0.62f;
        if (onCliffZone || (p.Y > 0.25f && n.Y < 0.78f))
            return GlyphMat.Stone;

        // Stepping stone trail winding from pier toward campfire & cliff.
        if (IsOnStoneTrail(p.X, p.Z) && p.Y > 0.35f)
            return GlyphMat.Stone;

        // Grass meadows & hills above beach sand line.
        if (p.Y > 0.36f)
            return GlyphMat.Grass;

        return GlyphMat.Sand;
    }

    private static bool IsOnStoneTrail(float x, float z)
    {
        // Gentle curved path from South Pier (4, 9) -> Campfire (-1, 5) & Merchant (5, 4) -> Cliff ramp (8, -5).
        float d1 = DistToSegment(x, z, 4.0f, 9.5f, 0.0f, 5.2f);
        float d2 = DistToSegment(x, z, 3.6f, 7.6f, 5.0f, 3.8f);
        float d3 = DistToSegment(x, z, 2.5f, 3.0f, 8.8f, -6.0f);
        return MathF.Min(d1, MathF.Min(d2, d3)) < 1.05f;
    }

    private static Color SurfaceColor(GlyphMat mat, Vector3 p, Vector3 n)
    {
        float noise = 0.5f + 0.5f * Mathf.Sin(p.X * 0.85f + Mathf.Cos(p.Z * 0.72f)) * Mathf.Cos(p.Z * 0.78f);
        return mat switch
        {
            GlyphMat.Grass => new Color("2c683d").Lerp(new Color("3a7c49"), noise * 0.7f),
            GlyphMat.Stone => new Color("5a637d").Lerp(new Color("757f9c"), noise * 0.6f + (1f - n.Y) * 0.25f),
            // Darker wet sand near/below waterline, warm dry sand higher up.
            _ => p.Y < -0.25f
                ? new Color("5a523c").Lerp(new Color("74684b"), SmoothStep(-1.1f, -0.25f, p.Y))
                : new Color("7d6e4f").Lerp(new Color("958460"), noise * 0.65f),
        };
    }

    private static void AddTerrainMesh(Node3D parent, MapQuery map, string name, ArrayMesh mesh, GlyphMat mat, bool spawnGrass)
    {
        if (mesh.GetSurfaceCount() == 0) return;
        var shaderMat = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://render/shaders/world_terrain.gdshader"),
        };
        shaderMat.SetShaderParameter("water_y", MapQuery.WaterY);
        var mi = new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            MaterialOverride = shaderMat,
        };
        parent.AddChild(mi);
        GlyphTag.Tag(mi, mat);
        map.RegisterTrimesh(mi, walkable: true, obstacle: false, spawnGrass: spawnGrass);
    }

    private static SurfaceTool StartTool()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        return st;
    }

    private static float Lobe(float x, float z, float cx, float cz, float rx, float rz)
    {
        float dx = (x - cx) / rx;
        float dz = (z - cz) / rz;
        float d = MathF.Sqrt(dx * dx + dz * dz);
        return MathF.Max(0f, 1f - d);
    }

    private static float SmoothMax(float a, float b, float k)
    {
        float h = MathF.Max(k - MathF.Abs(a - b), 0f) / k;
        return MathF.Max(a, b) + h * h * k * 0.25f;
    }

    private static float SmoothStep(float e0, float e1, float x)
    {
        float t = Math.Clamp((x - e0) / (e1 - e0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static float DistToSegment(float px, float pz, float ax, float az, float bx, float bz)
    {
        float vx = bx - ax, vz = bz - az;
        float wx = px - ax, wz = pz - az;
        float len2 = vx * vx + vz * vz;
        float t = len2 > 0.0001f ? Math.Clamp((wx * vx + wz * vz) / len2, 0f, 1f) : 0f;
        float dx = px - (ax + vx * t);
        float dz = pz - (az + vz * t);
        return MathF.Sqrt(dx * dx + dz * dz);
    }
}
