#nullable enable
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Hookt.UI;

/// <summary>
/// Bottom 1-9 hotbar:
///   [1] Equipped Rod (only 1 rod equipped at once; click/1 selects rod & closes drawers)
///   [2] Bestiary (shows discovered species count)
///   [3] Fish Bag (shows caught fish count)
///   [4] Shop (merchant drawer)
///   [5..8] Owned Baits (click or press 5-8 to equip/unequip bait, shows remaining count)
///   [9] Reserved / empty utility slot
/// </summary>
public partial class Hotbar : Control
{
    private const int SlotCount = 9;
    private const int SlotW = 64;
    private const int SlotH = 54;

    private readonly Button[] _slots = new Button[SlotCount];
    private readonly Label[] _keyLabels = new Label[SlotCount];
    private readonly Label[] _iconLabels = new Label[SlotCount];
    private readonly Label[] _subLabels = new Label[SlotCount];
    private readonly string?[] _slotBaitIds = new string?[SlotCount];

    private MenuOverlay? _menu;
    private QuestBookOverlay? _quests;
    private DialogueOverlay? _dialogue;
    private TitlePauseOverlay? _titlePause;

    public override void _Ready()
    {
        AddToGroup("hotbar");
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        BuildBar();

        if (GameSession.Instance != null)
            GameSession.Instance.ProfileChanged += Refresh;

        CallDeferred(nameof(Refresh));
    }

    public override void _ExitTree()
    {
        if (GameSession.Instance != null)
            GameSession.Instance.ProfileChanged -= Refresh;
    }

    public override void _Process(double delta)
    {
        _menu ??= GetTree().GetFirstNodeInGroup("menu_overlay") as MenuOverlay;
        _quests ??= GetTree().GetFirstNodeInGroup("quest_book_overlay") as QuestBookOverlay;
        _dialogue ??= GetTree().GetFirstNodeInGroup("dialogue_overlay") as DialogueOverlay;
        _titlePause ??= GetTree().GetFirstNodeInGroup("title_pause_overlay") as TitlePauseOverlay;
        Visible = !(_titlePause?.IsInMainMenu ?? false);
        if (Visible) UpdateHighlights();
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if ((_titlePause?.IsBlockingGameplay ?? false) || (_dialogue?.IsOpen ?? false)) return;
        if (e is not InputEventKey { Pressed: true, Echo: false } k) return;

        int slotIdx = k.Keycode switch
        {
            Key.Key1 => 0,
            Key.Key2 => 1,
            Key.Key3 => 2,
            Key.Key4 => 3,
            Key.Key5 => 4,
            Key.Key6 => 5,
            Key.Key7 => 6,
            Key.Key8 => 7,
            Key.Key9 => 8,
            _ => -1,
        };
        if (slotIdx < 0) return;

        ActivateSlot(slotIdx);
        GetViewport().SetInputAsHandled();
    }

    public void Refresh()
    {
        var g = GameSession.Instance;
        if (g == null) return;

        // Slot 1: Equipped Rod
        string shortRod = ShortName(g.CurrentRod.Name, 9);
        SetSlotContent(0, "/|", shortRod, UiTheme.AccentCyan);

        // Slot 2: Bestiary
        SetSlotContent(1, "[=]", $"Book {g.Profile.Bestiary.Count}/{g.Db.Fish.Count}", UiTheme.AccentGold);

        // Slot 3: Fish Bag
        SetSlotContent(2, "<><", $"Bag ({g.Profile.Inventory.Count})", UiTheme.AccentMint);

        // Slot 4: Equipment & Shop
        SetSlotContent(3, "[$]", "Equip", UiTheme.TextSecondary);

        // Slots 5..8: Owned Baits
        var ownedBaits = g.Db.Baits.Values
            .Where(b => g.Profile.BaitCounts.GetValueOrDefault(b.Id) > 0)
            .OrderBy(b => b.Name)
            .ToList();

        for (int s = 4; s <= 7; s++)
        {
            int bi = s - 4;
            if (bi < ownedBaits.Count)
            {
                var bait = ownedBaits[bi];
                int qty = g.Profile.BaitCounts.GetValueOrDefault(bait.Id);
                _slotBaitIds[s] = bait.Id;
                SetSlotContent(s, "~o", $"{ShortName(bait.Name, 6)} x{qty}", UiTheme.TextPrimary);
            }
            else
            {
                _slotBaitIds[s] = null;
                SetSlotContent(s, "·", "", UiTheme.TextMuted);
            }
        }

        // Slot 9: Quest Book (lights up gold when a reward is ready to claim)
        _slotBaitIds[8] = null;
        bool hasClaim = g.Profile.HasAnyClaimableQuest();
        SetSlotContent(8, hasClaim ? "[!]" : "[Q]", hasClaim ? "Claim!" : "Quests", hasClaim ? UiTheme.AccentGold : UiTheme.AccentCyan);

        UpdateHighlights();
    }

