#nullable enable
using System;
using Godot;

namespace Hookt.Gameplay;

/// <summary>
/// Builds a continuous, smoothly sculpted ArrayMesh fisherman silhouette inspired by Cinder Vigil:
/// wide conical woven kasa straw hat, seamless draped robe with crisp vertical cloth folds,
/// contrasting pale front wrap, and subtle boots peeking beneath the hem.
/// </summary>
public static class CloakedTravelerMesh
{
	public static ArrayMesh BuildCloakMesh()
	{
		// Continuous lofted robe from hem (y = 0.10) up to collar (y = 1.42),
		// with natural vertical drapery folds that catch the Fresnel ASCII rim cleanly.
		const int rings = 14;
		const int segs = 24;
		return BuildLoft(rings, segs, (u, angle) =>
		{
			float y = Mathf.Lerp(0.10f, 1.42f, u);
			float baseR = u switch
			{
				< 0.65f => Mathf.Lerp(0.36f, 0.25f, u / 0.65f),
				< 0.88f => Mathf.Lerp(0.25f, 0.24f, (u - 0.65f) / 0.23f),
				_ => Mathf.Lerp(0.24f, 0.14f, (u - 0.88f) / 0.12f),
			};

			float cosA = MathF.Cos(angle);
			float sinA = MathF.Sin(angle);
			float rx = baseR * 1.05f;
			float rz = baseR * 0.90f;
			float backDrape = MathF.Max(0f, -sinA) * (1f - u) * 0.11f;

			float fold = (MathF.Sin(angle * 7f + 0.6f) * 0.030f + MathF.Cos(angle * 11f) * 0.014f) * (1f - u * 0.80f);
			float x = cosA * (rx + fold);
			float z = sinA * (rz + fold) - backDrape;
			return new Vector3(x, y, z);
		});
	}

	public static ArrayMesh BuildKasaHatMesh()
	{
		// Iconic wide conical woven kasa / fisherman's straw hat (Cinder Vigil silhouette).
		// Has a rolled brim edge so the Fresnel rim lights up as a crisp bright ASCII ring.
		const int rings = 14;
		const int segs = 28;
		return BuildLoft(rings, segs, (u, angle) =>
		{
			float r, y;
			if (u < 0.14f)
			{
				// Slight underside lip curving out to the wide iconic kasa brim
				float t = u / 0.14f;
				r = Mathf.Lerp(0.34f, 0.74f, t);
				y = Mathf.Lerp(1.46f, 1.51f, t);
			}
			else if (u < 0.24f)
			{
				// Rolled brim edge (catches strong Fresnel rim!)
				float t = (u - 0.14f) / 0.10f;
				r = Mathf.Lerp(0.74f, 0.72f, t);
				y = Mathf.Lerp(1.51f, 1.57f, t);
			}
			else
			{
				// Graceful wide conical crown tapering to a rounded peak
				float t = (u - 0.24f) / 0.76f;
				r = Mathf.Lerp(0.72f, 0.04f, MathF.Pow(t, 0.85f));
				y = Mathf.Lerp(1.57f, 1.92f, MathF.Sin(t * MathF.PI * 0.5f));
			}

			float cosA = MathF.Cos(angle);
			float sinA = MathF.Sin(angle);
			// Subtle woven organic irregularity on the brim
			float ripple = MathF.Sin(angle * 6f) * 0.008f * (1f - u);
			return new Vector3(cosA * (r + ripple), y, sinA * (r + ripple) * 0.96f);
		});
	}

	public static ArrayMesh BuildFrontShawlMesh()
	{
		// Bright pale draped front vest/shawl (matching the unmistakable luminous torso accent in the reference).
		const int rings = 10;
		const int segs = 14;
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);

		var grid = new Vector3[rings + 1, segs + 1];
		for (int r = 0; r <= rings; r++)
		{
			float u = r / (float)rings;
			float y = Mathf.Lerp(0.56f, 1.33f, u);
			float baseR = Mathf.Lerp(0.305f, 0.175f, u) + MathF.Sin(u * MathF.PI) * 0.03f;
			// Front arc spans roughly +25 deg to +155 deg (centered on +Z front).
			float halfSpan = Mathf.Lerp(0.42f, 0.72f, u);
			for (int s = 0; s <= segs; s++)
			{
				float v = s / (float)segs;
				float a = MathF.PI * 0.5f + (v * 2f - 1f) * halfSpan;
				float fold = MathF.Sin(v * MathF.PI * 3f) * 0.012f * (1f - u * 0.6f);
				grid[r, s] = new Vector3(MathF.Cos(a) * (baseR + fold) * 1.04f, y, MathF.Sin(a) * (baseR + fold) * 0.94f + 0.025f);
			}
		}

		EmitGrid(st, grid, rings, segs, closedU: false);
		st.GenerateNormals();
		return st.Commit();
	}

	public static ArrayMesh BuildHoodMesh()
	{
		// Sculpted deep cowl hood rising from collar (y = 1.28) to pointed curved peak (y = 1.78).
		const int rings = 12;
		const int segs = 20;
		return BuildLoft(rings, segs, (u, angle) =>
		{
			float y = Mathf.Lerp(1.28f, 1.78f, u);
			// Full rounded cowl in the middle, curving softly to a slight pointed hood tip at the back.
			float profile = MathF.Sin(MathF.Pow(u, 0.72f) * MathF.PI * 0.92f);
			float r = 0.06f + profile * 0.21f;
			float cosA = MathF.Cos(angle);
			float sinA = MathF.Sin(angle);
			float backTip = MathF.Pow(u, 1.8f) * 0.14f; // hood tip drapes gently backward (-Z)
			float x = cosA * r * 0.96f;
			float z = sinA * r * 1.08f - backTip;
			return new Vector3(x, y, z);
		});
	}

	private static ArrayMesh BuildLoft(int rings, int segs, Func<float, float, Vector3> eval)
	{
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);

		var grid = new Vector3[rings + 1, segs + 1];
		for (int r = 0; r <= rings; r++)
		{
			float u = r / (float)rings;
			for (int s = 0; s <= segs; s++)
			{
				float angle = (s / (float)segs) * MathF.Tau;
				grid[r, s] = eval(u, angle);
			}
		}

		EmitGrid(st, grid, rings, segs, closedU: true);
		st.GenerateNormals();
		return st.Commit();
	}

	private static void EmitGrid(SurfaceTool st, Vector3[,] grid, int rings, int segs, bool closedU)
	{
		for (int r = 0; r < rings; r++)
		{
			for (int s = 0; s < segs; s++)
			{
				var p00 = grid[r, s];
				var p10 = grid[r + 1, s];
				var p01 = grid[r, s + 1];
				var p11 = grid[r + 1, s + 1];

				// Outward-facing winding
				st.AddVertex(p00);
				st.AddVertex(p01);
				st.AddVertex(p11);

				st.AddVertex(p00);
				st.AddVertex(p11);
				st.AddVertex(p10);
			}
		}
	}
}
