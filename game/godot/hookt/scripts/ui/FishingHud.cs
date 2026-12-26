#nullable enable
using System;
using System.Collections.Generic;
using Godot;
using Hookt.Core.Stats;
using Hookt.Gameplay;

namespace Hookt.UI;

/// <summary>
/// Thematic Nautical ASCII Field-Journal HUD:
///  - Top-left Tide & Tackle panel with warm lantern-amber & sea-glass teal accents
///  - Top-center fading Landmark banner
///  - Thematic ASCII Cast Power gauge with deep-zone threshold marker
///  - Redesigned Rod Reel Minigame: spinning ASCII reel spool, hooked-fish dark silhouette
///    preview, wave-textured catch track with directional fish sprite, and segmented ASCII gauge
///  - Full multi-line ASCII Portrait Catch Reveal card
/// </summary>
public partial class FishingHud : Control
{
    private FishingController? _fishing;
    private PlayerController? _player;
    private Render.AsciiView? _view;
    private TitlePauseOverlay? _titlePause;
    private float _uiTime;
    private float _reelSpin;
    private float _revealAnim;
    private FishingState _lastState = FishingState.Idle;
    private string _currentLandmark = "";
    private float _landmarkTimer;
    private bool _fishFacingRight = true;

    private Label _statusIcons = null!;
    private Label _statusMeta = null!;
    private Label _statusLevel = null!;
    private Label _statusCoins = null!;
    private PanelContainer _questTrackerPanel = null!;
    private Label _questTrackerTitle = null!;
    private Label _questTrackerObj = null!;
    private PanelContainer _eventBanner = null!;
    private Label _eventBannerLabel = null!;
    private Label _landmarkLabel = null!;
    private Label _perfLabel = null!;
    private Label _prompt = null!;
    private Label _toast = null!;

    // Thematic ASCII Cast Charge panel
    private PanelContainer _chargePanel = null!;
    private Label _chargeHeader = null!;
    private Label _chargeBarAscii = null!;

    // Redesigned Thematic Rod Reel Minigame
    private PanelContainer _reelPanel = null!;
    private TextureRect _reelSilhouetteArt = null!;
    private ShaderMaterial _reelSilhouetteMat = null!;
    private Label _reelTopRow = null!;
    private Label _reelWaveBg = null!;
    private ColorRect _reelZone = null!;
    private Label _reelZoneCapL = null!;
    private Label _reelZoneCapR = null!;
    private Label _reelFish = null!;
    private Label _reelProgressAscii = null!;

    // Full ASCII-Shaded Picture Catch Reveal Card
    private PanelContainer _revealCard = null!;
    private Label _revealBadge = null!;
    private TextureRect _revealArtTex = null!;
    private ShaderMaterial _revealArtMat = null!;
    private Label _revealTitle = null!;
    private Label _revealMeta = null!;

    private const float ReelTrackWidth = 460f;
    private const float HotbarClearance = 92f;
    private static readonly string[] SpoolFrames = ["[/]", "[-]", "[\\]", "[|]"];

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        BuildTopLeft();
        BuildQuestTracker();
        BuildEventBanner();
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
        if (_fishing != null && !GodotObject.IsInstanceValid(_fishing)) _fishing = null;
        if (_player != null && !GodotObject.IsInstanceValid(_player)) _player = null;
        _fishing ??= GetTree().GetFirstNodeInGroup("fishing_controller") as FishingController;
        _player ??= GetTree().GetFirstNodeInGroup("player") as PlayerController;
        _view ??= GetTree().GetFirstNodeInGroup("ascii_view") as Render.AsciiView;
        _titlePause ??= GetTree().GetFirstNodeInGroup("title_pause_overlay") as TitlePauseOverlay;
        Visible = !(_titlePause?.IsInMainMenu ?? false);
        if (!Visible || _fishing == null || GameSession.Instance == null) return;