    private void ActivateSlot(int index)
    {
        _menu ??= GetTree().GetFirstNodeInGroup("menu_overlay") as MenuOverlay;
        var g = GameSession.Instance;
        if (g == null) return;

        AudioManager.Instance?.PlaySfx("ui_click", volumeDb: -6f);

        switch (index)
        {
            case 0:
                // Hold equipped rod -> close any open drawer so player is ready to cast.
                _menu?.Close();
                _quests?.Close();
                _dialogue?.Close();
                break;
            case 1:
                _quests?.Close();
                _menu?.Toggle(MenuTab.Bestiary);
                break;
            case 2:
                _quests?.Close();
                _menu?.Toggle(MenuTab.Bag);
                break;
            case 3:
                _quests?.Close();
                _menu?.Toggle(MenuTab.Shop);
                break;
            case >= 4 and <= 7:
                string? baitId = _slotBaitIds[index];
                if (baitId != null)
                {
                    // Toggle bait on/off if already equipped, otherwise equip it.
                    g.EquipBait(g.Profile.EquippedBaitId == baitId ? null : baitId);
                }
                break;
            case 8:
                _quests?.Toggle();
                break;
        }
        UpdateHighlights();
    }

    private void UpdateHighlights()
    {
        var g = GameSession.Instance;
        var tab = _menu?.ActiveTab ?? MenuTab.None;

        bool questsOpen = _quests?.IsOpen ?? false;

        for (int i = 0; i < SlotCount; i++)
        {
            bool active = i switch
            {
                0 => tab == MenuTab.None && !questsOpen,
                1 => tab == MenuTab.Bestiary,
                2 => tab == MenuTab.Bag,
                3 => tab == MenuTab.Shop,
                >= 4 and <= 7 => _slotBaitIds[i] != null && g?.Profile.EquippedBaitId == _slotBaitIds[i],
                8 => questsOpen,
                _ => false,
            };

            bool hasItem = i <= 3 || i == 8 || _slotBaitIds[i] != null;
            var border = active ? UiTheme.BorderAccent : (hasItem ? UiTheme.BorderMuted : new Color("2a3a58", 0.35f));
            var bg = active ? UiTheme.BgSlotActive : UiTheme.BgSlot;
            _slots[i].AddThemeStyleboxOverride("normal", UiTheme.MakeBox(bg, border, padX: 4, padY: 4, borderW: active ? 2 : 1));
            _keyLabels[i].AddThemeColorOverride("font_color", active ? UiTheme.AccentCyan : UiTheme.TextMuted);
        }
    }

    private void SetSlotContent(int i, string icon, string sub, Color iconColor)
    {
        _iconLabels[i].Text = icon;
        _iconLabels[i].AddThemeColorOverride("font_color", iconColor);
        _subLabels[i].Text = sub;
    }

    private void BuildBar()
    {
        int totalW = SlotCount * SlotW + (SlotCount - 1) * 6 + 16;
        var bar = UiTheme.MakePanel(UiTheme.BorderMuted, padX: 8, padY: 6, deep: true);
        bar.AnchorLeft = 0.5f;
        bar.AnchorRight = 0.5f;
        bar.AnchorTop = 1f;
        bar.AnchorBottom = 1f;
        bar.OffsetLeft = -totalW * 0.5f;
        bar.OffsetRight = totalW * 0.5f;
        bar.OffsetTop = -(SlotH + 22);
        bar.OffsetBottom = -10;
        bar.MouseFilter = MouseFilterEnum.Stop;

        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 6);

        for (int i = 0; i < SlotCount; i++)
        {
            int idx = i;
            var btn = new Button
            {
                CustomMinimumSize = new Vector2(SlotW, SlotH),
                FocusMode = FocusModeEnum.None,
            };
            btn.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(UiTheme.BgSlot, UiTheme.BorderMuted, 4, 4));
            btn.AddThemeStyleboxOverride("hover", UiTheme.MakeBox(UiTheme.BgSlotHover, UiTheme.BorderAccent, 4, 4));
            btn.AddThemeStyleboxOverride("pressed", UiTheme.MakeBox(UiTheme.BgSlotActive, UiTheme.AccentCyan, 4, 4));
            btn.Pressed += () => ActivateSlot(idx);

            var keyLbl = UiTheme.MakeLabel($"{i + 1}", 10, UiTheme.TextMuted);
            keyLbl.Position = new Vector2(5, 2);
            btn.AddChild(keyLbl);

            var iconLbl = UiTheme.MakeLabel("·", 15, UiTheme.TextPrimary);
            iconLbl.HorizontalAlignment = HorizontalAlignment.Center;
            iconLbl.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            iconLbl.OffsetTop = 10;
            iconLbl.OffsetBottom = -16;
            btn.AddChild(iconLbl);

            var subLbl = UiTheme.MakeLabel("", 10, UiTheme.TextSecondary);
            subLbl.HorizontalAlignment = HorizontalAlignment.Center;
            subLbl.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
            subLbl.OffsetTop = -16;
            subLbl.OffsetBottom = -2;
            btn.AddChild(subLbl);

            _slots[i] = btn;
            _keyLabels[i] = keyLbl;
            _iconLabels[i] = iconLbl;
            _subLabels[i] = subLbl;
            row.AddChild(btn);
        }

        bar.AddChild(row);
        AddChild(bar);
    }

    private static string ShortName(string name, int maxLen)
    {
        string first = name.Split(' ')[0];
        return first.Length <= maxLen ? first : first[..maxLen];
    }
}
