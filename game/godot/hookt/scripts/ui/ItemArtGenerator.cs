#nullable enable
using System;
using System.Collections.Generic;
using Godot;

namespace Hookt.UI;

/// <summary>
/// Generates distinct, recognizable 2D silhouette/painted textures for every Fish species,
/// Fishing Rod, and Bait (auto-overridable by placing PNGs in res://assets/icons/<id>.png),
/// and wraps them in a live ASCII-overlay ShaderMaterial (ui_ascii_sprite.gdshader).
/// </summary>
public static class ItemArtGenerator
{
    private static readonly Dictionary<string, Texture2D> Cache = new();
    private static Shader? _asciiShader;
    private static Texture2D? _atlas;

    public static TextureRect MakeAsciiPreview(string id, Vector2 minSize, Vector2 gridCells, bool silhouette = false, Color? tint = null)
    {
        var tex = GetTexture(id);
        _asciiShader ??= GD.Load<Shader>("res://render/shaders/ui_ascii_sprite.gdshader");
        _atlas ??= GD.Load<Texture2D>("res://render/glyph_atlas.png");

        var mat = new ShaderMaterial { Shader = _asciiShader };
        mat.SetShaderParameter("atlas", _atlas);
        mat.SetShaderParameter("grid_cells", gridCells);
        mat.SetShaderParameter("silhouette_mode", silhouette);
        mat.SetShaderParameter("tint_color", tint ?? Colors.White);

        return new TextureRect
        {
            Texture = tex,
            Material = mat,
            CustomMinimumSize = minSize,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
    }

    public static Texture2D GetTexture(string id)
    {
        if (Cache.TryGetValue(id, out var existing)) return existing;

        string pngPath = $"res://assets/icons/{id}.png";
        if (ResourceLoader.Exists(pngPath))
        {
            var loaded = GD.Load<Texture2D>(pngPath);
            Cache[id] = loaded;
            return loaded;
        }

        var img = id switch
        {
            "fish_ashgill" => PaintFish(96, 56, 0.34f, 0.17f, new Color("c9b38a"), new Color("7d6f55"), FishShape.Minnow),
            "fish_cinderfin" => PaintFish(96, 64, 0.31f, 0.28f, new Color("e07b4a"), new Color("f4b860"), FishShape.Sunfish),
            "fish_moonscale" => PaintFish(96, 72, 0.27f, 0.36f, new Color("96c2f7"), new Color("dceeff"), FishShape.Moonfish),
            "fish_raindarter" => PaintFish(104, 48, 0.39f, 0.13f, new Color("55cbe6"), new Color("a6f2ff"), FishShape.Pike),
            "fish_ironcarp" => PaintFish(104, 68, 0.36f, 0.28f, new Color("7f8fae"), new Color("b0bdd6"), FishShape.Carp),
            "fish_lantern_eel" => PaintEel(104, 64, new Color("3f5a78"), new Color("ffd166")),
            var r when r.StartsWith("rod_") => PaintRod(id),
            var b when b.StartsWith("bait_") => PaintBait(id),
            _ => PaintFish(96, 56, 0.32f, 0.20f, new Color("9fb8d8"), new Color("dceeff"), FishShape.Minnow),
        };

        var tex = ImageTexture.CreateFromImage(img);
        Cache[id] = tex;
        return tex;
    }

    private enum FishShape { Minnow, Sunfish, Moonfish, Pike, Carp }

    private static Image PaintFish(int w, int h, float bodyRx, float bodyRy, Color bodyCol, Color accentCol, FishShape shape)
    {
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        img.Fill(Colors.Transparent);

        float cx = w * 0.44f;
        float cy = h * 0.52f;
        float rx = w * bodyRx;
        float ry = h * bodyRy;

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float nx = (x - cx) / rx;
                float ny = (y - cy) / ry;

                // Main sculpted fish body (slightly pointed nose on left, tapering toward tail on right).
                float taper = nx > 0f ? 1f - nx * 0.28f : 1f + nx * 0.15f;
                float bodyDist = nx * nx + (ny / MathF.Max(0.25f, taper)) * (ny / MathF.Max(0.25f, taper));
                bool inBody = bodyDist <= 1.0f;

                // Tail fin on the right side (x > cx + rx * 0.72)
                float tx = (x - (cx + rx * 0.78f)) / (w * 0.22f);
                float ty = MathF.Abs(y - cy) / (ry * (shape == FishShape.Moonfish ? 1.35f : 0.95f));
                bool inTail = tx >= 0f && tx <= 1.0f && ty <= tx * 1.1f + 0.14f && !(tx > 0.62f && ty < (tx - 0.62f) * 1.3f);

                // Dorsal fin on top
                float dx = (x - (cx + rx * 0.05f)) / (rx * (shape == FishShape.Sunfish || shape == FishShape.Carp ? 0.65f : 0.42f));
                float dy = (cy - ry * 0.80f - y) / (ry * (shape == FishShape.Moonfish ? 0.95f : 0.55f));
                bool inDorsal = dx >= -0.7f && dx <= 0.85f && dy >= 0f && dy <= (1f - MathF.Abs(dx - 0.1f) * 0.95f);

                // Ventral fin on bottom
                float vx = (x - (cx + rx * 0.12f)) / (rx * 0.36f);
                float vy = (y - (cy + ry * 0.78f)) / (ry * (shape == FishShape.Moonfish ? 0.88f : 0.42f));
                bool inVentral = vx >= -0.6f && vx <= 0.8f && vy >= 0f && vy <= (1f - MathF.Abs(vx) * 1.0f);

                if (!inBody && !inTail && !inDorsal && !inVentral) continue;

                // 3D-like top-to-bottom shading + belly highlight + stripe pattern.
                float shade = 0.62f + 0.38f * (1f - Math.Clamp((y - (cy - ry)) / (2f * ry), 0f, 1f));
                Color c = inBody ? bodyCol.Lerp(accentCol, Math.Clamp(ny * 0.5f + 0.25f, 0f, 0.65f)) : accentCol * 0.85f;

                if (inBody && shape == FishShape.Carp && MathF.Sin(nx * 14f) > 0.55f)
                    c = c.Lerp(accentCol, 0.4f);
                if (inBody && shape == FishShape.Pike && MathF.Sin(nx * 18f + ny * 6f) > 0.65f)
                    c = c.Lerp(accentCol, 0.45f);

                // Crisp eye on left-front head.
                float ex = x - (cx - rx * 0.58f);
                float ey = y - (cy - ry * 0.18f);
                float ed = ex * ex + ey * ey;
                if (ed < 11f)
                    c = ed < 4f ? new Color("0b101c") : new Color("fff6dc");

                img.SetPixel(x, y, new Color(c.R * shade, c.G * shade, c.B * shade, 1f));
            }
        }
        return img;
    }

    private static Image PaintEel(int w, int h, Color bodyCol, Color glowCol)
    {
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        img.Fill(Colors.Transparent);

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float u = (x - 16f) / (w - 28f);
                if (u < -0.05f || u > 1.05f) continue;

                float spineY = h * 0.52f + MathF.Sin(u * MathF.Tau * 1.15f) * (h * 0.20f);
                float thickness = (h * 0.14f) * (1f - u * 0.55f);
                float d = MathF.Abs(y - spineY);
                if (d <= thickness)
                {
                    float shade = 0.65f + 0.35f * (1f - d / MathF.Max(1f, thickness));
                    Color c = bodyCol.Lerp(glowCol, (1f - d / MathF.Max(1f, thickness)) * 0.32f);
                    // Glowing spots along the eel's body
                    if (MathF.Sin(u * 26f) > 0.78f && d < thickness * 0.45f)
                        c = glowCol;
                    img.SetPixel(x, y, new Color(c.R * shade, c.G * shade, c.B * shade, 1f));
                }

                // Glowing lantern lure dangling ahead of the eel's head!
                float lx = x - 11f;
                float ly = y - (h * 0.34f);
                float ld = MathF.Sqrt(lx * lx + ly * ly);
                if (ld < 6.5f)
                {
                    float g = 1f - ld / 6.5f;
                    img.SetPixel(x, y, new Color(glowCol.R, glowCol.G, glowCol.B, Math.Clamp(g * 1.4f, 0f, 1f)));
                }
            }
        }
        return img;
    }

    private static Image PaintRod(string id)
    {
        int w = 72, h = 140;
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        img.Fill(Colors.Transparent);

        (Color shaft, Color accent) = id switch
        {
            "rod_cedar" => (new Color("b87b48"), new Color("f0c674")),
            "rod_tidecaller" => (new Color("58c8ff"), new Color("e2f8ff")),
            _ => (new Color("8f6d4c"), new Color("c9b38a")), // driftwood
        };

        for (int y = 6; y < h - 6; y++)
        {
            float t = (y - 6f) / (h - 12f); // 0 = tip top-right, 1 = handle bottom-left
            float cx = Mathf.Lerp(w * 0.78f, w * 0.24f, t);
            float halfW = Mathf.Lerp(1.6f, 4.2f, t * t);

            for (int x = 0; x < w; x++)
            {
                float dx = MathF.Abs(x - cx);
                if (dx <= halfW)
                {
                    Color c = t > 0.78f ? accent * 0.8f : shaft;
                    if (t < 0.08f) c = accent;
                    // Wrapping rings along rod
                    if (MathF.Abs((t * 7f) % 1f - 0.5f) < 0.06f) c = accent;
                    float shade = 0.72f + 0.28f * (1f - dx / MathF.Max(1f, halfW));
                    img.SetPixel(x, y, new Color(c.R * shade, c.G * shade, c.B * shade, 1f));
                }
            }

            // Fishing reel spool near handle
            if (t > 0.68f && t < 0.80f)
            {
                float rx = cx + 6f;
                float ry = h * 0.74f;
                for (int x = 0; x < w; x++)
                {
                    float d = MathF.Sqrt((x - rx) * (x - rx) + (y - ry) * (y - ry));
                    if (d < 7.5f)
                        img.SetPixel(x, y, d < 3.5f ? accent : shaft * 0.75f);
                }
            }
        }
        return img;
    }

    private static Image PaintBait(string id)
    {
        int w = 64, h = 64;
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        img.Fill(Colors.Transparent);

        Color primary = id.Contains("lure") ? new Color("7ce8ff") : id.Contains("glow") ? new Color("ffd166") : new Color("e08a7a");
        Color secondary = id.Contains("lure") ? new Color("f5b864") : new Color("b05c50");

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float dx = (x - w * 0.5f) / (w * 0.28f);
                float dy = (y - h * 0.5f) / (h * 0.28f);
                float r = MathF.Sqrt(dx * dx + dy * dy);
                if (r <= 1.0f && r >= (id.Contains("worm") ? 0.35f : 0.0f))
                {
                    float shade = 0.68f + 0.32f * (1f - r);
                    Color c = ((x + y) / 6) % 2 == 0 ? primary : secondary;
                    img.SetPixel(x, y, new Color(c.R * shade, c.G * shade, c.B * shade, 1f));
                }
            }
        }
        return img;
    }
}
