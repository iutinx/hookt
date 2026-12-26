#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hookt.Core.Economy;
using Hookt.World;

namespace Hookt.UI;

/// <summary>
/// Fisch-style sleek horizontal dialogue overlay:
///  - Semi-transparent dark gradient prompt bar for NPC speech
///  - Numbered choice rows ("1. [...]", "2. [...]") selectable by mouse click OR number keys 1-5
///  - Supports Merchant actions (Sell All, Appraise Fish, Enchant Rod, Open Shop) and Old Angler quests/tips.
/// </summary>
public partial class DialogueOverlay : Control
{
    public bool IsOpen { get; private set; }

    private sealed record DialogueOption(string Text, Action OnSelect, Color? Accent = null);

    private Control _backdrop = null!;
    private Label _speakerLabel = null!;
    private Label _messageLabel = null!;
    private VBoxContainer _choicesBox = null!;
    private readonly List<DialogueOption> _options = new();
    private NpcProp? _activeNpc;
    private string? _overrideMessage;
    private TitlePauseOverlay? _titlePause;

    public override void _Ready()
    {
        AddToGroup("dialogue_overlay");
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        BuildUi();
        ParseCliPreview();
    }

    public override void _Process(double delta)
    {
        _titlePause ??= GetTree().GetFirstNodeInGroup("title_pause_overlay") as TitlePauseOverlay;
        if (_titlePause?.IsInMainMenu ?? false)
            Visible = false;
        else
            Visible = true;
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (!IsOpen) return;
        if (e is not InputEventKey { Pressed: true, Echo: false } k) return;

        if (k.Keycode == Key.Escape)
        {
            Close();
            GetViewport().SetInputAsHandled();
            return;
        }

        int choiceIdx = k.Keycode switch
        {
            Key.Key1 => 0,
            Key.Key2 => 1,
            Key.Key3 => 2,
            Key.Key4 => 3,
            Key.Key5 => 4,
            _ => -1,
        };
        if (choiceIdx >= 0 && choiceIdx < _options.Count)
        {
            AudioManager.Instance?.PlaySfx("ui_click", volumeDb: -6f);
            _options[choiceIdx].OnSelect();
            GetViewport().SetInputAsHandled();
        }
    }

    public void OpenForNpc(NpcProp npc)
    {
        // Close other overlays cleanly so dialogue has focus.
        (GetTree().GetFirstNodeInGroup("menu_overlay") as MenuOverlay)?.Close();
        (GetTree().GetFirstNodeInGroup("quest_book_overlay") as QuestBookOverlay)?.Close();

        _activeNpc = npc;
        _overrideMessage = null;
        IsOpen = true;
        _backdrop.Visible = true;
        AudioManager.Instance?.PlaySfx("ui_click", volumeDb: -6f, pitchScale: 1.05f);
        RebuildOptions();
    }

    public void Close()
    {
        IsOpen = false;
        _activeNpc = null;
        _overrideMessage = null;
        _backdrop.Visible = false;
    }

