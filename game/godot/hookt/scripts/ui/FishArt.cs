#nullable enable
using System.Collections.Generic;
using System.Text;

namespace Hookt.UI;

/// <summary>
/// Distinct handcrafted multi-line ASCII portraits, dark silhouettes (for undiscovered Bestiary
/// entries and hooked-fish tension previews), and directional mini-sprites for every species.
/// </summary>
public static class FishArt
{
    public sealed record SpeciesVisual(string[] Portrait, string SwimLeft, string SwimRight);

    private static readonly Dictionary<string, SpeciesVisual> Catalog = new()
    {
        // Ashgill: slender, nimble shore minnow
        ["fish_ashgill"] = new(
            [
                "      .---.       ",
                "  ,.-'  o  '-.  /|",
                " <      )))   >< |",
                "  `'-.,___,.-'  \\|",
            ],
            "<°))><",
            "><((°>"
        ),

        // Cinderfin: plump, warm-bellied sunfish with flared dorsal ridge
        ["fish_cinderfin"] = new(
            [
                "     _/^^^\\_      ",
                "   ,'  (o)  `-. /|",
                "  (    (((     X |",
                "   `._     _,-' \\|",
                "      `---'       ",
            ],
            "<º(((><",
            "><)))º>"
        ),

        // Moonscale: tall crescent-finned nocturnal moonfish
        ["fish_moonscale"] = new(
            [
                "       /\\      /| ",
                "    ,-'  `-.  / | ",
                "   (  *  ))) X  | ",
                "    `-.  ,-'  \\ | ",
                "       \\/      \\| ",
            ],
            "<*(((><",
            "><)))*>"
        ),

        // Raindarter: sleek needle-snout squall hunter
        ["fish_raindarter"] = new(
            [
                "         _.-~-._    /|",
                "  <====='  o  ≈ `-.X |",
                "         `-._.-'    \\|",
            ],
            "<≈))><",
            "><((≈>"
        ),

        // Ironcarp: broad, heavy armored deep-water carp with barbels
        ["fish_ironcarp"] = new(
            [
                "     .==#####==.     ",
                "   ,'  (o) #####`-. /|",
                "  ( ~  ###  ###    X |",
                "   `._  ###  ###,-' \\|",
                "      `==#####=='    ",
            ],
            "<#)))><",
            "><(((#>"
        ),

        // Lantern Eel: sinuous midnight trench eel with glowing '*' lure
        ["fish_lantern_eel"] = new(
            [
                "   *  _.---._        ",
                "    \\(o     `-.   _  ",
                "      `---.    `-' \\ ",
                "           `-.____.-'",
            ],
            "*~<º~~~",
            "~~~º>~*"
        ),
    };

    private static readonly SpeciesVisual Fallback = new(
        [
            "    .---.    ",
            "  ,' o   `./|",
            " <   )))   X|",
            "  `._   _,'\\|",
        ],
        "<°)))><",
        "><(((°>"
    );

    public static string GetPortrait(string fishId)
        => string.Join("\n", (Catalog.TryGetValue(fishId, out var v) ? v : Fallback).Portrait);

    /// <summary>
    /// Converts a fish's distinct ASCII portrait into a solid dark silhouette ('▓') preserving
    /// its exact recognizable shape while hiding internal markings & eyes.
    /// </summary>
    public static string GetSilhouette(string fishId)
    {
        var lines = (Catalog.TryGetValue(fishId, out var v) ? v : Fallback).Portrait;
        var sb = new StringBuilder();
        for (int r = 0; r < lines.Length; r++)
        {
            if (r > 0) sb.Append('\n');
            foreach (char ch in lines[r])
                sb.Append(ch == ' ' ? ' ' : '▓');
        }
        return sb.ToString();
    }

    public static string GetSwimSprite(string fishId, bool facingRight)
    {
        var v = Catalog.TryGetValue(fishId, out var found) ? found : Fallback;
        return facingRight ? v.SwimRight : v.SwimLeft;
    }
}
