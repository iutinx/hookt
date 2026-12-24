#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hookt.Core.Content;
using Hookt.Core.Stats;

namespace Hookt.UI;

public enum MenuTab { None, Bag, Shop, Bestiary }

/// <summary>
/// Economy & collection overlay:
///  - Top-right quick buttons ([I] Bag, [B] Shop, [J] Bestiary)
///  - Centered dark monospace drawer for Inventory (sort/lock/sell), Shop (sell, buy/equip rods & bait),
///    and Bestiary (species discovery, record weight, mutations, hints).
/// </summary>
public partial class MenuOverlay : Control
{
    public MenuTab ActiveTab { get; private set; } = MenuTab.None;
    public bool IsOpen => ActiveTab != MenuTab.None;

    private enum SortMode { Value, Weight, Rarity }
    private SortMode _sort = SortMode.Value;

    private PanelContainer _modal = null!;
    private Label _titleLabel = null!;
    private Label _coinsLabel = null!;
    private HBoxContainer _toolbar = null!;
    private VBoxContainer _listBox = null!;
    private Button _btnBag = null!, _btnShop = null!, _btnBestiary = null!;
    private TitlePauseOverlay? _titlePause;

    public override void _Ready()
    {
        AddToGroup("menu_overlay");
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        BuildTopRightBar();
        BuildModal();

        if (GameSession.Instance != null)
            GameSession.Instance.ProfileChanged += Refresh;

        ParseCliMenu();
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
        switch (k.Keycode)
        {
            case Key.I:
            case Key.Tab:
                Toggle(MenuTab.Bag);
                GetViewport().SetInputAsHandled();
                break;
            case Key.B:
                Toggle(MenuTab.Shop);
                GetViewport().SetInputAsHandled();
                break;
            case Key.J:
                Toggle(MenuTab.Bestiary);
                GetViewport().SetInputAsHandled();
                break;
            case Key.Escape when IsOpen:
                Close();
                GetViewport().SetInputAsHandled();
                break;
        }
    }

    public void Toggle(MenuTab tab)
    {
        ActiveTab = ActiveTab == tab ? MenuTab.None : tab;
        _modal.Visible = IsOpen;
        Refresh();
    }

    public void Close()
    {
        ActiveTab = MenuTab.None;
        _modal.Visible = false;
        UpdateButtonHighlights();
    }

    private void Refresh()
    {
        UpdateButtonHighlights();
        if (!IsOpen || GameSession.Instance == null) return;

        var g = GameSession.Instance;
        _coinsLabel.Text = $"{g.Profile.Coins} coins";

        ClearChildren(_toolbar);
        ClearChildren(_listBox);

        switch (ActiveTab)
        {
            case MenuTab.Bag: BuildBagContent(); break;
            case MenuTab.Shop: BuildShopContent(); break;
            case MenuTab.Bestiary: BuildBestiaryContent(); break;
        }
    }

