#nullable enable
using System;
using Godot;
using Hookt.Core.Content;

namespace Hookt.UI;

/// <summary>
/// Shared monospace ASCII/terminal visual theme used across HUD, Hotbar, Drawers, Main Menu,
/// Pause, and Settings so every screen shares one cohesive look.
/// </summary>
public static class UiTheme
{
    public static readonly Color BgDeep = new("050814", 0.92f);
    public static readonly Color BgPanel = new("080e1f", 0.88f);
    public static readonly Color BgSlot = new("0b1328", 0.88f);
    public static readonly Color BgSlotHover = new("152642", 0.94f);
    public static readonly Color BgSlotActive = new("133047", 0.95f);

    public static readonly Color BorderMuted = new("455e8a", 0.48f);
    public static readonly Color BorderAccent = new("7ce8ff", 0.82f);
    public static readonly Color BorderGold = new("ffd166", 0.82f);

    public static readonly Color TextPrimary = new("e6f0ff");
    public static readonly Color TextSecondary = new("a8bddc");
    public static readonly Color TextMuted = new("6f84a8");
    public static readonly Color AccentCyan = new("8cf2ff");
    public static readonly Color AccentGold = new("ffd166");
    public static readonly Color AccentMint = new("7cf5a8");
    public static readonly Color AccentCoral = new("ff9366");

    private static SystemFont? _monoFont;

    public static Font MonoFont => _monoFont ??= new SystemFont
    {
        FontNames = ["JetBrains Mono", "SF Mono", "Menlo", "Fira Code", "Consolas", "Courier New", "monospace"],
        Antialiasing = TextServer.FontAntialiasing.Gray,
        SubpixelPositioning = TextServer.SubpixelPositioning.Auto,
    };

    public static StyleBoxFlat MakeBox(Color bg, Color border, int padX = 12, int padY = 8, int borderW = 1, int radius = 2) => new()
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
        p.AddThemeStyleboxOverride("panel", MakeBox(deep ? BgDeep : BgPanel, border ?? BorderMuted, padX, padY));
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
        b.AddThemeColorOverride("font_color", accent ? TextPrimary : TextSecondary);
        b.AddThemeColorOverride("font_hover_color", Colors.White);
        b.AddThemeStyleboxOverride("normal", MakeBox(accent ? BgSlotActive : BgSlot, accent ? BorderAccent : BorderMuted, padX, padY));
        b.AddThemeStyleboxOverride("hover", MakeBox(BgSlotHover, BorderAccent, padX, padY));
        b.AddThemeStyleboxOverride("pressed", MakeBox(BgSlotActive, AccentCyan, padX, padY));
        b.Pressed += () =>
        {
            AudioManager.Instance?.PlaySfx("ui_click", volumeDb: -6f);
            onClick();
        };
        return b;
    }

    public static ColorRect MakeDivider(Color? color = null) => new()
    {
        CustomMinimumSize = new Vector2(0, 1),
        Color = color ?? new Color("455e8a", 0.35f),
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    public static Color RarityColor(Rarity r) => r switch
    {
        Rarity.Common => new Color("dce4f2"),
        Rarity.Uncommon => new Color("7ce8a0"),
        Rarity.Rare => new Color("6fd3ff"),
        Rarity.Epic => new Color("c58aff"),
        Rarity.Legendary => new Color("ffd166"),
        _ => Colors.White,
    };
}