    private void RebuildOptions()
    {
        var g = GameSession.Instance;
        if (_activeNpc == null || g == null) return;

        _speakerLabel.Text = $"◈  {_activeNpc.DisplayName.ToUpperInvariant()}  ◈";
        _messageLabel.Text = _overrideMessage ?? _activeNpc.Greeting;
        _options.Clear();

        if (_activeNpc.Role == NpcRole.Merchant)
        {
            int sellableCount = g.Profile.Inventory.Count(f => !f.Locked);
            int sellableTotal = g.Profile.Inventory.Where(f => !f.Locked).Sum(f => f.Value);
            string sellText = sellableCount > 0
                ? $"Sell All Unlocked Fish ({sellableCount} fish -> +{sellableTotal:N0} C$)"
                : "Sell All Unlocked Fish (bag empty)";
            _options.Add(new DialogueOption(sellText, () =>
            {
                int earned = g.SellAllUnlocked();
                _overrideMessage = earned > 0
                    ? $"Fine haul! Here's +{earned:N0} C$ for your catch."
                    : "You don't have any unlocked fish to sell right now.";
                RebuildOptions();
            }, UiTheme.AccentMint));

            var bestFish = g.Profile.Inventory.OrderByDescending(f => f.Value).FirstOrDefault();
            string appraiseText = bestFish != null && g.Db.Fish.TryGetValue(bestFish.FishId, out var bf)
                ? $"Appraise {bf.Name} ({bestFish.WeightKg:F2}kg -> re-roll for {PlayerProfile.AppraiseCost} C$)"
                : $"Appraise Fish ({PlayerProfile.AppraiseCost} C$ · catch a fish first)";
            _options.Add(new DialogueOption(appraiseText, () =>
            {
                if (bestFish == null)
                {
                    _overrideMessage = "Bring me a fish in your bag and I'll appraise its true weight and shine.";
                }
                else if (g.Profile.Coins < PlayerProfile.AppraiseCost)
                {
                    _overrideMessage = $"Appraisal costs {PlayerProfile.AppraiseCost} C$. Sell a catch first!";
                }
                else
                {
                    var updated = g.AppraiseFish(bestFish.InstanceId);
                    if (updated != null && g.Db.Fish.TryGetValue(updated.FishId, out var def))
                    {
                        string mut = updated.MutationId != null && g.Db.Mutations.TryGetValue(updated.MutationId, out var md)
                            ? $"[{md.Name}] " : "";
                        _overrideMessage = $"Appraised! Your {mut}{def.Name} now weighs {updated.WeightKg:F2} kg ({updated.Value:N0} C$).";
                    }
                }
                RebuildOptions();
            }, UiTheme.AccentCyan));

            string curEnch = g.CurrentEnchant != null ? $" [{g.CurrentEnchant.Name}]" : "";
            _options.Add(new DialogueOption(
                $"Enchant {g.CurrentRod.Name}{curEnch} ({EnchantCatalog.EnchantCost} C$)",
                () =>
                {
                    if (g.Profile.Coins < EnchantCatalog.EnchantCost)
                    {
                        _overrideMessage = $"Rod enchanting costs {EnchantCatalog.EnchantCost} C$. Come back when your purse is heavier!";
                    }
                    else
                    {
                        var rolled = g.EnchantEquippedRod();
                        if (rolled != null)
                            _overrideMessage = $"✦ Imbued {g.CurrentRod.Name} with [{rolled.Name}] ({rolled.Summary})!";
                    }
                    RebuildOptions();
                },
                new Color("d098ff")));

            _options.Add(new DialogueOption("Browse Rods & Baits Shop", () =>
            {
                Close();
                (GetTree().GetFirstNodeInGroup("menu_overlay") as MenuOverlay)?.Open(MenuTab.Shop);
            }, UiTheme.AccentAmber));

            _options.Add(new DialogueOption("Nevermind", Close));
        }
        else
        {
            // Old Angler: claim completed quests, open Quest Book, or hear fishing tips.
            var claimable = QuestCatalog.All.FirstOrDefault(q => g.Profile.IsQuestReadyToClaim(q));
            if (claimable != null)
            {
                _options.Add(new DialogueOption(
                    $"★ Claim Completed Quest: \"{claimable.Title}\" (+{claimable.RewardCoins} C$, +{claimable.RewardXp} XP)",
                    () =>
                    {
                        var (ok, coins, xp, lvls) = g.ClaimQuest(claimable.Id);
                        if (ok)
                        {
                            string lvlNote = lvls > 0 ? $" You reached Level {g.Profile.Level}!" : "";
                            _overrideMessage = $"Well reeled! Rewarded +{coins} C$ and +{xp} XP.{lvlNote}";
                        }
                        RebuildOptions();
                    },
                    UiTheme.AccentGold));
            }

            _options.Add(new DialogueOption("Open Quest Book [Q]", () =>
            {
                Close();
                (GetTree().GetFirstNodeInGroup("quest_book_overlay") as QuestBookOverlay)?.Open();
            }, UiTheme.AccentCyan));

            _options.Add(new DialogueOption("Where do the rarer fish bite?", () =>
            {
                _overrideMessage = "Cast off the West Jetty into the Sheltered Cove, or hike up the NE Stone Cliff for Deep water. Nighttime brings out the finest bites!";
                RebuildOptions();
            }, UiTheme.AccentMint));

            _options.Add(new DialogueOption("Nevermind", Close));
        }

        foreach (Node child in _choicesBox.GetChildren()) child.QueueFree();

        for (int i = 0; i < _options.Count; i++)
        {
            int idx = i;
            var opt = _options[i];
            var btn = new Button
            {
                Text = $"  {i + 1}.  [\"{opt.Text}\"]",
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 36),
                FocusMode = FocusModeEnum.None,
            };
            var normalBg = new Color("070c14", 0.78f);
            var hoverBg = new Color("152438", 0.90f);
            var borderCol = opt.Accent ?? UiTheme.BorderMuted;
            btn.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(normalBg, new Color(borderCol, 0.35f), padX: 14, padY: 6));
            btn.AddThemeStyleboxOverride("hover", UiTheme.MakeBox(hoverBg, borderCol, padX: 14, padY: 6));
            btn.AddThemeStyleboxOverride("pressed", UiTheme.MakeBox(UiTheme.BgSlotActive, UiTheme.AccentCyan, padX: 14, padY: 6));
            btn.AddThemeFontOverride("font", UiTheme.MonoFont);
            btn.AddThemeFontSizeOverride("font_size", 15);
            btn.AddThemeColorOverride("font_color", opt.Accent ?? UiTheme.TextPrimary);
            btn.AddThemeColorOverride("font_hover_color", Colors.White);
            btn.Pressed += () =>
            {
                AudioManager.Instance?.PlaySfx("ui_click", volumeDb: -6f);
                _options[idx].OnSelect();
            };
            _choicesBox.AddChild(btn);
        }
    }

    private void BuildUi()
    {
        _backdrop = new Control { Visible = false, MouseFilter = MouseFilterEnum.Stop };
        _backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_backdrop);

        // Top speech banner (Fisch-inspired floating translucent bar).
        var speechPanel = UiTheme.MakePanel(new Color("64e8ff", 0.45f), padX: 28, padY: 16, deep: true);
        speechPanel.AnchorLeft = 0.5f;
        speechPanel.AnchorRight = 0.5f;
        speechPanel.AnchorTop = 0.24f;
        speechPanel.AnchorBottom = 0.24f;
        speechPanel.OffsetLeft = -420;
        speechPanel.OffsetRight = 420;
        speechPanel.OffsetTop = -44;
        speechPanel.OffsetBottom = 46;
        _backdrop.AddChild(speechPanel);

        var speechVbox = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        speechVbox.AddThemeConstantOverride("separation", 5);
        _speakerLabel = UiTheme.MakeLabel("", 12, UiTheme.AccentAmber);
        _speakerLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _messageLabel = UiTheme.MakeLabel("", 18, UiTheme.TextPrimary);
        _messageLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _messageLabel.AutowrapMode = TextServer.AutowrapMode.Word;
        speechVbox.AddChild(_speakerLabel);
        speechVbox.AddChild(_messageLabel);
        speechPanel.AddChild(speechVbox);

        // Centered numbered choices list below.
        var choicesWrap = new MarginContainer
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.44f,
            AnchorBottom = 0.44f,
            OffsetLeft = -340,
            OffsetRight = 340,
            OffsetTop = 0,
            OffsetBottom = 240,
        };
        _choicesBox = new VBoxContainer();
        _choicesBox.AddThemeConstantOverride("separation", 7);
        choicesWrap.AddChild(_choicesBox);
        _backdrop.AddChild(choicesWrap);
    }

    private void ParseCliPreview()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.Equals("--menu=dialogue", StringComparison.OrdinalIgnoreCase))
            {
                CallDeferred(nameof(OpenPreviewMerchant));
            }
        }
    }

    private void OpenPreviewMerchant()
    {
        var npc = GetTree().GetNodesInGroup("npcs").OfType<NpcProp>().FirstOrDefault();
        if (npc != null) OpenForNpc(npc);
    }
}
