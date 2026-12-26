#nullable enable
using System;
using System.Linq;
using Godot;
using Hookt.Core.Economy;

namespace Hookt.UI;

/// <summary>
/// Fisch-inspired Quest Book overlay (hotkey Q or Hotbar Slot 9):
///  - Left sidebar: Major Quests (cyan accent) & Challenge Quests (violet accent)
///  - Right detail card: story copy, Current Objective with live progress bar, Rewards,
///    and bottom Claim Reward / Track-Untrack actions.
/// </summary>
public partial class QuestBookOverlay : Control
{
    public bool IsOpen { get; private set; }

    private Control _root = null!;
    private VBoxContainer _listBox = null!;
    private VBoxContainer _detailBox = null!;
    private string _selectedId = "q_first_catch";
    private TitlePauseOverlay? _titlePause;

    public override void _Ready()
    {
        AddToGroup("quest_book_overlay");
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        BuildShell();

        if (GameSession.Instance != null)
            GameSession.Instance.ProfileChanged += Refresh;

        ParseCliPreview();
    }

    public override void _ExitTree()
    {
        if (GameSession.Instance != null)
            GameSession.Instance.ProfileChanged -= Refresh;
    }

    public override void _Process(double delta)
    {
        _titlePause ??= GetTree().GetFirstNodeInGroup("title_pause_overlay") as TitlePauseOverlay;
        Visible = !(_titlePause?.IsInMainMenu ?? false);
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (_titlePause?.IsBlockingGameplay ?? false) return;
        if (e is not InputEventKey { Pressed: true, Echo: false } k) return;

        if (k.Keycode == Key.Q)
        {
            Toggle();
            GetViewport().SetInputAsHandled();
        }
        else if (k.Keycode == Key.Escape && IsOpen)
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    public void Toggle()
    {
        if (IsOpen) Close();
        else Open();
    }

    public void Open()
    {
        (GetTree().GetFirstNodeInGroup("menu_overlay") as MenuOverlay)?.Close();
        (GetTree().GetFirstNodeInGroup("dialogue_overlay") as DialogueOverlay)?.Close();
        IsOpen = true;
        _root.Visible = true;
        AudioManager.Instance?.PlaySfx("ui_click", volumeDb: -6f);
        Refresh();
    }

    public void Close()
    {
        IsOpen = false;
        _root.Visible = false;
    }

    public void Refresh()
    {
        if (!IsOpen || GameSession.Instance == null) return;
        var profile = GameSession.Instance.Profile;

        foreach (Node c in _listBox.GetChildren()) c.QueueFree();

        AddSection("★  Major Quests", QuestCategory.Major, UiTheme.AccentCyan, profile);
        AddSection("✦  Challenge Quests", QuestCategory.Challenge, new Color("c87aff"), profile);

        BuildDetailCard(profile);
    }

    private void AddSection(string title, QuestCategory cat, Color accent, PlayerProfile profile)
    {
        var head = UiTheme.MakeLabel(title, 15, accent);
        _listBox.AddChild(head);

        var rule = new ColorRect { CustomMinimumSize = new Vector2(0, 2), Color = accent };
        _listBox.AddChild(rule);

        foreach (var q in QuestCatalog.All.Where(q => q.Category == cat))
        {
            var qp = profile.GetQuestProgress(q.Id);
            bool ready = profile.IsQuestReadyToClaim(q);
            bool selected = q.Id == _selectedId;
            bool tracked = profile.TrackedQuestId == q.Id;

            string prefix = qp.Claimed ? "✓ " : ready ? "★ " : tracked ? "▸ " : "· ";
            var btn = new Button
            {
                Text = $"{prefix}{q.Title}",
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 34),
                FocusMode = FocusModeEnum.None,
            };
            Color border = selected ? accent : (ready ? UiTheme.AccentGold : UiTheme.BorderMuted);
            Color bg = selected ? UiTheme.BgSlotActive : UiTheme.BgSlot;
            btn.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(bg, border, padX: 10, padY: 5, borderW: selected ? 2 : 1));
            btn.AddThemeStyleboxOverride("hover", UiTheme.MakeBox(UiTheme.BgSlotHover, accent, padX: 10, padY: 5));
            btn.AddThemeFontOverride("font", UiTheme.MonoFont);
            btn.AddThemeFontSizeOverride("font_size", 13);
            Color textCol = qp.Claimed ? UiTheme.TextMuted : ready ? UiTheme.AccentGold : UiTheme.TextPrimary;
            btn.AddThemeColorOverride("font_color", textCol);
            btn.Pressed += () =>
            {
                _selectedId = q.Id;
                AudioManager.Instance?.PlaySfx("ui_click", volumeDb: -8f);
                Refresh();
            };
            _listBox.AddChild(btn);
        }