    private void BuildBagContent()
    {
        var g = GameSession.Instance;
        int unlockedVal = g.Profile.Inventory.Where(f => !f.Locked).Sum(f => f.Value);
        _titleLabel.Text = $"BAG  ({g.Profile.Inventory.Count} fish)";

        var sortBtn = MakeButton($"Sort: {_sort}", () =>
        {
            _sort = (SortMode)(((int)_sort + 1) % 3);
            Refresh();
        });
        _toolbar.AddChild(sortBtn);

        var sellAllBtn = MakeButton($"Sell All Unlocked (+{unlockedVal}c)", () => g.SellAllUnlocked(), accent: unlockedVal > 0);
        sellAllBtn.Disabled = unlockedVal == 0;
        _toolbar.AddChild(sellAllBtn);

        if (g.Profile.Inventory.Count == 0)
        {
            _listBox.AddChild(MakeLabel("Your bag is empty. Cast a line into the water!", 14, new Color("8c9bb8")));
            return;
        }

        var items = g.Profile.Inventory.AsEnumerable();
        items = _sort switch
        {
            SortMode.Weight => items.OrderByDescending(f => f.WeightKg),
            SortMode.Rarity => items.OrderByDescending(f => g.Db.Fish[f.FishId].Rarity).ThenByDescending(f => f.Value),
            _ => items.OrderByDescending(f => f.Value),
        };

        foreach (var item in items)
        {
            var fish = g.Db.Fish[item.FishId];
            var mut = item.MutationId is not null && g.Db.Mutations.TryGetValue(item.MutationId, out var m) ? m : null;
            string mutPrefix = mut is not null ? $"{mut.Name} " : "";

            var row = MakeRowContainer();
            var art = MakeLabel(fish.Glyph.Char, 15, new Color(mut?.Tint ?? fish.Glyph.Color));
            art.CustomMinimumSize = new Vector2(82, 0);
            row.AddChild(art);

            var info = MakeLabel(
                $"{mutPrefix}{fish.Name}  ({fish.Rarity})  ·  {item.WeightKg:F2} kg  ·  {item.Value}c",
                14, RarityColor(fish.Rarity));
            info.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(info);

            var lockBtn = MakeButton(item.Locked ? "Unlock" : "Lock", () => g.ToggleLock(item.InstanceId));
            row.AddChild(lockBtn);

            var sellBtn = MakeButton("Sell", () => g.SellFish(item.InstanceId), accent: !item.Locked);
            sellBtn.Disabled = item.Locked;
            row.AddChild(sellBtn);

            _listBox.AddChild(row);
        }
    }

    private void BuildShopContent()
    {
        var g = GameSession.Instance;
        _titleLabel.Text = "MERCHANT  —  RODS & BAIT";

        int unlockedVal = g.Profile.Inventory.Where(f => !f.Locked).Sum(f => f.Value);
        var sellAllBtn = MakeButton($"Sell All Fish (+{unlockedVal}c)", () => g.SellAllUnlocked(), accent: unlockedVal > 0);
        sellAllBtn.Disabled = unlockedVal == 0;
        _toolbar.AddChild(sellAllBtn);

        _listBox.AddChild(MakeLabel("RODS", 13, new Color("ffd166")));
        foreach (var rod in g.Db.Rods.Values.OrderBy(r => r.Price))
        {
            bool owned = g.Profile.OwnedRods.Contains(rod.Id);
            bool equipped = g.Profile.EquippedRodId == rod.Id;

            var row = MakeRowContainer();
            double ctrl = rod.Base.GetValueOrDefault(Stat.Control);
            double res = rod.Base.GetValueOrDefault(Stat.Resilience);
            double luck = rod.Base.GetValueOrDefault(Stat.Luck);
            string modDesc = FormatModifiers(rod.Modifiers);

            var text = MakeLabel(
                $"{rod.Name}\n  Ctrl {ctrl:F2} · Res {res:F0} · Luck {luck:F0}" + (modDesc.Length > 0 ? $" · {modDesc}" : ""),
                13, equipped ? new Color("9ff7ff") : new Color("dce4f2"));
            text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(text);

            if (equipped)
            {
                var b = MakeButton("Equipped", () => { });
                b.Disabled = true;
                row.AddChild(b);
            }
            else if (owned)
            {
                row.AddChild(MakeButton("Equip", () => g.EquipRod(rod.Id), accent: true));
            }
            else
            {
                bool canAfford = g.Profile.Coins >= rod.Price;
                var b = MakeButton($"Buy {rod.Price}c", () => g.BuyRod(rod.Id), accent: canAfford);
                b.Disabled = !canAfford;
                row.AddChild(b);
            }
            _listBox.AddChild(row);
        }

        _listBox.AddChild(MakeLabel("\nBAIT", 13, new Color("ffd166")));
        foreach (var bait in g.Db.Baits.Values.OrderBy(b => b.Price))
        {
            int count = g.Profile.BaitCounts.GetValueOrDefault(bait.Id);
            bool equipped = g.Profile.EquippedBaitId == bait.Id;
            string modDesc = FormatModifiers(bait.Modifiers);

            var row = MakeRowContainer();
            var text = MakeLabel(
                $"{bait.Name}  (owned: {count})\n  +{bait.Stack} per pack · {modDesc}",
                13, equipped ? new Color("9ff7ff") : new Color("dce4f2"));
            text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(text);

            bool canAfford = g.Profile.Coins >= bait.Price;
            var buyBtn = MakeButton($"Buy +{bait.Stack} ({bait.Price}c)", () => g.BuyBait(bait.Id), accent: canAfford);
            buyBtn.Disabled = !canAfford;
            row.AddChild(buyBtn);

            if (equipped)
                row.AddChild(MakeButton("Unequip", () => g.EquipBait(null)));
            else if (count > 0)
                row.AddChild(MakeButton("Equip", () => g.EquipBait(bait.Id), accent: true));

            _listBox.AddChild(row);
        }
    }

