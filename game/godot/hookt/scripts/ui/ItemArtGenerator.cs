#nullable enable
using System;
using System.Collections.Generic;
using Godot;

namespace Hookt.UI;

/// <summary>
/// Generates distinct, high-detail 2D illustrations for every Fish species, Rod, and Bait
/// on UNIFORM aspect-ratio canvases so all icons align cleanly and fish sizes are visually
/// relative to one another (auto-overridable via res://assets/icons/<id>.png).
/// Wraps each preview in a live fine-ASCII shader (ui_ascii_sprite.gdshader).
/// </summary>
public static class ItemArtGenerator
{
    private const int FishCanvasW = 160;
    private const int FishCanvasH = 104;
    private const int RodCanvasW = 128;
    private const int RodCanvasH = 192;
    private const int BaitCanvasSize = 96;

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

        // All fish share the exact 160x104 canvas so their relative sizes are visually faithful:
        // Ashgill (small minnow) < Cinderfin (plump sunfish) < Raindarter (sleek pike) < Moonscale (tall) < Ironcarp (massive) / Lantern Eel (long).
        var img = id switch
        {
            "fish_ashgill" => PaintFish(0.22f, 0.11f, new Color("d2be96"), new Color("8c7b5c"), FishShape.Minnow),
            "fish_cinderfin" => PaintFish(0.26f, 0.22f, new Color("e57e4c"), new Color("f7c068"), FishShape.Sunfish),
            "fish_kelp_perch" => PaintFish(0.25f, 0.17f, new Color("4ea864"), new Color("9ef0a4"), FishShape.Sunfish),
            "fish_sand_flounder" => PaintFish(0.32f, 0.26f, new Color("bda680"), new Color("e8d9be"), FishShape.Moonfish),
            "fish_moonscale" => PaintFish(0.25f, 0.30f, new Color("96c4f8"), new Color("e4f3ff"), FishShape.Moonfish),
            "fish_amber_bream" => PaintFish(0.28f, 0.24f, new Color("d99848"), new Color("ffe09e"), FishShape.Carp),
            "fish_tide_trout" => PaintFish(0.31f, 0.14f, new Color("74c4b8"), new Color("f0b4c2"), FishShape.Minnow),
            "fish_reed_pike" => PaintFish(0.39f, 0.11f, new Color("6a944e"), new Color("b8db98"), FishShape.Pike),
            "fish_raindarter" => PaintFish(0.36f, 0.12f, new Color("54cce8"), new Color("b4f6ff"), FishShape.Pike),
            "fish_coral_snapper" => PaintFish(0.30f, 0.21f, new Color("e8584a"), new Color("ffaca0"), FishShape.Sunfish),
            "fish_mist_salmon" => PaintFish(0.35f, 0.17f, new Color("c87688"), new Color("e8dce6"), FishShape.Minnow),
            "fish_ironcarp" => PaintFish(0.37f, 0.28f, new Color("8394b5"), new Color("c2cfe6"), FishShape.Carp),
            "fish_dusk_barracuda" => PaintFish(0.42f, 0.10f, new Color("8c76d4"), new Color("e0d4ff"), FishShape.Pike),
            "fish_cliff_grouper" => PaintFish(0.40f, 0.31f, new Color("5e786b"), new Color("a4bfb0"), FishShape.Carp),
            "fish_lantern_eel" => PaintEel(new Color("425e7d"), new Color("ffd166")),
            "fish_aurora_koi" => PaintFish(0.36f, 0.23f, new Color("4ce8d2"), new Color("ffd875"), FishShape.Moonfish),
            "fish_basalt_crab" => PaintFish(0.28f, 0.25f, new Color("746282"), new Color("c2a8d4"), FishShape.Sunfish),
            "fish_ember_ray" => PaintFish(0.38f, 0.30f, new Color("d9603b"), new Color("ffb86c"), FishShape.Moonfish),
            "fish_void_oarfish" => PaintEel(new Color("583c8c"), new Color("7cf7ff")),
            var r when r.StartsWith("rod_") => PaintRod(id),
            var b when b.StartsWith("bait_") => PaintBait(id),
            var bb when bb.StartsWith("bobber_") => PaintBobber(id),
            var ln when ln.StartsWith("lantern_") => PaintLantern(id),
            _ => PaintFish(0.26f, 0.16f, new Color("9fb8d8"), new Color("dceeff"), FishShape.Minnow),
        };

