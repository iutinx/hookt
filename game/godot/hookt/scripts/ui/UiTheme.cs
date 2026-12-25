#nullable enable
using System;
using Godot;
using Hookt.Core.Content;

namespace Hookt.UI;

/// <summary>
/// Handcrafted Nautical ASCII Field-Journal & Nocturnal Sanctuary UI theme.
/// Uses deep ink-navy surfaces, warm lantern-amber highlights, sea-glass teal accents,
/// and Unicode box-drawing / wave ornaments across every screen.
/// </summary>
public static class UiTheme
{
    public static readonly Color BgDeep = new("050912", 0.94f);
    public static readonly Color BgPanel = new("080f1d", 0.90f);
    public static readonly Color BgCard = new("0b1526", 0.92f);
    public static readonly Color BgSlot = new("0a1324", 0.90f);
    public static readonly Color BgSlotHover = new("152840", 0.96f);
    public static readonly Color BgSlotActive = new("112f3d", 0.96f);

    public static readonly Color BorderMuted = new("354f70", 0.55f);
    public static readonly Color BorderAccent = new("5ee6d0", 0.85f);   // sea-glass teal
    public static readonly Color BorderAmber = new("f5b864", 0.85f);    // warm lantern amber
    public static readonly Color BorderGold = new("ffd166", 0.88f);

    public static readonly Color TextPrimary = new("eaf2ff");
    public static readonly Color TextSecondary = new("9db6d4");
    public static readonly Color TextMuted = new("60799c");
    public static readonly Color AccentCyan = new("6ff2e0");
    public static readonly Color AccentAmber = new("f5b864");
    public static readonly Color AccentGold = new("ffd166");
    public static readonly Color AccentMint = new("7cf5a8");
    public static readonly Color AccentCoral = new("ff825c");
    public static readonly Color SilhouetteDim = new("243852");

    private static SystemFont? _monoFont;

    public static Font MonoFont => _monoFont ??= new SystemFont
    {
        FontNames = ["JetBrains Mono", "SF Mono", "Menlo", "Fira Code", "Consolas", "Courier New", "monospace"],
        Antialiasing = TextServer.FontAntialiasing.Gray,
        SubpixelPositioning = TextServer.SubpixelPositioning.Auto,
    };

    public static StyleBoxFlat MakeBox(Color bg, Color border, int padX = 12, int padY = 8, int borderW = 1, int radius = 0) => new()
    {
        BgColor = bg,
        BorderColor = border,
        BorderWidthLeft = borderW,
        BorderWidthTop = borderW,
        BorderWidthRight = borderW,
        BorderWidthBottom = borderW,
        CornerRadiusTopLeft = radius,
        CornerRadiusTopRight = radius,
        CornerRadiusBottomLeft = radius,
        CornerRadiusBottomRight = radius,
        ContentMarginLeft = padX,
        ContentMarginRight = padX,
        ContentMarginTop = padY,
        ContentMarginBottom = padY,
    };

    public static PanelContainer MakePanel(Color? border = null, int padX = 14, int padY = 10, bool deep = false)
    {
        var p = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        p.AddThemeStyleboxOverride("panel", MakeBox(deep ? BgDeep : BgPanel, border ?? BorderMuted, padX, padY, borderW: 1, radius: 0));
        return p;
    }

    public static Label MakeLabel(string text, int fontSize, Color color)
    {
        var l = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
        l.AddThemeFontOverride("font", MonoFont);
        l.AddThemeFontSizeOverride("font_size", fontSize);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }

    public static Button MakeButton(string text, Action onClick, bool accent = false, int fontSize = 13, int padX = 12, int padY = 6)
    {
        var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.None };
        b.AddThemeFontOverride("font", MonoFont);
        b.AddThemeFontSizeOverride("font_size", fontSize);
        b.AddThemeColorOverride("font_color", accent ? AccentAmber : TextSecondary);
        b.AddThemeColorOverride("font_hover_color", Colors.White);
        b.AddThemeStyleboxOverride("normal", MakeBox(accent ? BgSlotActive : BgSlot, accent ? BorderAmber : BorderMuted, padX, padY));
        b.AddThemeStyleboxOverride("hover", MakeBox(BgSlotHover, BorderAccent, padX, padY));
        b.AddThemeStyleboxOverride("pressed", MakeBox(BgSlotActive, AccentCyan, padX, padY));
        b.Pressed += () =>
        {
            AudioManager.Instance?.PlaySfx("ui_click", volumeDb: -6f);
            onClick();
        };
        return b;
    }

    public static Label MakeWaveRule(int width = 36, Color? color = null)
    {
        string rule = "├" + new string('─', Math.Max(2, width - 2)) + "┤";
        var l = MakeLabel(rule, 11, color ?? new Color("3c5a7a", 0.65f));
        l.HorizontalAlignment = HorizontalAlignment.Center;
        return l;
    }

    public static ColorRect MakeDivider(Color? color = null) => new()
    {
        CustomMinimumSize = new Vector2(0, 1),
        Color = color ?? new Color("45688a", 0.42f),
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    public static Color RarityColor(Rarity r) => r switch
    {
        Rarity.Common => new Color("dce4f2"),
        Rarity.Uncommon => new Color("7cf5a8"),
        Rarity.Rare => new Color("66dcff"),
        Rarity.Epic => new Color("c78cff"),
        Rarity.Legendary => new Color("ffd166"),
        _ => Colors.White,
    };

    public static string RarityTag(Rarity r) => r switch
    {
        Rarity.Common => "[COMMON]",
        Rarity.Uncommon => "[UNCOMMON]",
        Rarity.Rare => "[RARE]",
        Rarity.Epic => "[EPIC]",
        Rarity.Legendary => "★ LEGENDARY ★",
        _ => "",
    };
}