    private void BuildBestiaryContent()
    {
        var g = GameSession.Instance;
        int discovered = g.Profile.Bestiary.Count;
        int total = g.Db.Fish.Count;
        _titleLabel.Text = $"BESTIARY  ({discovered} / {total} discovered)";

        foreach (var fish in g.Db.Fish.Values.OrderBy(f => f.Rarity).ThenBy(f => f.BaseValue))
        {
            bool found = g.Profile.Bestiary.TryGetValue(fish.Id, out var entry);
            var row = MakeRowContainer();

            var art = MakeLabel(found ? fish.Glyph.Char : "  ???  ", 15, found ? new Color(fish.Glyph.Color) : new Color("5a6680"));
            art.CustomMinimumSize = new Vector2(82, 0);
            row.AddChild(art);

            string body;
            if (found)
            {
                string muts = entry!.MutationsFound.Count > 0
                    ? " · Muts: " + string.Join(", ", entry.MutationsFound.Select(id => g.Db.Mutations.TryGetValue(id, out var m) ? m.Name : id))
                    : "";
                body = $"{fish.Name} ({fish.Rarity})  ·  Caught: {entry.CaughtCount}  ·  Record: {entry.RecordWeightKg:F2} kg{muts}\n  {fish.Lore}";
            }
            else
            {
                string hint = fish.Tags.Length > 0 ? string.Join(", ", fish.Tags) : "anywhere";
                body = $"???  ({fish.Rarity})  ·  Hint: {hint}";
            }

            var lbl = MakeLabel(body, 13, found ? RarityColor(fish.Rarity) : new Color("6e7d99"));
            lbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            lbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            row.AddChild(lbl);
            _listBox.AddChild(row);
        }
    }

    private static string FormatModifiers(Modifier[] mods)
    {
        if (mods.Length == 0) return "";
        return string.Join(", ", mods.Select(m =>
        {
            string val = m.Type == ModifierType.Flat ? $"+{m.Value:F0}" : $"+{m.Value:F0}%";
            string cond = "";
            if (m.Condition?.TimeOfDay is not null) cond = $" ({m.Condition.TimeOfDay})";
            else if (m.Condition?.Weather is not null) cond = $" ({m.Condition.Weather})";
            else if (m.Condition?.Zone is not null) cond = $" ({m.Condition.Zone})";
            return $"{val} {m.Stat}{cond}";
        }));
    }

    private void BuildTopRightBar()
    {
        var bar = new HBoxContainer
        {
            AnchorLeft = 1f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = -310,
            OffsetRight = -14,
            OffsetTop = 14,
            OffsetBottom = 46,
            Alignment = BoxContainer.AlignmentMode.End,
        };
        bar.AddThemeConstantOverride("separation", 6);

        _btnBag = MakeButton("[I] Bag", () => Toggle(MenuTab.Bag));
        _btnShop = MakeButton("[B] Shop", () => Toggle(MenuTab.Shop));
        _btnBestiary = MakeButton("[J] Bestiary", () => Toggle(MenuTab.Bestiary));
        bar.AddChild(_btnBag);
        bar.AddChild(_btnShop);
        bar.AddChild(_btnBestiary);
        AddChild(bar);
    }

