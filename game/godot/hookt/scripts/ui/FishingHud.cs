#nullable enable
using System.Collections.Generic;
using Godot;
using Hookt.Core.Stats;
using Hookt.Gameplay;

namespace Hookt.UI;

/// <summary>
/// Crisp monospace ASCII HUD drawn over the renderer & post-processing layers:
///  - Compact top-left status strip (time, weather, coins, equipped rod & bait)
///  - Contextual prompts, cast charge bar, Fisch-style reel bar, and catch reveal card
///    positioned cleanly above the bottom 1-9 Hotbar.
/// </summary>
public partial class FishingHud : Control
{
    private FishingController? _fishing;
    private PlayerController? _player;
    private Render.AsciiView? _view;
    private TitlePauseOverlay? _titlePause;
    private float _uiTime;
    private float _revealAnim;
    private FishingState _lastState = FishingState.Idle;
    private string _currentLandmark = "";
    private float _landmarkTimer;

    private Label _statusLine1 = null!;
    private Label _statusLine2 = null!;
    private Label _landmarkLabel = null!;
    private Label _perfLabel = null!;
    private Label _prompt = null!;
    private Label _toast = null!;

    private PanelContainer _chargePanel = null!;
    private ColorRect _chargeFill = null!;
    private Label _chargeLabel = null!;

    private PanelContainer _reelPanel = null!;
    private ColorRect _reelZone = null!;
    private Label _reelFish = null!;
    private ColorRect _reelProgress = null!;
    private Label _reelHeader = null!;

    private PanelContainer _revealCard = null!;
    private Label _revealArt = null!;
    private Label _revealTitle = null!;
    private Label _revealMeta = null!;

    private const float ReelBarPixelWidth = 420f;
    private const float HotbarClearance = 88f;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        BuildTopLeft();
        BuildLandmarkBanner();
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
        _player ??= GetTree().GetFirstNodeInGroup("player") as PlayerController;
        _view ??= GetTree().GetFirstNodeInGroup("ascii_view") as Render.AsciiView;
        _titlePause ??= GetTree().GetFirstNodeInGroup("title_pause_overlay") as TitlePauseOverlay;
        Visible = !(_titlePause?.IsInMainMenu ?? false);
        if (!Visible || _fishing == null || GameSession.Instance == null) return;

