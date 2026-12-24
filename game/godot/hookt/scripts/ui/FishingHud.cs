#nullable enable
using System.Collections.Generic;
using Godot;
using Hookt.Core.Content;
using Hookt.Gameplay;

namespace Hookt.UI;

/// <summary>
/// Crisp monospace UI drawn over the ASCII & post-processing layers:
///  - Top-left HUD (time, weather, rod, coins, bag count, keybinds)
///  - Bottom-center contextual prompt, cast charge bar, bite alert, Fisch-style reel bar, and catch card
/// </summary>
public partial class FishingHud : Control
{
    private FishingController? _fishing;
    private Render.AsciiView? _view;
    private TitlePauseOverlay? _titlePause;
    private float _uiTime;
    private float _revealAnim;
    private FishingState _lastState = FishingState.Idle;

    private Label _topLeft = null!;
    private Label _perfLabel = null!;
    private Label _prompt = null!;
    private Label _toast = null!;
    private Control _chargePanel = null!;
    private ColorRect _chargeFill = null!;
    private Label _chargeLabel = null!;

    private Control _reelPanel = null!;
    private ColorRect _reelZone = null!;
    private Label _reelFish = null!;
    private ColorRect _reelProgress = null!;
    private Label _reelHeader = null!;

    private PanelContainer _revealCard = null!;
    private Label _revealArt = null!;
    private Label _revealTitle = null!;
    private Label _revealMeta = null!;

    private const float ReelBarPixelWidth = 420f;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        BuildTopLeft();
        BuildPerfLabel();
        BuildBottomPrompts();
        BuildChargeBar();
        BuildReelMinigame();
        BuildRevealCard();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _uiTime += dt;
        _fishing ??= GetTree().GetFirstNodeInGroup("fishing_controller") as FishingController;
        _view ??= GetTree().GetFirstNodeInGroup("ascii_view") as Render.AsciiView;
        _titlePause ??= GetTree().GetFirstNodeInGroup("title_pause_overlay") as TitlePauseOverlay;
        Visible = !(_titlePause?.IsInMainMenu ?? false);
        if (!Visible || _fishing == null || GameSession.Instance == null) return;