    private void BuildModal()
    {
        _modal = new PanelContainer
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.5f,
            AnchorBottom = 0.5f,
            OffsetLeft = -340,
            OffsetRight = 340,
            OffsetTop = -220,
            OffsetBottom = 220,
            Visible = false,
            MouseFilter = MouseFilterEnum.Stop,
        };
        _modal.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color("050918", 0.94f),
            BorderColor = new Color("7aa2e3", 0.55f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 16,
            ContentMarginRight = 16,
            ContentMarginTop = 14,
            ContentMarginBottom = 14,
        });

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 10);

        var header = new HBoxContainer();
        _titleLabel = MakeLabel("", 16, new Color("e6efff"));
        _titleLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _coinsLabel = MakeLabel("0 coins", 15, new Color("ffd166"));
        var closeBtn = MakeButton("X", Close);
        header.AddChild(_titleLabel);
        header.AddChild(_coinsLabel);
        header.AddChild(closeBtn);
        root.AddChild(header);

        _toolbar = new HBoxContainer();
        _toolbar.AddThemeConstantOverride("separation", 8);
        root.AddChild(_toolbar);

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        _listBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _listBox.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(_listBox);
        root.AddChild(scroll);

        _modal.AddChild(root);
        AddChild(_modal);
    }

    private void UpdateButtonHighlights()
    {
        _btnBag.Modulate = ActiveTab == MenuTab.Bag ? new Color("9ff7ff") : Colors.White;
        _btnShop.Modulate = ActiveTab == MenuTab.Shop ? new Color("9ff7ff") : Colors.White;
        _btnBestiary.Modulate = ActiveTab == MenuTab.Bestiary ? new Color("9ff7ff") : Colors.White;
    }

    private static HBoxContainer MakeRowContainer()
    {
        var h = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        h.AddThemeConstantOverride("separation", 8);
        return h;
    }

    private static Button MakeButton(string text, Action onClick, bool accent = false)
    {
        var b = new Button { Text = text, FocusMode = FocusModeEnum.None };
        b.AddThemeFontSizeOverride("font_size", 13);
        var style = new StyleBoxFlat
        {
            BgColor = accent ? new Color("16344a") : new Color("0e1629"),
            BorderColor = accent ? new Color("7ce8ff", 0.7f) : new Color("5a6f96", 0.45f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ContentMarginTop = 4,
            ContentMarginBottom = 4,
        };
        b.AddThemeStyleboxOverride("normal", style);
        b.AddThemeStyleboxOverride("hover", new StyleBoxFlat
        {
            BgColor = new Color("1f425e"),
            BorderColor = new Color("9ff7ff", 0.9f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ContentMarginTop = 4,
            ContentMarginBottom = 4,
        });
        b.Pressed += () =>
        {
            AudioManager.Instance?.PlaySfx("ui_click", volumeDb: -6f);
            onClick();
        };
        return b;
    }

    private static Label MakeLabel(string text, int fontSize, Color color)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", fontSize);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }

    private static void ClearChildren(Node parent)
    {
        foreach (Node c in parent.GetChildren())
            c.QueueFree();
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

    private void ParseCliMenu()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (!arg.StartsWith("--menu=", StringComparison.OrdinalIgnoreCase)) continue;
            string v = arg["--menu=".Length..].ToLowerInvariant();
            if (v == "bag") Toggle(MenuTab.Bag);
            else if (v == "shop") Toggle(MenuTab.Shop);
            else if (v == "bestiary") Toggle(MenuTab.Bestiary);
        }
    }
}