        UpdateTopLeft();
        UpdateLandmark(dt);
        UpdatePerfOverlay();
        UpdateStatePanels(dt);
    }

    private void UpdateLandmark(float dt)
    {
        if (_player != null)
        {
            var p = _player.GlobalPosition;
            string area = p switch
            {
                { X: > 17.5f } => "EAST ISLET",
                { X: > 8.0f, Z: < -4.0f } => "CLIFF OVERLOOK",
                { X: < -10.5f, Z: > 1.5f } => "SHELTERED COVE",
                { X: < -4.5f, Z: < -6.5f } => "PINE GROVE",
                { Z: > 10.5f } => "SOUTH PIER",
                _ => "CAMPFIRE MEADOW",
            };
            if (area != _currentLandmark)
            {
                _currentLandmark = area;
                _landmarkLabel.Text = $"—  {area}  —";
                _landmarkTimer = 2.6f;
            }
        }

        if (_landmarkTimer > 0f)
        {
            _landmarkTimer -= dt;
            float alpha = Mathf.Clamp(_landmarkTimer, 0f, 1f);
            _landmarkLabel.Visible = true;
            _landmarkLabel.Modulate = new Color(1f, 1f, 1f, alpha);
        }
        else
        {
            _landmarkLabel.Visible = false;
        }
    }

    private void UpdateTopLeft()
    {
        var g = GameSession.Instance;
        var ctx = g.CurrentContext();
        string todIcon = ctx.TimeOfDay switch
        {
            TimeOfDay.Day => "*",
            TimeOfDay.Dawn => "~",
            TimeOfDay.Dusk => "~",
            _ => ")",
        };
        string weatherIcon = ctx.Weather == Weather.Rain ? "//" : "·";
        string baitText = g.CurrentBait is not null
            ? $"{g.CurrentBait.Name} x{g.Profile.BaitCounts.GetValueOrDefault(g.CurrentBait.Id)}"
            : "None";

        _statusLine1.Text = $"{todIcon} {ctx.TimeOfDay?.ToString().ToUpperInvariant()}   {weatherIcon} {ctx.Weather?.ToString().ToUpperInvariant()}   |   {g.Profile.Coins}c";
        _statusLine2.Text = $"/| {g.CurrentRod.Name}   ·   Bait: {baitText}";
    }

    private void UpdatePerfOverlay()
    {
        bool show = _view?.ShowPerfOverlay ?? false;
        _perfLabel.Visible = show;
        if (!show) return;
        double fps = Engine.GetFramesPerSecond();
        double ms = fps > 0.1 ? 1000.0 / fps : 0.0;
        var cells = _view!.ViewCells;
        _perfLabel.Text = $"{fps:F0} fps ({ms:F1} ms) · {cells.X}x{cells.Y}";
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
                : "Walk to shore, dock, or cliff edge and aim over water";
            _prompt.Modulate = _fishing.CanCastNow ? UiTheme.AccentCyan : UiTheme.TextMuted;
        }
        else if (st == FishingState.Waiting)
        {
            _prompt.Visible = true;
            _prompt.Text = "Waiting for a bite...  [Esc cancel]";
            _prompt.Modulate = UiTheme.TextSecondary;
        }
        else if (st == FishingState.Biting)
        {
            _prompt.Visible = true;
            _prompt.Text = "!!!  BITE — CLICK TO HOOK  !!!";
            float flash = 0.5f + 0.5f * Mathf.Sin(_uiTime * 18f);
            _prompt.Modulate = UiTheme.AccentGold.Lerp(new Color("fff6d6"), flash);
        }
        else
        {
            _prompt.Visible = false;
        }

        if (st == FishingState.Charging)
        {
            _chargeFill.Size = new Vector2(260f * _fishing.Charge, 12f);
            string zone = _fishing.ProjectedZone;
            _chargeFill.Color = zone == "DEEP" ? UiTheme.AccentCyan : zone == "COVE" ? new Color("64f0d8") : UiTheme.AccentMint;
            _chargeLabel.Text = $"CAST {Mathf.RoundToInt(_fishing.Charge * 100),3}%   [{zone}]";
        }
        else if (st == FishingState.Reeling)
        {
            float zoneW = ReelBarPixelWidth * _fishing.BarWidth;
            float zoneX = ReelBarPixelWidth * _fishing.BarPos - zoneW * 0.5f;
            _reelZone.Position = new Vector2(zoneX, 3f);
            _reelZone.Size = new Vector2(zoneW, 24f);
            _reelZone.Color = _fishing.IsOverlapping ? new Color("7ce8ff", 0.85f) : new Color("c8d2e6", 0.45f);

            float fishX = ReelBarPixelWidth * _fishing.FishPos - 18f;
            _reelFish.Position = new Vector2(fishX, 2f);
            _reelProgress.Size = new Vector2(ReelBarPixelWidth * _fishing.Progress, 8f);
            _reelProgress.Color = _fishing.IsOverlapping ? UiTheme.AccentMint : UiTheme.AccentCoral;
            _reelHeader.Text = _fishing.IsOverlapping
                ? "HOLD LMB — REELING IN!"
                : "HOLD LMB TO KEEP FISH INSIDE ZONE";
        }
        else if (st == FishingState.Reveal && _fishing.ActiveCatch is { } c)
        {
            _revealAnim = Mathf.Min(1f, _revealAnim + dt * 5.5f);
            float ease = 1f - Mathf.Pow(1f - _revealAnim, 3f);
            _revealCard.Modulate = new Color(1f, 1f, 1f, ease);
            float slide = (1f - ease) * 16f;
            _revealCard.OffsetTop = -(HotbarClearance + 132f) + slide;
            _revealCard.OffsetBottom = -(HotbarClearance + 12f) + slide;

            var rCol = UiTheme.RarityColor(c.Fish.Rarity);
            _revealCard.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(UiTheme.BgDeep, rCol, padX: 18, padY: 12));

            string mutPrefix = c.Mutation is not null ? $"{c.Mutation.Name} " : "";
            string badges = (_fishing.LastIsNewSpecies ? " [NEW!]" : "") + (_fishing.LastIsNewRecord && !_fishing.LastIsNewSpecies ? " [RECORD!]" : "");
            _revealArt.Text = c.Fish.Glyph.Char;
            _revealArt.Modulate = new Color(c.Mutation?.Tint ?? c.Fish.Glyph.Color);
            _revealTitle.Text = $"{mutPrefix}{c.Fish.Name}{badges}";
            _revealTitle.Modulate = rCol;
            _revealMeta.Text = $"{c.Fish.Rarity.ToString().ToUpperInvariant()}  ·  {c.WeightKg:F2} kg  ·  +{c.Value}c";
        }
    }

    private void BuildTopLeft()
    {
        var panel = UiTheme.MakePanel(UiTheme.BorderMuted, padX: 12, padY: 8, deep: true);
        panel.Position = new Vector2(14, 14);
        var v = new VBoxContainer();
        v.AddThemeConstantOverride("separation", 3);
        _statusLine1 = UiTheme.MakeLabel("", 13, UiTheme.TextPrimary);
        _statusLine2 = UiTheme.MakeLabel("", 12, UiTheme.TextSecondary);
        v.AddChild(_statusLine1);
        v.AddChild(_statusLine2);
        panel.AddChild(v);
        AddChild(panel);
    }

    private void BuildLandmarkBanner()
    {
        _landmarkLabel = UiTheme.MakeLabel("", 13, UiTheme.AccentCyan);
        _landmarkLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _landmarkLabel.AnchorLeft = 0.5f;
        _landmarkLabel.AnchorRight = 0.5f;
        _landmarkLabel.AnchorTop = 0f;
        _landmarkLabel.AnchorBottom = 0f;
        _landmarkLabel.OffsetLeft = -180;
        _landmarkLabel.OffsetRight = 180;
        _landmarkLabel.OffsetTop = 18;
        _landmarkLabel.OffsetBottom = 42;
        _landmarkLabel.Visible = false;
        AddChild(_landmarkLabel);
    }

    private void BuildPerfLabel()
    {
        _perfLabel = UiTheme.MakeLabel("", 11, UiTheme.TextMuted);
        _perfLabel.Position = new Vector2(16, 74);
        _perfLabel.Visible = false;
        AddChild(_perfLabel);
    }

    private void BuildBottomPrompts()
    {
        _prompt = UiTheme.MakeLabel("", 14, UiTheme.TextSecondary);
        _prompt.HorizontalAlignment = HorizontalAlignment.Center;
        _prompt.AnchorLeft = 0.5f;
        _prompt.AnchorRight = 0.5f;
        _prompt.AnchorTop = 1f;
        _prompt.AnchorBottom = 1f;
        _prompt.OffsetLeft = -300;
        _prompt.OffsetRight = 300;
        _prompt.OffsetTop = -(HotbarClearance + 28);
        _prompt.OffsetBottom = -(HotbarClearance + 2);
        AddChild(_prompt);

        _toast = UiTheme.MakeLabel("", 13, UiTheme.AccentGold);
        _toast.HorizontalAlignment = HorizontalAlignment.Center;
        _toast.AnchorLeft = 0.5f;
        _toast.AnchorRight = 0.5f;
        _toast.AnchorTop = 1f;
        _toast.AnchorBottom = 1f;
        _toast.OffsetLeft = -260;
        _toast.OffsetRight = 260;
        _toast.OffsetTop = -(HotbarClearance + 54);
        _toast.OffsetBottom = -(HotbarClearance + 30);
        AddChild(_toast);
    }

    private void BuildChargeBar()
    {
        _chargePanel = UiTheme.MakePanel(UiTheme.BorderAccent, padX: 12, padY: 8, deep: true);
        _chargePanel.AnchorLeft = 0.5f;
        _chargePanel.AnchorRight = 0.5f;
        _chargePanel.AnchorTop = 1f;
        _chargePanel.AnchorBottom = 1f;
        _chargePanel.OffsetLeft = -142;
        _chargePanel.OffsetRight = 142;
        _chargePanel.OffsetTop = -(HotbarClearance + 60);
        _chargePanel.OffsetBottom = -(HotbarClearance + 8);
        _chargePanel.Visible = false;

        var v = new VBoxContainer();
        v.AddThemeConstantOverride("separation", 6);
        _chargeLabel = UiTheme.MakeLabel("CAST", 12, UiTheme.TextPrimary);
        v.AddChild(_chargeLabel);

        var track = new Control { CustomMinimumSize = new Vector2(260, 12), MouseFilter = MouseFilterEnum.Ignore };
        track.AddChild(new ColorRect { Size = new Vector2(260, 12), Color = new Color("0f1a33"), MouseFilter = MouseFilterEnum.Ignore });
        _chargeFill = new ColorRect { Size = new Vector2(0, 12), Color = UiTheme.AccentMint, MouseFilter = MouseFilterEnum.Ignore };
        var tick = new ColorRect { Position = new Vector2(260 * 0.6f, -2), Size = new Vector2(2, 16), Color = UiTheme.AccentGold, MouseFilter = MouseFilterEnum.Ignore };
        track.AddChild(_chargeFill);
        track.AddChild(tick);
        v.AddChild(track);

        _chargePanel.AddChild(v);
        AddChild(_chargePanel);
    }

    private void BuildReelMinigame()
    {
        _reelPanel = UiTheme.MakePanel(UiTheme.BorderAccent, padX: 12, padY: 10, deep: true);
        _reelPanel.AnchorLeft = 0.5f;
        _reelPanel.AnchorRight = 0.5f;
        _reelPanel.AnchorTop = 1f;
        _reelPanel.AnchorBottom = 1f;
        _reelPanel.OffsetLeft = -ReelBarPixelWidth * 0.5f - 14f;
        _reelPanel.OffsetRight = ReelBarPixelWidth * 0.5f + 14f;
        _reelPanel.OffsetTop = -(HotbarClearance + 94);
        _reelPanel.OffsetBottom = -(HotbarClearance + 8);
        _reelPanel.Visible = false;

        var v = new VBoxContainer();
        v.AddThemeConstantOverride("separation", 6);

        _reelHeader = UiTheme.MakeLabel("HOLD LMB TO KEEP FISH INSIDE ZONE", 11, UiTheme.TextSecondary);
        v.AddChild(_reelHeader);

        var track = new Control { CustomMinimumSize = new Vector2(ReelBarPixelWidth, 30), MouseFilter = MouseFilterEnum.Ignore };
        track.AddChild(new ColorRect { Size = new Vector2(ReelBarPixelWidth, 30), Color = new Color("101b33"), MouseFilter = MouseFilterEnum.Ignore });
        _reelZone = new ColorRect { Size = new Vector2(100, 24), Position = new Vector2(0, 3), Color = new Color("7ce8ff", 0.7f), MouseFilter = MouseFilterEnum.Ignore };
        track.AddChild(_reelZone);

        _reelFish = UiTheme.MakeLabel("<><", 15, UiTheme.AccentGold);
        track.AddChild(_reelFish);
        v.AddChild(track);

        var progTrack = new Control { CustomMinimumSize = new Vector2(ReelBarPixelWidth, 8), MouseFilter = MouseFilterEnum.Ignore };
        progTrack.AddChild(new ColorRect { Size = new Vector2(ReelBarPixelWidth, 8), Color = new Color("121e36"), MouseFilter = MouseFilterEnum.Ignore });
        _reelProgress = new ColorRect { Size = new Vector2(100, 8), Color = UiTheme.AccentMint, MouseFilter = MouseFilterEnum.Ignore };
        progTrack.AddChild(_reelProgress);
        v.AddChild(progTrack);

        _reelPanel.AddChild(v);
        AddChild(_reelPanel);
    }

    private void BuildRevealCard()
    {
        _revealCard = UiTheme.MakePanel(UiTheme.BorderGold, padX: 18, padY: 12, deep: true);
        _revealCard.AnchorLeft = 0.5f;
        _revealCard.AnchorRight = 0.5f;
        _revealCard.AnchorTop = 1f;
        _revealCard.AnchorBottom = 1f;
        _revealCard.OffsetLeft = -200;
        _revealCard.OffsetRight = 200;
        _revealCard.OffsetTop = -(HotbarClearance + 132);
        _revealCard.OffsetBottom = -(HotbarClearance + 12);
        _revealCard.Visible = false;

        var vbox = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        vbox.AddThemeConstantOverride("separation", 4);
        _revealArt = UiTheme.MakeLabel("", 26, Colors.White);
        _revealArt.HorizontalAlignment = HorizontalAlignment.Center;
        _revealTitle = UiTheme.MakeLabel("", 15, Colors.White);
        _revealTitle.HorizontalAlignment = HorizontalAlignment.Center;
        _revealMeta = UiTheme.MakeLabel("", 12, UiTheme.TextSecondary);
        _revealMeta.HorizontalAlignment = HorizontalAlignment.Center;
        vbox.AddChild(_revealArt);
        vbox.AddChild(_revealTitle);
        vbox.AddChild(UiTheme.MakeDivider());
        vbox.AddChild(_revealMeta);
        _revealCard.AddChild(vbox);
        AddChild(_revealCard);
    }
}