        var tex = ImageTexture.CreateFromImage(img);
        Cache[id] = tex;
        return tex;
    }

    private enum FishShape { Minnow, Sunfish, Moonfish, Pike, Carp }

    private static Image PaintFish(float bodyRx, float bodyRy, Color bodyCol, Color accentCol, FishShape shape)
    {
        int w = FishCanvasW, h = FishCanvasH;
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        img.Fill(Colors.Transparent);

        float cx = w * 0.45f;
        float cy = h * 0.52f;
        float rx = w * bodyRx;
        float ry = h * bodyRy;

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float nx = (x - cx) / rx;
                float ny = (y - cy) / ry;

                float taper = nx > 0f ? 1f - nx * 0.26f : 1f + nx * 0.16f;
                float bodyDist = nx * nx + (ny / MathF.Max(0.22f, taper)) * (ny / MathF.Max(0.22f, taper));
                bool inBody = bodyDist <= 1.0f;

                // Forked tail fin scaled relative to body size
                float tailLen = rx * (shape == FishShape.Moonfish ? 0.62f : 0.55f);
                float tx = (x - (cx + rx * 0.78f)) / tailLen;
                float ty = MathF.Abs(y - cy) / (ry * (shape == FishShape.Moonfish ? 1.38f : 0.96f));
                bool inTail = tx >= 0f && tx <= 1.0f && ty <= tx * 1.12f + 0.14f && !(tx > 0.58f && ty < (tx - 0.58f) * 1.35f);

                // Dorsal fin
                float dx = (x - (cx + rx * 0.04f)) / (rx * (shape is FishShape.Sunfish or FishShape.Carp ? 0.68f : 0.44f));
                float dy = (cy - ry * 0.78f - y) / (ry * (shape == FishShape.Moonfish ? 0.98f : 0.54f));
                bool inDorsal = dx >= -0.7f && dx <= 0.85f && dy >= 0f && dy <= (1f - MathF.Abs(dx - 0.1f) * 0.92f);

                // Ventral / pelvic fin
                float vx = (x - (cx + rx * 0.12f)) / (rx * 0.36f);
                float vy = (y - (cy + ry * 0.76f)) / (ry * (shape == FishShape.Moonfish ? 0.88f : 0.44f));
                bool inVentral = vx >= -0.6f && vx <= 0.8f && vy >= 0f && vy <= (1f - MathF.Abs(vx) * 0.98f);

                if (!inBody && !inTail && !inDorsal && !inVentral) continue;

                // Sculpted dorsal-to-belly shading + fin rays + scale/stripe markings
                float shade = 0.58f + 0.42f * (1f - Math.Clamp((y - (cy - ry)) / (2f * ry), 0f, 1f));
                Color c = inBody
                    ? bodyCol.Lerp(accentCol, Math.Clamp(ny * 0.55f + 0.25f, 0f, 0.72f))
                    : accentCol * (0.78f + 0.18f * MathF.Sin((x + y) * 0.45f));

                // Gill curve & subtle lateral line on body
                if (inBody)
                {
                    float gillDist = MathF.Abs(nx + 0.32f - ny * ny * 0.22f);
                    if (gillDist < 0.05f && MathF.Abs(ny) < 0.62f)
                        c *= 0.65f;
                    if (shape == FishShape.Carp && MathF.Sin(nx * 16f) > 0.5f)
                        c = c.Lerp(accentCol, 0.42f);
                    if (shape == FishShape.Pike && MathF.Sin(nx * 20f + ny * 6f) > 0.6f)
                        c = c.Lerp(accentCol, 0.48f);
                    if (shape == FishShape.Sunfish && MathF.Sin(nx * 14f) > 0.62f)
                        c = c.Lerp(accentCol, 0.38f);
                }

                // Crisp eye + specular glint on left head
                float eyeR = MathF.Max(3.2f, ry * 0.22f);
                float ex = x - (cx - rx * 0.56f);
                float ey = y - (cy - ry * 0.16f);
                float ed = MathF.Sqrt(ex * ex + ey * ey);
                if (ed < eyeR)
                    c = ed < eyeR * 0.52f ? new Color("0a0f1c") : new Color("fff6dc");

                img.SetPixel(x, y, new Color(c.R * shade, c.G * shade, c.B * shade, 1f));
            }
        }
        return img;
    }

    private static Image PaintEel(Color bodyCol, Color glowCol)
    {
        int w = FishCanvasW, h = FishCanvasH;
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        img.Fill(Colors.Transparent);

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float u = (x - 22f) / (w - 38f);
                if (u >= -0.05f && u <= 1.05f)
                {
                    float spineY = h * 0.52f + MathF.Sin(u * MathF.Tau * 1.15f) * (h * 0.22f);
                    float thickness = (h * 0.125f) * (1f - u * 0.58f);
                    float d = MathF.Abs(y - spineY);
                    if (d <= thickness)
                    {
                        float shade = 0.62f + 0.38f * (1f - d / MathF.Max(1f, thickness));
                        Color c = bodyCol.Lerp(glowCol, (1f - d / MathF.Max(1f, thickness)) * 0.30f);
                        if (MathF.Sin(u * 28f) > 0.76f && d < thickness * 0.45f)
                            c = glowCol;
                        img.SetPixel(x, y, new Color(c.R * shade, c.G * shade, c.B * shade, 1f));
                    }
                }

                // Glowing lantern lure dangling ahead of the eel's head
                float lx = x - 15f;
                float ly = y - (h * 0.34f);
                float ld = MathF.Sqrt(lx * lx + ly * ly);
                if (ld < 9.5f)
                {
                    float g = 1f - ld / 9.5f;
                    img.SetPixel(x, y, new Color(glowCol.R, glowCol.G, glowCol.B, Math.Clamp(g * 1.5f, 0f, 1f)));
                }
            }
        }
        return img;
    }

    private static Image PaintRod(string id)
    {
        int w = RodCanvasW, h = RodCanvasH;
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        img.Fill(Colors.Transparent);

        (Color shaft, Color accent) = id switch
        {
            "rod_cedar" => (new Color("c4844c"), new Color("f7ce78")),
            "rod_tidecaller" => (new Color("58ccff"), new Color("e6faff")),
            _ => (new Color("997450"), new Color("d6c096")), // driftwood
        };

        for (int y = 10; y < h - 10; y++)
        {
            float t = (y - 10f) / (h - 20f); // 0 = tip top-right, 1 = handle bottom-left
            float cx = Mathf.Lerp(w * 0.76f, w * 0.26f, t);
            float halfW = Mathf.Lerp(2.2f, 5.8f, t * t);

            for (int x = 0; x < w; x++)
            {
                float dx = MathF.Abs(x - cx);
                if (dx <= halfW)
                {
                    Color c = t > 0.78f ? accent * 0.85f : shaft;
                    if (t < 0.08f) c = accent;
                    if (MathF.Abs((t * 8f) % 1f - 0.5f) < 0.06f) c = accent;
                    float shade = 0.68f + 0.32f * (1f - dx / MathF.Max(1f, halfW));
                    img.SetPixel(x, y, new Color(c.R * shade, c.G * shade, c.B * shade, 1f));
                }
            }

            // Spinning reel housing near handle
            if (t > 0.66f && t < 0.80f)
            {
                float rx = cx + 10f;
                float ry = h * 0.73f;
                for (int x = 0; x < w; x++)
                {
                    float d = MathF.Sqrt((x - rx) * (x - rx) + (y - ry) * (y - ry));
                    if (d < 11f)
                        img.SetPixel(x, y, d < 5f ? accent : shaft * 0.78f);
                }
            }
        }
        return img;
    }

    private static Image PaintBait(string id)
    {
        int w = BaitCanvasSize, h = BaitCanvasSize;
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        img.Fill(Colors.Transparent);

        Color primary = id.Contains("lure") ? new Color("7ce8ff") : id.Contains("glow") ? new Color("ffd166") : new Color("e68c7c");
        Color secondary = id.Contains("lure") ? new Color("f5b864") : new Color("b05c50");

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float dx = (x - w * 0.5f) / (w * 0.30f);
                float dy = (y - h * 0.5f) / (h * 0.30f);
                float r = MathF.Sqrt(dx * dx + dy * dy);
                if (r <= 1.0f && r >= (id.Contains("worm") ? 0.35f : 0.0f))
                {
                    float shade = 0.68f + 0.32f * (1f - r);
                    Color c = ((x + y) / 7) % 2 == 0 ? primary : secondary;
                    img.SetPixel(x, y, new Color(c.R * shade, c.G * shade, c.B * shade, 1f));
                }
            }
        }
        return img;
    }

    private static Image PaintBobber(string id)
    {
        var def = Hookt.Core.Economy.GearCatalog.FindBobber(id);
        Color topCol = new(def.PrimaryHex);
        Color botCol = new(def.AccentHex);
        int s = BaitCanvasSize;
        var img = Image.CreateEmpty(s, s, false, Image.Format.Rgba8);
        img.Fill(Colors.Transparent);
        float cx = s * 0.5f, cy = s * 0.54f, r = s * 0.28f;

        for (int y = 0; y < s; y++)
        for (int x = 0; x < s; x++)
        {
            float dx = x - cx, dy = y - cy;
            float d = MathF.Sqrt(dx * dx + dy * dy);
            // Stem at top of bobber
            if (MathF.Abs(dx) <= 3.5f && y >= cy - r - 18 && y <= cy - r + 2)
            {
                img.SetPixel(x, y, botCol * 0.88f);
                continue;
            }
            if (d > r) continue;
            float nz = MathF.Sqrt(MathF.Max(0f, 1f - (d / r) * (d / r)));
            float lit = 0.45f + 0.55f * Math.Clamp(nz * 0.75f - dx / r * 0.35f - dy / r * 0.35f, 0f, 1f);
            Color baseC = dy < 0f ? topCol : botCol;
            if (MathF.Abs(dy) < 2.2f) baseC = new Color("242b38");
            img.SetPixel(x, y, baseC * lit);
        }
        return img;
    }

    private static Image PaintLantern(string id)
    {
        var def = Hookt.Core.Economy.GearCatalog.FindLantern(id);
        Color glowCol = def.LightEnergy > 0f ? new Color(def.LightHex) : new Color("607088");
        Color frameCol = new("4a5468");
        int s = BaitCanvasSize;
        var img = Image.CreateEmpty(s, s, false, Image.Format.Rgba8);
        img.Fill(Colors.Transparent);
        float cx = s * 0.5f;

        for (int y = 0; y < s; y++)
        for (int x = 0; x < s; x++)
        {
            float dx = MathF.Abs(x - cx);
            // Handle ring
            if (y >= 12 && y <= 24 && MathF.Abs(MathF.Sqrt((x - cx) * (x - cx) + (y - 22) * (y - 22)) - 9f) < 2.2f)
            {
                img.SetPixel(x, y, frameCol * 1.2f);
                continue;
            }
            // Cap & base
            if ((y >= 24 && y <= 32 && dx <= 16f + (y - 24) * 0.8f) || (y >= 70 && y <= 78 && dx <= 20f))
            {
                img.SetPixel(x, y, frameCol);
                continue;
            }
            // Glass lantern body
            if (y > 32 && y < 70 && dx <= 18f)
            {
                bool rib = dx > 14.5f || dx < 1.8f;
                float core = 1f - MathF.Sqrt((x - cx) * (x - cx) + (y - 51) * (y - 51)) / 24f;
                Color c = rib ? frameCol * 0.9f : glowCol * (0.55f + 0.65f * Math.Clamp(core, 0f, 1f));
                img.SetPixel(x, y, c);
            }
        }
        return img;
    }
}