        UpdateTopLeft();
        UpdateQuestTracker();
        UpdateEventBanner();
        UpdateLandmark(dt);
        UpdatePerfOverlay();
        UpdateStatePanels(dt);
    }

    private void UpdateTopLeft()
    {
        var g = GameSession.Instance;
        var ctx = g.CurrentContext();
        string todIcon = ctx.TimeOfDay switch
        {
            TimeOfDay.Day => "☀",
            TimeOfDay.Dawn => "◐",
            TimeOfDay.Dusk => "◑",
            _ => "☾",
        };
        string weatherIcon = ctx.Weather == Weather.Rain ? "☁///" : "≈≈";
        string baitText = g.CurrentBait is not null
            ? $"{g.CurrentBait.Name} x{g.Profile.BaitCounts.GetValueOrDefault(g.CurrentBait.Id)}"
            : "No Bait";

        string enchPrefix = g.CurrentEnchant is not null ? $"★ {g.CurrentEnchant.Name} " : "";
        _statusIcons.Text = $"★  {weatherIcon}  {todIcon}";
        _statusMeta.Text = $"{enchPrefix}{g.CurrentRod.Name} · {baitText}";
        _statusLevel.Text = $"Level {g.Profile.Level}  ·  {g.Profile.Xp}/{g.Profile.XpToNextLevel} XP";
        _statusCoins.Text = $"{g.Profile.Coins:N0} C$";
    }

    private void UpdateQuestTracker()
    {
        var g = GameSession.Instance;
        var q = Hookt.Core.Economy.QuestCatalog.Find(g.Profile.TrackedQuestId);
        if (q == null)
        {
            _questTrackerPanel.Visible = false;
            return;
        }
        var qp = g.Profile.GetQuestProgress(q.Id);
        if (qp.Claimed)
        {
            _questTrackerPanel.Visible = false;
            return;
        }
        bool ready = g.Profile.IsQuestReadyToClaim(q);
        _questTrackerPanel.Visible = true;
        _questTrackerTitle.Text = ready ? $"★ {q.Title} (READY!)" : $"◈ {q.Title}";
        _questTrackerTitle.AddThemeColorOverride("font_color", ready ? UiTheme.AccentGold : UiTheme.AccentCyan);
        string prog = q.Kind == Hookt.Core.Economy.QuestObjectiveKind.CatchMinWeightKg
            ? $"{qp.Current:F1}/{q.TargetValue:F1} kg"
            : $"{Mathf.FloorToInt((float)qp.Current)}/{Mathf.RoundToInt((float)q.TargetValue)}";
        _questTrackerObj.Text = ready
            ? "Press [Q] to claim reward!"
            : $"{q.ObjectiveText} ({prog})";
        _questTrackerObj.AddThemeColorOverride("font_color", ready ? UiTheme.AccentMint : UiTheme.TextSecondary);
    }

    private void UpdateLandmark(float dt)
    {
        if (_player != null)
        {
            var p = _player.GlobalPosition;
            var atoll = PlayerController.ObsidianAtollCenter;
            float distAtoll = new Vector2(p.X - atoll.X, p.Z - atoll.Z).Length();
            float distStarter = new Vector2(p.X, p.Z).Length();

            string area;
            if (_player.IsInBoat && distAtoll > 21f && distStarter > 23f)
            {
                area = "OPEN SEA";
            }
            else if (distAtoll < 28f)
            {
                var rel = p - atoll;
                area = rel.X < -10.5f ? "ATOLL LANDING PIER"
                    : rel.X > 6.5f ? "LIGHTHOUSE PROMONTORY"
                    : "OBSIDIAN CALDERA";
            }
            else
            {
                area = p switch
                {
                    { X: > 17.5f } => "EAST ISLET",
                    { X: > 8.0f, Z: < -4.0f } => "CLIFF OVERLOOK",
                    { X: < -10.5f, Z: > 1.5f } => "SHELTERED COVE",
                    { X: < -4.5f, Z: < -6.5f } => "PINE GROVE",
                    { Z: > 10.5f } => "SOUTH PIER",
                    _ => "CAMPFIRE MEADOW",
                };
            }
            if (area != _currentLandmark)
            {
                _currentLandmark = area;
                _landmarkLabel.Text = $"≈  {area}  ≈";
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
        _toast.Text = $"· {_fishing.StatusToast} ·";

        _chargePanel.Visible = st == FishingState.Charging;
        _reelPanel.Visible = st == FishingState.Reeling;
        _revealCard.Visible = st == FishingState.Reveal && _fishing.ActiveCatch != null;

        if (st == FishingState.Idle)
        {
            var dlg = GetTree().GetFirstNodeInGroup("dialogue_overlay") as DialogueOverlay;
            if (dlg?.IsOpen ?? false)
            {
                _prompt.Visible = false;
            }
            else if (_player is { IsInBoat: true, BoardedBoat: { } activeBoat })
            {
                _prompt.Visible = true;
                if (activeBoat.CanDisembarkNow)
                {
                    _prompt.Text = "⛵  [Click shore or press E to Disembark]  ·  Click water to sail  ⛵";
                    _prompt.Modulate = UiTheme.AccentGold;
                }
                else
                {
                    var p = _player.GlobalPosition;
                    var atoll = PlayerController.ObsidianAtollCenter;
                    float dAtoll = new Vector2(atoll.X - p.X, atoll.Z - p.Z).Length();
                    float dStarter = new Vector2(-p.X, -p.Z).Length();
                    bool headToAtoll = dAtoll > 18f && (dStarter < dAtoll + 6f);
                    Vector3 dest = headToAtoll ? atoll : Vector3.Zero;
                    string destName = headToAtoll ? "Obsidian Atoll" : "Starter Isle";
                    float distM = Mathf.Round(new Vector2(dest.X - p.X, dest.Z - p.Z).Length());
                    string bearing = FormatCompassBearing(dest.X - p.X, dest.Z - p.Z);
                    _prompt.Text = $"⛵  Click water to sail  ·  {destName} {bearing} ({distM:F0}m)  ⛵";
                    _prompt.Modulate = UiTheme.AccentCyan;
                }
            }
            else
            {
                BoatController? nearBoat = null;
                foreach (Node n in GetTree().GetNodesInGroup("boats"))
                    if (n is BoatController { IsPlayerInRange: true } bc) { nearBoat = bc; break; }

                World.NpcProp? nearNpc = null;
                foreach (Node n in GetTree().GetNodesInGroup("npcs"))
                    if (n is World.NpcProp { IsPlayerInRange: true } npc) { nearNpc = npc; break; }

                if (nearBoat != null)
                {
                    _prompt.Visible = true;
                    _prompt.Text = "⛵  [Click Rowboat or press E to Board]  ⛵";
                    _prompt.Modulate = UiTheme.AccentCyan;
                }
                else if (nearNpc != null)
                {
                    _prompt.Visible = true;
                    _prompt.Text = $"◈  [Click or press E] Talk to {nearNpc.DisplayName}  ◈";
                    _prompt.Modulate = UiTheme.AccentGold;
                }
                else
                {
                    _prompt.Visible = true;
                    _prompt.Text = _fishing.CanCastNow
                        ? "≈  [Click land to walk · Hold LMB over water to cast]  ≈"
                        : "Click land to walk to shore, pier, or Rowboat";
                    _prompt.Modulate = _fishing.CanCastNow ? UiTheme.AccentCyan : UiTheme.TextMuted;
                }
            }
        }
        else if (st == FishingState.Waiting)
        {
            _prompt.Visible = true;
            int dots = (int)(_uiTime * 2.2f) % 4;
            _prompt.Text = $"≈  Line cast{new string('.', dots),-3}  [Esc reel back]";
            _prompt.Modulate = UiTheme.TextSecondary;
        }
        else if (st == FishingState.Biting)
        {
            _prompt.Visible = true;
            _prompt.Text = "╔══  !!!  BITE ON THE LINE — CLICK TO HOOK  !!!  ══╗";
            float flash = 0.5f + 0.5f * Mathf.Sin(_uiTime * 20f);
            _prompt.Modulate = UiTheme.AccentAmber.Lerp(new Color("fff8dc"), flash);
        }
        else
        {
            _prompt.Visible = false;
        }

        if (st == FishingState.Charging)
        {
            string zone = _fishing.ProjectedZone;
            Color zCol = zone == "DEEP" ? UiTheme.AccentCyan : zone == "COVE" ? new Color("64f0d8") : UiTheme.AccentMint;
            int totalSegs = 24;
            int filled = Mathf.Clamp(Mathf.RoundToInt(_fishing.Charge * totalSegs), 0, totalSegs);
            string bar = "[" + new string('█', filled) + new string('░', totalSegs - filled) + "]";
            _chargeHeader.Text = $"╔═ CAST POWER {Mathf.RoundToInt(_fishing.Charge * 100),3}%   ·   ZONE: {zone} ═╗";
            _chargeBarAscii.Text = $"{bar}";
            _chargeBarAscii.AddThemeColorOverride("font_color", zCol);
        }
        else if (st == FishingState.Reeling)
        {
            bool overlap = _fishing.IsOverlapping;
            _reelSpin += dt * (overlap ? 16f : 6f);
            string spool = SpoolFrames[(int)_reelSpin % SpoolFrames.Length];
            string tensionState = overlap ? "REELING!" : "HOLD LMB";

            // Show dark ASCII-shaded silhouette of the hooked species!
            if (_fishing.ActiveCatch is { } hooked)
            {
                _reelSilhouetteArt.Texture = ItemArtGenerator.GetTexture(hooked.Fish.Id);
                _reelSilhouetteMat.SetShaderParameter("silhouette_color", overlap ? new Color("1c3a4f") : new Color("0f1b2c"));
                if (Mathf.Abs(_fishing.FishVelocity) > 0.06f)
                    _fishFacingRight = _fishing.FishVelocity > 0f;
                _reelFish.Text = FishArt.GetSwimSprite(hooked.Fish.Id, _fishFacingRight);
            }

            _reelTopRow.Text = $"{spool}  REELING   ·   {tensionState,-10}   ·   {Mathf.RoundToInt(_fishing.Progress * 100),3}%";
            _reelTopRow.AddThemeColorOverride("font_color", overlap ? UiTheme.AccentCyan : UiTheme.AccentAmber);

            // Animated ASCII water wave backdrop inside the reel track.
            int waveShift = (int)(_uiTime * 8f) % 4;
            _reelWaveBg.Text = BuildWaveStrip(waveShift, 52);

            float zoneW = ReelTrackWidth * _fishing.BarWidth;
            float zoneX = ReelTrackWidth * _fishing.BarPos - zoneW * 0.5f;
            _reelZone.Position = new Vector2(zoneX, 3f);
            _reelZone.Size = new Vector2(zoneW, 28f);
            _reelZone.Color = overlap ? new Color("4be0c8", 0.36f) : new Color("9db6d4", 0.16f);

            _reelZoneCapL.Position = new Vector2(zoneX - 2f, 5f);
            _reelZoneCapR.Position = new Vector2(zoneX + zoneW - 8f, 5f);
            Color capCol = overlap ? UiTheme.AccentCyan : UiTheme.TextMuted;
            _reelZoneCapL.AddThemeColorOverride("font_color", capCol);
            _reelZoneCapR.AddThemeColorOverride("font_color", capCol);

            float fishX = Mathf.Clamp(ReelTrackWidth * _fishing.FishPos - 26f, 0f, ReelTrackWidth - 52f);
            _reelFish.Position = new Vector2(fishX, 6f);
            _reelFish.AddThemeColorOverride("font_color", overlap ? UiTheme.AccentGold : UiTheme.AccentCoral);

            // Segmented ASCII Catch Progress gauge
            int segs = 34;
            int fill = Mathf.Clamp(Mathf.RoundToInt(_fishing.Progress * segs), 0, segs);
            _reelProgressAscii.Text = $"CATCH  [{new string('█', fill)}{new string('░', segs - fill)}]";
            Color pCol = _fishing.Progress > 0.78f ? UiTheme.AccentGold
                : overlap ? UiTheme.AccentMint : UiTheme.AccentCoral;
            _reelProgressAscii.AddThemeColorOverride("font_color", pCol);
        }
        else if (st == FishingState.Reveal && _fishing.ActiveCatch is { } c)
        {
            _revealAnim = Mathf.Min(1f, _revealAnim + dt * 5.5f);
            float ease = 1f - Mathf.Pow(1f - _revealAnim, 3f);
            _revealCard.Modulate = new Color(1f, 1f, 1f, ease);
            float slide = (1f - ease) * 16f;
            _revealCard.OffsetTop = -(HotbarClearance + 206f) + slide;
            _revealCard.OffsetBottom = -(HotbarClearance + 14f) + slide;

            var rCol = UiTheme.RarityColor(c.Fish.Rarity);
            _revealCard.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(UiTheme.BgDeep, rCol, padX: 20, padY: 14, borderW: 2));

            string stamp = _fishing.LastIsNewSpecies ? "★ NEW SPECIES DISCOVERED ★"
                : _fishing.LastIsNewRecord ? "★ NEW WEIGHT RECORD ★"
                : UiTheme.RarityTag(c.Fish.Rarity);
            _revealBadge.Text = $"══  {stamp}  ══";
            _revealBadge.AddThemeColorOverride("font_color", _fishing.LastIsNewSpecies || _fishing.LastIsNewRecord ? UiTheme.AccentGold : rCol);

            _revealArtTex.Texture = ItemArtGenerator.GetTexture(c.Fish.Id);
            _revealArtMat.SetShaderParameter("tint_color", c.Mutation != null ? new Color(c.Mutation.Tint) : Colors.White);

            string mutPrefix = c.Mutation is not null ? $"{c.Mutation.Name} " : "";
            _revealTitle.Text = $"{mutPrefix}{c.Fish.Name}";
            _revealTitle.AddThemeColorOverride("font_color", rCol);
            string xpText = _fishing.LastXpGained > 0 ? $"   ·   +{_fishing.LastXpGained} XP" : "";
            string lvlText = _fishing.LastLevelsGained > 0 ? $"  ★ LV {GameSession.Instance.Profile.Level}!" : "";
            _revealMeta.Text = $"{c.WeightKg:F2} kg   ·   +{c.Value:N0} C${xpText}{lvlText}   ·   [Click]";
        }
    }

    private static string FormatCompassBearing(float dx, float dz)
    {
        // Map +X = East, -X = West, +Z = South, -Z = North
        float deg = Mathf.RadToDeg(Mathf.Atan2(dx, -dz));
        if (deg < 0f) deg += 360f;
        string[] dirs = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"];
        return dirs[Mathf.RoundToInt(deg / 45f) % 8];
    }

    private static string BuildWaveStrip(int shift, int len)
    {
        const string pat = "~ ≈ ~ - ";
        var chars = new char[len];
        for (int i = 0; i < len; i++)
            chars[i] = pat[(i + shift) % pat.Length];
        return new string(chars);
    }

    private void BuildTopLeft()
    {
        // Minimal floating Fisch-style corner status in the bottom-right (no heavy box).
        var box = new VBoxContainer
        {
            AnchorLeft = 1f,
            AnchorRight = 1f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetLeft = -290,
            OffsetRight = -18,
            OffsetTop = -108,
            OffsetBottom = -12,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        box.AddThemeConstantOverride("separation", 2);

        _statusIcons = UiTheme.MakeLabel("", 16, UiTheme.TextPrimary);
        _statusIcons.HorizontalAlignment = HorizontalAlignment.Right;
        _statusMeta = UiTheme.MakeLabel("", 11, UiTheme.TextSecondary);
        _statusMeta.HorizontalAlignment = HorizontalAlignment.Right;
        _statusLevel = UiTheme.MakeLabel("", 15, UiTheme.AccentAmber);
        _statusLevel.HorizontalAlignment = HorizontalAlignment.Right;
        _statusCoins = UiTheme.MakeLabel("", 20, new Color("f7f2c8"));
        _statusCoins.HorizontalAlignment = HorizontalAlignment.Right;

        box.AddChild(_statusIcons);
        box.AddChild(_statusMeta);
        box.AddChild(_statusLevel);
        box.AddChild(_statusCoins);
        AddChild(box);
    }

    private void BuildQuestTracker()
    {
        _questTrackerPanel = UiTheme.MakePanel(new Color("64e8ff", 0.35f), padX: 12, padY: 8, deep: false);
        _questTrackerPanel.AnchorLeft = 0f;
        _questTrackerPanel.AnchorTop = 0f;
        _questTrackerPanel.OffsetLeft = 16;
        _questTrackerPanel.OffsetTop = 52;
        _questTrackerPanel.CustomMinimumSize = new Vector2(260, 0);
        _questTrackerPanel.MouseFilter = MouseFilterEnum.Ignore;

        var vbox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        vbox.AddThemeConstantOverride("separation", 3);
        _questTrackerTitle = UiTheme.MakeLabel("", 13, UiTheme.AccentCyan);
        _questTrackerObj = UiTheme.MakeLabel("", 11, UiTheme.TextSecondary);
        _questTrackerObj.AutowrapMode = TextServer.AutowrapMode.Word;
        _questTrackerObj.CustomMinimumSize = new Vector2(240, 0);
        vbox.AddChild(_questTrackerTitle);
        vbox.AddChild(_questTrackerObj);
        _questTrackerPanel.AddChild(vbox);
        AddChild(_questTrackerPanel);
    }

    private void BuildEventBanner()
    {
        _eventBanner = UiTheme.MakePanel(UiTheme.BorderAccent, padX: 20, padY: 6, deep: true);
        _eventBanner.AnchorLeft = 0.5f;
        _eventBanner.AnchorRight = 0.5f;
        _eventBanner.AnchorTop = 0f;
        _eventBanner.OffsetLeft = -380;
        _eventBanner.OffsetRight = 380;
        _eventBanner.OffsetTop = 10;
        _eventBanner.Visible = false;
        _eventBanner.MouseFilter = MouseFilterEnum.Ignore;

        _eventBannerLabel = UiTheme.MakeLabel("", 14, UiTheme.AccentMint);
        _eventBannerLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _eventBanner.AddChild(_eventBannerLabel);
        AddChild(_eventBanner);
    }

    private void UpdateEventBanner()
    {
        var ev = GameSession.Instance?.ActiveEvent;
        _eventBanner.Visible = ev != null;
        if (ev == null) return;

        Color accent = new(ev.AccentHex);
        int secs = Mathf.CeilToInt(GameSession.Instance!.EventTimeRemaining);
        string timer = $"{secs / 60}:{secs % 60:D2}";
        _eventBanner.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(UiTheme.BgDeep, accent, padX: 18, padY: 6));
        _eventBannerLabel.Text = $"✦  {ev.Announcement}  [{timer}]";
        _eventBannerLabel.AddThemeColorOverride("font_color", accent);
    }

    private void BuildLandmarkBanner()
    {
        _landmarkLabel = UiTheme.MakeLabel("", 13, UiTheme.AccentAmber);
        _landmarkLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _landmarkLabel.AnchorLeft = 0.5f;
        _landmarkLabel.AnchorRight = 0.5f;
        _landmarkLabel.AnchorTop = 0f;
        _landmarkLabel.AnchorBottom = 0f;
        _landmarkLabel.OffsetLeft = -200;
        _landmarkLabel.OffsetRight = 200;
        _landmarkLabel.OffsetTop = 48;
        _landmarkLabel.OffsetBottom = 72;
        _landmarkLabel.Visible = false;
        AddChild(_landmarkLabel);
    }

    private void BuildPerfLabel()
    {
        _perfLabel = UiTheme.MakeLabel("", 11, UiTheme.TextMuted);
        _perfLabel.Position = new Vector2(16, 16);
        _perfLabel.Visible = false;
        AddChild(_perfLabel);
    }

    private void BuildBottomPrompts()
    {
        _prompt = UiTheme.MakeLabel("", 13, UiTheme.TextSecondary);
        _prompt.HorizontalAlignment = HorizontalAlignment.Center;
        _prompt.AnchorLeft = 0.5f;
        _prompt.AnchorRight = 0.5f;
        _prompt.AnchorTop = 1f;
        _prompt.AnchorBottom = 1f;
        _prompt.OffsetLeft = -340;
        _prompt.OffsetRight = 340;
        _prompt.OffsetTop = -(HotbarClearance + 28);
        _prompt.OffsetBottom = -(HotbarClearance + 2);
        AddChild(_prompt);

        _toast = UiTheme.MakeLabel("", 13, UiTheme.AccentAmber);
        _toast.HorizontalAlignment = HorizontalAlignment.Center;
        _toast.AnchorLeft = 0.5f;
        _toast.AnchorRight = 0.5f;
        _toast.AnchorTop = 1f;
        _toast.AnchorBottom = 1f;
        _toast.OffsetLeft = -280;
        _toast.OffsetRight = 280;
        _toast.OffsetTop = -(HotbarClearance + 54);
        _toast.OffsetBottom = -(HotbarClearance + 30);
        AddChild(_toast);
    }

    private void BuildChargeBar()
    {
        _chargePanel = UiTheme.MakePanel(UiTheme.BorderAccent, padX: 14, padY: 10, deep: true);
        _chargePanel.AnchorLeft = 0.5f;
        _chargePanel.AnchorRight = 0.5f;
        _chargePanel.AnchorTop = 1f;
        _chargePanel.AnchorBottom = 1f;
        _chargePanel.OffsetLeft = -180;
        _chargePanel.OffsetRight = 180;
        _chargePanel.OffsetTop = -(HotbarClearance + 70);
        _chargePanel.OffsetBottom = -(HotbarClearance + 10);
        _chargePanel.Visible = false;

        var v = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        v.AddThemeConstantOverride("separation", 5);
        _chargeHeader = UiTheme.MakeLabel("CAST", 12, UiTheme.TextPrimary);
        _chargeHeader.HorizontalAlignment = HorizontalAlignment.Center;
        _chargeBarAscii = UiTheme.MakeLabel("", 14, UiTheme.AccentMint);
        _chargeBarAscii.HorizontalAlignment = HorizontalAlignment.Center;
        v.AddChild(_chargeHeader);
        v.AddChild(_chargeBarAscii);

        _chargePanel.AddChild(v);
        AddChild(_chargePanel);
    }

    private void BuildReelMinigame()
    {
        _reelPanel = UiTheme.MakePanel(UiTheme.BorderAccent, padX: 16, padY: 12, deep: true);
        _reelPanel.AnchorLeft = 0.5f;
        _reelPanel.AnchorRight = 0.5f;
        _reelPanel.AnchorTop = 1f;
        _reelPanel.AnchorBottom = 1f;
        _reelPanel.OffsetLeft = -ReelTrackWidth * 0.5f - 18f;
        _reelPanel.OffsetRight = ReelTrackWidth * 0.5f + 18f;
        _reelPanel.OffsetTop = -(HotbarClearance + 178f);
        _reelPanel.OffsetBottom = -(HotbarClearance + 10f);
        _reelPanel.Visible = false;

        var v = new VBoxContainer();
        v.AddThemeConstantOverride("separation", 6);

        // Shadowed ASCII-art silhouette preview of the fish currently fighting on the line.
        _reelSilhouetteArt = ItemArtGenerator.MakeAsciiPreview("fish_ashgill", new Vector2(126, 72), new Vector2(34, 20), silhouette: true);
        _reelSilhouetteArt.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        _reelSilhouetteMat = (ShaderMaterial)_reelSilhouetteArt.Material;
        v.AddChild(_reelSilhouetteArt);

        _reelTopRow = UiTheme.MakeLabel("[/] REELING", 12, UiTheme.AccentCyan);
        _reelTopRow.HorizontalAlignment = HorizontalAlignment.Center;
        v.AddChild(_reelTopRow);

        var track = new Control { CustomMinimumSize = new Vector2(ReelTrackWidth, 34), MouseFilter = MouseFilterEnum.Ignore };
        track.AddChild(new ColorRect { Size = new Vector2(ReelTrackWidth, 34), Color = new Color("07101f"), MouseFilter = MouseFilterEnum.Ignore });

        _reelWaveBg = UiTheme.MakeLabel("", 13, new Color("2a4563", 0.72f));
        _reelWaveBg.Position = new Vector2(4, 7);
        track.AddChild(_reelWaveBg);

        _reelZone = new ColorRect { Size = new Vector2(100, 28), Position = new Vector2(0, 3), Color = new Color("4be0c8", 0.36f), MouseFilter = MouseFilterEnum.Ignore };
        track.AddChild(_reelZone);

        _reelZoneCapL = UiTheme.MakeLabel("╠", 16, UiTheme.AccentCyan);
        _reelZoneCapR = UiTheme.MakeLabel("╣", 16, UiTheme.AccentCyan);
        track.AddChild(_reelZoneCapL);
        track.AddChild(_reelZoneCapR);

        _reelFish = UiTheme.MakeLabel("<°)))><", 14, UiTheme.AccentGold);
        track.AddChild(_reelFish);
        v.AddChild(track);

        _reelProgressAscii = UiTheme.MakeLabel("CATCH  [░░░░░░░░░░]", 12, UiTheme.AccentMint);
        _reelProgressAscii.HorizontalAlignment = HorizontalAlignment.Center;
        v.AddChild(_reelProgressAscii);

        _reelPanel.AddChild(v);
        AddChild(_reelPanel);
    }

    private void BuildRevealCard()
    {
        _revealCard = UiTheme.MakePanel(UiTheme.BorderGold, padX: 20, padY: 14, deep: true);
        _revealCard.AnchorLeft = 0.5f;
        _revealCard.AnchorRight = 0.5f;
        _revealCard.AnchorTop = 1f;
        _revealCard.AnchorBottom = 1f;
        _revealCard.OffsetLeft = -230;
        _revealCard.OffsetRight = 230;
        _revealCard.OffsetTop = -(HotbarClearance + 206);
        _revealCard.OffsetBottom = -(HotbarClearance + 14);
        _revealCard.Visible = false;

        var vbox = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        vbox.AddThemeConstantOverride("separation", 5);
        _revealBadge = UiTheme.MakeLabel("", 11, UiTheme.AccentGold);
        _revealBadge.HorizontalAlignment = HorizontalAlignment.Center;
        _revealArtTex = ItemArtGenerator.MakeAsciiPreview("fish_ashgill", new Vector2(210, 128), new Vector2(46, 28), silhouette: false);
        _revealArtTex.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        _revealArtMat = (ShaderMaterial)_revealArtTex.Material;
        _revealTitle = UiTheme.MakeLabel("", 16, Colors.White);
        _revealTitle.HorizontalAlignment = HorizontalAlignment.Center;
        _revealMeta = UiTheme.MakeLabel("", 12, UiTheme.TextSecondary);
        _revealMeta.HorizontalAlignment = HorizontalAlignment.Center;
        vbox.AddChild(_revealBadge);
        vbox.AddChild(_revealArtTex);
        vbox.AddChild(_revealTitle);
        vbox.AddChild(UiTheme.MakeWaveRule(36));
        vbox.AddChild(_revealMeta);
        _revealCard.AddChild(vbox);
        AddChild(_revealCard);
    }
}