        UpdateTopLeft();
        UpdatePerfOverlay();
        UpdateStatePanels(dt);
    }

    private void UpdateTopLeft()
    {
        var g = GameSession.Instance;
        var ctx = g.CurrentContext();
        string baitText = g.CurrentBait is not null
            ? $"{g.CurrentBait.Name} ({g.Profile.BaitCounts.GetValueOrDefault(g.CurrentBait.Id)})"
            : "None";

        _topLeft.Text =
            $" {ctx.TimeOfDay?.ToString().ToUpperInvariant()}  |  {ctx.Weather?.ToString().ToUpperInvariant()}  |  {g.Profile.Coins}c  |  Bag: {g.Profile.Inventory.Count}\n" +
            $" Rod: {g.CurrentRod.Name}   Bait: {baitText}\n" +
            $" WASD move · Hold LMB cast/reel · I bag · B shop · J bestiary";
    }

    private void UpdatePerfOverlay()
    {
        bool show = _view?.ShowPerfOverlay ?? false;
        _perfLabel.Visible = show;
        if (!show) return;
        double fps = Engine.GetFramesPerSecond();
        double ms = fps > 0.1 ? 1000.0 / fps : 0.0;
        var cells = _view!.ViewCells;
        _perfLabel.Text = $"{fps:F0} fps ({ms:F1} ms) · {cells.X}x{cells.Y} cells";
    }

    private void UpdateStatePanels(float dt)
    {
        var st = _fishing!.State;
        if (st == FishingState.Reveal && _lastState != FishingState.Reveal)
            _revealAnim = 0f;
        _lastState = st;

        _toast.Visible = !string.IsNullOrEmpty(_fishing.StatusToast);
        _toast.Text = _fishing.StatusToast;

        _chargePanel.Visible = st == FishingState.Charging;
        _reelPanel.Visible = st == FishingState.Reeling;
        _revealCard.Visible = st == FishingState.Reveal && _fishing.ActiveCatch != null;

        if (st == FishingState.Idle)
        {
            _prompt.Visible = true;
            _prompt.Text = _fishing.CanCastNow
                ? "[ Hold Left Click over water to cast ]"
                : "Walk to the shore or dock and aim over water to fish";
            _prompt.Modulate = _fishing.CanCastNow ? new Color("9ff7ff") : new Color("90a0b8");
        }
        else if (st == FishingState.Waiting)
        {
            _prompt.Visible = true;
            _prompt.Text = "Waiting for a bite...  (Esc to cancel)";
            _prompt.Modulate = new Color("b9c4d8");
        }
        else if (st == FishingState.Biting)
        {
            _prompt.Visible = true;
            _prompt.Text = "!!!  BITE — CLICK TO HOOK  !!!";
            float flash = 0.5f + 0.5f * Mathf.Sin(_uiTime * 18f);
            _prompt.Modulate = new Color("ffd166").Lerp(new Color("fff4cc"), flash);
        }
        else
        {
            _prompt.Visible = false;
        }

        if (st == FishingState.Charging)
        {
            _chargeFill.Size = new Vector2(260f * _fishing.Charge, 14f);
            _chargeFill.Color = _fishing.Charge >= 0.6f ? new Color("7ce8ff") : new Color("8be0a4");
            _chargeLabel.Text = $"CAST  {Mathf.RoundToInt(_fishing.Charge * 100)}%   [{_fishing.ProjectedZone}]";
        }
        else if (st == FishingState.Reeling)
        {
            float zoneW = ReelBarPixelWidth * _fishing.BarWidth;
            float zoneX = ReelBarPixelWidth * _fishing.BarPos - zoneW * 0.5f;
            _reelZone.Position = new Vector2(zoneX, 3f);
            _reelZone.Size = new Vector2(zoneW, 24f);
            _reelZone.Color = _fishing.IsOverlapping ? new Color("7ce8ff", 0.85f) : new Color("c8d2e6", 0.48f);

            float fishX = ReelBarPixelWidth * _fishing.FishPos - 18f;
            _reelFish.Position = new Vector2(fishX, 2f);
            _reelProgress.Size = new Vector2(ReelBarPixelWidth * _fishing.Progress, 8f);
            _reelProgress.Color = _fishing.IsOverlapping ? new Color("7cf59b") : new Color("f08a5d");
            _reelHeader.Text = _fishing.IsOverlapping
                ? "HOLD LEFT CLICK — REELING IN!"
                : "HOLD LEFT CLICK TO KEEP FISH INSIDE ZONE";
        }
        else if (st == FishingState.Reveal && _fishing.ActiveCatch is { } c)
        {
            _revealAnim = Mathf.Min(1f, _revealAnim + dt * 5.5f);
            float ease = 1f - Mathf.Pow(1f - _revealAnim, 3f);
            _revealCard.Modulate = new Color(1f, 1f, 1f, ease);
            float slide = (1f - ease) * 18f;
            _revealCard.OffsetTop = -152 + slide;
            _revealCard.OffsetBottom = -30 + slide;

            string mutPrefix = c.Mutation is not null ? $"{c.Mutation.Name} " : "";
            string badges = (_fishing.LastIsNewSpecies ? " [NEW!]" : "") + (_fishing.LastIsNewRecord && !_fishing.LastIsNewSpecies ? " [RECORD!]" : "");
            _revealArt.Text = c.Fish.Glyph.Char;
            _revealArt.Modulate = new Color(c.Mutation?.Tint ?? c.Fish.Glyph.Color);
            _revealTitle.Text = $"{mutPrefix}{c.Fish.Name}{badges}";
            _revealTitle.Modulate = RarityColor(c.Fish.Rarity);
            _revealMeta.Text = $"{c.Fish.Rarity.ToString().ToUpperInvariant()}  ·  {c.WeightKg:F2} kg  ·  {c.Value} coins";
        }
    }

    private static Color RarityColor(Rarity r) => r switch
    {
        Rarity.Common => new Color("dce4f2"),
        Rarity.Uncommon => new Color("7ce8a0"),
        Rarity.Rare => new Color("6fd3ff"),
        Rarity.Epic => new Color("c58aff"),
        Rarity.Legendary => new Color("ffd166"),
        _ => Colors.White,
    };

    private void BuildTopLeft()
    {
        var panel = MakeDarkPanel();
        panel.Position = new Vector2(14, 14);
        _topLeft = MakeLabel(13, new Color("c9d6eb"));
        panel.AddChild(_topLeft);
        AddChild(panel);
    }

    private void BuildPerfLabel()
    {
        _perfLabel = MakeLabel(12, new Color("8ea4c8", 0.85f));
        _perfLabel.Position = new Vector2(16, 86);
        _perfLabel.Visible = false;
        AddChild(_perfLabel);
    }

    private void BuildBottomPrompts()
    {
        _prompt = MakeLabel(15, new Color("b9c4d8"));
        _prompt.HorizontalAlignment = HorizontalAlignment.Center;
        _prompt.AnchorLeft = 0.5f;
        _prompt.AnchorRight = 0.5f;
        _prompt.AnchorTop = 1f;
        _prompt.AnchorBottom = 1f;
        _prompt.OffsetLeft = -280;
        _prompt.OffsetRight = 280;
        _prompt.OffsetTop = -56;
        _prompt.OffsetBottom = -28;
        AddChild(_prompt);

        _toast = MakeLabel(14, new Color("ffb478"));
        _toast.HorizontalAlignment = HorizontalAlignment.Center;
        _toast.AnchorLeft = 0.5f;
        _toast.AnchorRight = 0.5f;
        _toast.AnchorTop = 1f;
        _toast.AnchorBottom = 1f;
        _toast.OffsetLeft = -240;
        _toast.OffsetRight = 240;
        _toast.OffsetTop = -88;
        _toast.OffsetBottom = -62;
        AddChild(_toast);
    }

    private void BuildChargeBar()
    {
        _chargePanel = new Control
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetLeft = -140,
            OffsetRight = 140,
            OffsetTop = -82,
            OffsetBottom = -26,
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        var bg = new ColorRect { Position = new Vector2(10, 26), Size = new Vector2(260, 14), Color = new Color("0b1020", 0.88f) };
        _chargeFill = new ColorRect { Position = new Vector2(10, 26), Size = new Vector2(0, 14), Color = new Color("8be0a4") };
        // Deep-zone threshold tick at 60%.
        var tick = new ColorRect { Position = new Vector2(10 + 260 * 0.6f, 24), Size = new Vector2(2, 18), Color = new Color("ffd166") };
        _chargeLabel = MakeLabel(13, new Color("dce8ff"));
        _chargeLabel.Position = new Vector2(10, 2);
        _chargePanel.AddChild(bg);
        _chargePanel.AddChild(_chargeFill);
        _chargePanel.AddChild(tick);
        _chargePanel.AddChild(_chargeLabel);
        AddChild(_chargePanel);
    }

    private void BuildReelMinigame()
    {
        _reelPanel = new Control
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetLeft = -ReelBarPixelWidth * 0.5f - 12f,
            OffsetRight = ReelBarPixelWidth * 0.5f + 12f,
            OffsetTop = -108,
            OffsetBottom = -22,
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore,
        };

        var outer = new ColorRect
        {
            Size = new Vector2(ReelBarPixelWidth + 24f, 82f),
            Color = new Color("060a16", 0.88f),
        };
        _reelPanel.AddChild(outer);

        _reelHeader = MakeLabel(12, new Color("9fb4d8"));
        _reelHeader.Position = new Vector2(12, 6);
        _reelPanel.AddChild(_reelHeader);

        var track = new Control { Position = new Vector2(12, 26), Size = new Vector2(ReelBarPixelWidth, 30) };
        track.AddChild(new ColorRect { Size = new Vector2(ReelBarPixelWidth, 30), Color = new Color("131d36") });
        _reelZone = new ColorRect { Size = new Vector2(100, 24), Position = new Vector2(0, 3), Color = new Color("7ce8ff", 0.7f) };
        track.AddChild(_reelZone);

        _reelFish = MakeLabel(16, new Color("ffd166"));
        _reelFish.Text = "<><";
        track.AddChild(_reelFish);
        _reelPanel.AddChild(track);

        var progBg = new ColorRect { Position = new Vector2(12, 64), Size = new Vector2(ReelBarPixelWidth, 8), Color = new Color("152036") };
        _reelProgress = new ColorRect { Position = new Vector2(12, 64), Size = new Vector2(100, 8), Color = new Color("7cf59b") };
        _reelPanel.AddChild(progBg);
        _reelPanel.AddChild(_reelProgress);

        AddChild(_reelPanel);
    }

    private void BuildRevealCard()
    {
        _revealCard = MakeDarkPanel();
        _revealCard.AnchorLeft = 0.5f;
        _revealCard.AnchorRight = 0.5f;
        _revealCard.AnchorTop = 1f;
        _revealCard.AnchorBottom = 1f;
        _revealCard.OffsetLeft = -190;
        _revealCard.OffsetRight = 190;
        _revealCard.OffsetTop = -152;
        _revealCard.OffsetBottom = -30;
        _revealCard.Visible = false;

        var vbox = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _revealArt = MakeLabel(24, Colors.White);
        _revealArt.HorizontalAlignment = HorizontalAlignment.Center;
        _revealTitle = MakeLabel(16, Colors.White);
        _revealTitle.HorizontalAlignment = HorizontalAlignment.Center;
        _revealMeta = MakeLabel(13, new Color("b9c4d8"));
        _revealMeta.HorizontalAlignment = HorizontalAlignment.Center;
        vbox.AddChild(_revealArt);
        vbox.AddChild(_revealTitle);
        vbox.AddChild(_revealMeta);
        _revealCard.AddChild(vbox);
        AddChild(_revealCard);
    }

    private static PanelContainer MakeDarkPanel()
    {
        var style = new StyleBoxFlat
        {
            BgColor = new Color("050816", 0.84f),
            BorderColor = new Color("6e85b0", 0.35f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
            ContentMarginTop = 8,
            ContentMarginBottom = 8,
        };
        var p = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        p.AddThemeStyleboxOverride("panel", style);
        return p;
    }

    private static Label MakeLabel(int fontSize, Color color)
    {
        var l = new Label { MouseFilter = MouseFilterEnum.Ignore };
        l.AddThemeFontSizeOverride("font_size", fontSize);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }
}