        _listBox.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
    }

    private void BuildDetailCard(PlayerProfile profile)
    {
        foreach (Node c in _detailBox.GetChildren()) c.QueueFree();
        var q = QuestCatalog.Find(_selectedId) ?? QuestCatalog.All[0];
        var qp = profile.GetQuestProgress(q.Id);
        bool ready = profile.IsQuestReadyToClaim(q);
        bool tracked = profile.TrackedQuestId == q.Id;
        Color catCol = q.Category == QuestCategory.Major ? UiTheme.AccentCyan : new Color("c87aff");

        var titleLbl = UiTheme.MakeLabel($"★  {q.Title}", 22, UiTheme.TextPrimary);
        _detailBox.AddChild(titleLbl);

        var catLbl = UiTheme.MakeLabel(
            q.Category == QuestCategory.Major ? "◈ Major Quest" : "✦ Challenge Quest",
            12, catCol);
        _detailBox.AddChild(catLbl);

        _detailBox.AddChild(new ColorRect { CustomMinimumSize = new Vector2(0, 1), Color = UiTheme.BorderMuted });
        _detailBox.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });

        var desc = UiTheme.MakeLabel(q.Description, 14, UiTheme.TextSecondary);
        desc.AutowrapMode = TextServer.AutowrapMode.Word;
        _detailBox.AddChild(desc);

        _detailBox.AddChild(new Control { CustomMinimumSize = new Vector2(0, 14) });
        _detailBox.AddChild(UiTheme.MakeLabel("Current Objective:", 14, UiTheme.TextPrimary));

        double frac = Math.Clamp(qp.Current / Math.Max(0.001, q.TargetValue), 0.0, 1.0);
        int segs = 22;
        int filled = (int)Math.Round(frac * segs);
        string bar = "[" + new string('█', filled) + new string('░', segs - filled) + "]";
        string progressNum = q.Kind == QuestObjectiveKind.CatchMinWeightKg
            ? $"{qp.Current:F2} / {q.TargetValue:F1} kg"
            : $"{Math.Floor(qp.Current):F0} / {q.TargetValue:F0}";

        var objLbl = UiTheme.MakeLabel($"■  {q.ObjectiveText}", 13, ready || qp.Claimed ? UiTheme.AccentMint : UiTheme.AccentAmber);
        objLbl.AutowrapMode = TextServer.AutowrapMode.Word;
        _detailBox.AddChild(objLbl);

        var barLbl = UiTheme.MakeLabel($"   {bar}   {progressNum}", 13, ready || qp.Claimed ? UiTheme.AccentMint : UiTheme.AccentCyan);
        _detailBox.AddChild(barLbl);

        _detailBox.AddChild(new Control { CustomMinimumSize = new Vector2(0, 16) });
        _detailBox.AddChild(UiTheme.MakeLabel("Rewards:", 14, UiTheme.TextPrimary));

        string baitBonus = q.RewardBaitId != null && GameSession.Instance.Db.Baits.TryGetValue(q.RewardBaitId, out var bd)
            ? $"   ·   {bd.Name} x{q.RewardBaitCount}" : "";
        var rewLbl = UiTheme.MakeLabel($"■  +{q.RewardCoins:N0} C$   ·   +{q.RewardXp} XP{baitBonus}", 14, UiTheme.AccentGold);
        _detailBox.AddChild(rewLbl);

        var spacer = new Control { SizeFlagsVertical = SizeFlags.ExpandFill };
        _detailBox.AddChild(spacer);

        // Bottom action buttons (Claim Reward + Track/Untrack)
        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 12);

        if (ready)
        {
            var claimBtn = UiTheme.MakeButton("★ Claim Reward", () =>
            {
                GameSession.Instance.ClaimQuest(q.Id);
                Refresh();
            }, accent: true, fontSize: 14, padX: 16, padY: 10);
            claimBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            actions.AddChild(claimBtn);
        }
        else if (qp.Claimed)
        {
            var doneLbl = UiTheme.MakeLabel("✓  QUEST COMPLETED & CLAIMED", 14, UiTheme.AccentMint);
            doneLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            doneLbl.HorizontalAlignment = HorizontalAlignment.Center;
            actions.AddChild(doneLbl);
        }

        if (!qp.Claimed)
        {
            var trackBtn = UiTheme.MakeButton(
                tracked ? "Untrack" : "Track Quest",
                () =>
                {
                    GameSession.Instance.SetTrackedQuest(tracked ? null : q.Id);
                    Refresh();
                },
                accent: !tracked, fontSize: 14, padX: 16, padY: 10);
            trackBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            actions.AddChild(trackBtn);
        }

        _detailBox.AddChild(actions);
    }

    private void BuildShell()
    {
        _root = new Control { Visible = false, MouseFilter = MouseFilterEnum.Stop };
        _root.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_root);

        var dim = new ColorRect { Color = new Color("03060c", 0.58f), MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _root.AddChild(dim);

        var window = UiTheme.MakePanel(UiTheme.BorderAccent, padX: 20, padY: 16, deep: true);
        window.AnchorLeft = 0.5f;
        window.AnchorRight = 0.5f;
        window.AnchorTop = 0.5f;
        window.AnchorBottom = 0.5f;
        window.OffsetLeft = -440;
        window.OffsetRight = 440;
        window.OffsetTop = -255;
        window.OffsetBottom = 225;
        _root.AddChild(window);

        var outer = new VBoxContainer();
        outer.AddThemeConstantOverride("separation", 12);
        window.AddChild(outer);

        // Header row
        var topRow = new HBoxContainer();
        var heading = UiTheme.MakeLabel("Quest Book", 24, UiTheme.TextPrimary);
        heading.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var closeBtn = UiTheme.MakeButton("✕", Close, accent: false, fontSize: 14, padX: 10, padY: 4);
        closeBtn.CustomMinimumSize = new Vector2(36, 30);
        topRow.AddChild(heading);
        topRow.AddChild(closeBtn);
        outer.AddChild(topRow);

        // Split body: left list, right details
        var split = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        split.AddThemeConstantOverride("separation", 16);
        outer.AddChild(split);

        var leftPanel = UiTheme.MakePanel(UiTheme.BorderMuted, padX: 12, padY: 12, deep: false);
        leftPanel.CustomMinimumSize = new Vector2(285, 0);
        leftPanel.SizeFlagsVertical = SizeFlags.ExpandFill;
        var leftScroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        _listBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _listBox.AddThemeConstantOverride("separation", 6);
        leftScroll.AddChild(_listBox);
        leftPanel.AddChild(leftScroll);
        split.AddChild(leftPanel);

        var rightPanel = UiTheme.MakePanel(UiTheme.BorderMuted, padX: 20, padY: 18, deep: false);
        rightPanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        rightPanel.SizeFlagsVertical = SizeFlags.ExpandFill;
        _detailBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        _detailBox.AddThemeConstantOverride("separation", 6);
        rightPanel.AddChild(_detailBox);
        split.AddChild(rightPanel);
    }

    private void ParseCliPreview()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.Equals("--menu=quests", StringComparison.OrdinalIgnoreCase))
                CallDeferred(nameof(Open));
        }
    }
}
