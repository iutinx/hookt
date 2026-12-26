#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hookt.Core.Content;
using Hookt.Core.Economy;
using Hookt.Core.Stats;

namespace Hookt.UI;

public enum MenuTab { None, Bag, Shop, Bestiary }

/// <summary>
/// Fisch-inspired dark translucent ASCII-overlay UI drawers:
///  - Bestiary & Rod Journal: Left location filter, 4-col square ASCII-art grid, Right detail card, footer %
///  - Equipment & Shop: Tall vertical Rod stat cards + Right Baits sidebar with ASCII art
///  - Fish Bag: Left color-coded Sort By pills, Top Sell All + Search bar, 5-col square tile grid
/// </summary>
public partial class MenuOverlay : Control
{
    public MenuTab ActiveTab { get; private set; } = MenuTab.None;
    public bool IsOpen => ActiveTab != MenuTab.None;

    private enum SortMode { Weight, Favorite, Rarity, Name, Value }
    private enum GearSidebarTab { Baits, Bobbers, Lanterns }
    private SortMode _sort = SortMode.Value;
    private GearSidebarTab _gearTab = GearSidebarTab.Baits;
    private string _searchQuery = "";
    private string _zoneFilter = "All";
    private bool _journalShowRods;
    private string? _selectedJournalId;

    private Control _rootContainer = null!;
    private TitlePauseOverlay? _titlePause;

    public override void _Ready()
    {
        AddToGroup("menu_overlay");
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        _rootContainer = new Control
        {
            Visible = false,
            MouseFilter = MouseFilterEnum.Stop,
        };
        _rootContainer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_rootContainer);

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

    public void Open(MenuTab tab)
    {
        if (tab != MenuTab.None)
        {
            (GetTree().GetFirstNodeInGroup("quest_book_overlay") as QuestBookOverlay)?.Close();
            (GetTree().GetFirstNodeInGroup("dialogue_overlay") as DialogueOverlay)?.Close();
        }
        ActiveTab = tab;
        _searchQuery = "";
        _rootContainer.Visible = IsOpen;
        Refresh();
    }

    public void Toggle(MenuTab tab)
    {
        Open(ActiveTab == tab ? MenuTab.None : tab);
    }

    public void Close()
    {
        ActiveTab = MenuTab.None;
        _rootContainer.Visible = false;
    }

    private void Refresh()
    {
        if (!IsOpen || GameSession.Instance == null) return;
        ClearChildren(_rootContainer);

        // Subtle dark backdrop dimmer behind the drawer.
        var dim = new ColorRect { Color = new Color("03060d", 0.52f), MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _rootContainer.AddChild(dim);

        switch (ActiveTab)
        {
            case MenuTab.Bestiary: BuildBestiaryView(); break;
            case MenuTab.Shop: BuildEquipmentShopView(); break;
            case MenuTab.Bag: BuildBagView(); break;
        }
    }

    // =========================================================================
    // 1. BESTIARY & ROD JOURNAL (Fisch format: Sidebar + 4-col Grid + Detail)
    // =========================================================================
    private void BuildBestiaryView()
    {
        var g = GameSession.Instance;
        var frame = MakeCenteredWindow(980, 520);
        var outer = new VBoxContainer();
        outer.AddThemeConstantOverride("separation", 10);

        // --- Top header bar ---
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 10);
        string titleTxt = _journalShowRods ? "Rod Journal" : "Bestiary";
        header.AddChild(UiTheme.MakeLabel(titleTxt, 20, UiTheme.TextPrimary));
        var sub = UiTheme.MakeLabel(_journalShowRods ? "[All]" : $"[{_zoneFilter}]", 15, UiTheme.AccentAmber);
        sub.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        header.AddChild(sub);

        header.AddChild(MakeTabBtn("Fish", !_journalShowRods, UiTheme.BorderAccent, () =>
        {
            _journalShowRods = false;
            _selectedJournalId = null;
            Refresh();
        }));
        header.AddChild(MakeTabBtn("Rods", _journalShowRods, new Color("c78cff"), () =>
        {
            _journalShowRods = true;
            _selectedJournalId = null;
            Refresh();
        }));
        header.AddChild(MakeCloseBtn());
        outer.AddChild(header);

        // --- Main 3-column body ---
        var body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 10);

        // Left: Locations / Filter sidebar
        var leftCol = new VBoxContainer { CustomMinimumSize = new Vector2(165, 0) };
        leftCol.AddThemeConstantOverride("separation", 6);
        string[] filters = ["All", "Shallow", "Deep", "Night", "Rain"];
        foreach (string f in filters)
        {
            string filter = f;
            bool active = _zoneFilter == filter;
            var btn = UiTheme.MakeButton(filter, () => { _zoneFilter = filter; Refresh(); }, accent: active, fontSize: 12, padX: 10, padY: 7);
            btn.Alignment = HorizontalAlignment.Left;
            leftCol.AddChild(btn);
        }
        body.AddChild(leftCol);

        // Center: Search + 4-column square ASCII-art grid
        var centerCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        centerCol.AddThemeConstantOverride("separation", 8);

        var search = MakeSearchInput(_journalShowRods ? "Search Rods.." : "Search Fish..");
        centerCol.AddChild(search);

        var scroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        var grid = new GridContainer { Columns = 4, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);

        if (_journalShowRods)
            PopulateRodJournalGrid(grid, g);
        else
            PopulateFishBestiaryGrid(grid, g);

        scroll.AddChild(grid);
        centerCol.AddChild(scroll);

        // Footer completion bar
        float pct = _journalShowRods
            ? (g.Db.Rods.Count > 0 ? 100f * g.Profile.OwnedRods.Count / g.Db.Rods.Count : 0f)
            : (g.Db.Fish.Count > 0 ? 100f * g.Profile.Bestiary.Count / g.Db.Fish.Count : 0f);
        int shinyFound = g.Profile.Bestiary.Values.Count(e => e.MutationsFound.Contains("mut_shiny"));
        int sparkFound = g.Profile.Bestiary.Values.Count(e => e.MutationsFound.Contains("mut_sparkling"));
        float shinyPct = g.Db.Fish.Count > 0 ? 100f * shinyFound / g.Db.Fish.Count : 0f;
        float sparkPct = g.Db.Fish.Count > 0 ? 100f * sparkFound / g.Db.Fish.Count : 0f;
        string footTxt = _journalShowRods
            ? $"{pct:F1}% Completed [Rods]   ·   {g.Profile.OwnedRods.Count}/{g.Db.Rods.Count} Unlocked"
            : $"{pct:F1}% Completed [Starter Island]   ·   {g.Profile.Bestiary.Count}/{g.Db.Fish.Count} Species   ·   {sparkPct:F0}% Sparkling   {shinyPct:F0}% Shiny";
        centerCol.AddChild(UiTheme.MakeLabel(footTxt, 12, UiTheme.TextSecondary));
        body.AddChild(centerCol);

        // Right: Large detail card inspector
        var detailPanel = UiTheme.MakePanel(UiTheme.BorderMuted, padX: 14, padY: 14, deep: true);
        detailPanel.CustomMinimumSize = new Vector2(245, 0);
        detailPanel.MouseFilter = MouseFilterEnum.Stop;
        var detailV = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Begin };
        detailV.AddThemeConstantOverride("separation", 8);

        if (_journalShowRods)
            BuildRodDetail(detailV, g);
        else
            BuildFishDetail(detailV, g);

        detailPanel.AddChild(detailV);
        body.AddChild(detailPanel);

        outer.AddChild(body);
        frame.AddChild(outer);
        _rootContainer.AddChild(frame);
    }

    private void PopulateFishBestiaryGrid(GridContainer grid, GameSession g)
    {
        var items = g.Db.Fish.Values
            .Where(f => MatchesZoneFilter(f) && MatchesSearch(f.Name))
            .OrderBy(f => f.Rarity).ThenBy(f => f.BaseValue)
            .ToList();

        if (_selectedJournalId == null && items.Count > 0)
            _selectedJournalId = items[0].Id;

        foreach (var fish in items)
        {
            bool found = g.Profile.Bestiary.ContainsKey(fish.Id);
            bool selected = _selectedJournalId == fish.Id;
            var rCol = UiTheme.RarityColor(fish.Rarity);
            Color border = selected ? UiTheme.BorderAccent : (found ? new Color(rCol.R, rCol.G, rCol.B, 0.45f) : UiTheme.BorderMuted);

            var card = MakeSquareCard(124, 118, border, () => { _selectedJournalId = fish.Id; Refresh(); });
            var v = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
            v.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            v.OffsetLeft = 6;
            v.OffsetRight = -6;
            v.OffsetTop = 6;
            v.OffsetBottom = -6;
            v.AddThemeConstantOverride("separation", 4);

            var preview = ItemArtGenerator.MakeAsciiPreview(fish.Id, new Vector2(108, 70), new Vector2(32, 20), silhouette: !found);
            preview.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
            preview.SizeFlagsVertical = SizeFlags.ExpandFill;
            v.AddChild(preview);

            var nameLbl = UiTheme.MakeLabel(found ? fish.Name : "???", 12, found ? rCol : UiTheme.TextMuted);
            nameLbl.HorizontalAlignment = HorizontalAlignment.Center;
            v.AddChild(nameLbl);

            card.AddChild(v);
            grid.AddChild(card);
        }
    }

    private void PopulateRodJournalGrid(GridContainer grid, GameSession g)
    {
        var rods = g.Db.Rods.Values
            .Where(r => MatchesSearch(r.Name))
            .OrderBy(r => r.Price)
            .ToList();

        if (_selectedJournalId == null && rods.Count > 0)
            _selectedJournalId = rods[0].Id;

        foreach (var rod in rods)
        {
            bool owned = g.Profile.OwnedRods.Contains(rod.Id);
            bool selected = _selectedJournalId == rod.Id;
            Color border = selected ? new Color("c78cff") : (owned ? UiTheme.BorderAccent : UiTheme.BorderMuted);

            var card = MakeSquareCard(124, 118, border, () => { _selectedJournalId = rod.Id; Refresh(); });
            var v = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
            v.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            v.OffsetLeft = 6;
            v.OffsetRight = -6;
            v.OffsetTop = 6;
            v.OffsetBottom = -6;
            v.AddThemeConstantOverride("separation", 4);

            var preview = ItemArtGenerator.MakeAsciiPreview(rod.Id, new Vector2(76, 78), new Vector2(20, 26), silhouette: !owned);
            preview.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
            preview.SizeFlagsVertical = SizeFlags.ExpandFill;
            v.AddChild(preview);

            var nameLbl = UiTheme.MakeLabel(owned ? rod.Name : "???", 11, owned ? UiTheme.TextPrimary : UiTheme.TextMuted);
            nameLbl.HorizontalAlignment = HorizontalAlignment.Center;
            v.AddChild(nameLbl);

            card.AddChild(v);
            grid.AddChild(card);
        }
    }

    private void BuildFishDetail(VBoxContainer v, GameSession g)
    {
        if (_selectedJournalId == null || !g.Db.Fish.TryGetValue(_selectedJournalId, out var fish))
        {
            v.AddChild(UiTheme.MakeLabel("Select a species", 12, UiTheme.TextMuted));
            return;
        }
        bool found = g.Profile.Bestiary.TryGetValue(fish.Id, out var entry);
        var rCol = UiTheme.RarityColor(fish.Rarity);

        var preview = ItemArtGenerator.MakeAsciiPreview(fish.Id, new Vector2(210, 136), new Vector2(46, 28), silhouette: !found);
        preview.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        v.AddChild(preview);

        var title = UiTheme.MakeLabel(found ? fish.Name : "???", 16, found ? rCol : UiTheme.TextMuted);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        v.AddChild(title);

        var rTag = UiTheme.MakeLabel(UiTheme.RarityTag(fish.Rarity), 11, rCol);
        rTag.HorizontalAlignment = HorizontalAlignment.Center;
        v.AddChild(rTag);
        v.AddChild(UiTheme.MakeDivider());

        string habitat = fish.Tags.Length > 0 ? string.Join(", ", fish.Tags) : "anywhere";
        v.AddChild(UiTheme.MakeLabel($"Habitat: {habitat}", 12, UiTheme.AccentAmber));

        if (found)
        {
            v.AddChild(UiTheme.MakeLabel($"Caught: {entry!.CaughtCount}", 12, UiTheme.TextPrimary));
            v.AddChild(UiTheme.MakeLabel($"Record: {entry.RecordWeightKg:F2} kg", 12, UiTheme.TextPrimary));
            v.AddChild(UiTheme.MakeLabel($"Base Value: {fish.BaseValue} C$", 12, UiTheme.AccentMint));
            if (entry.MutationsFound.Count > 0)
            {
                string muts = string.Join(", ", entry.MutationsFound.Select(id => g.Db.Mutations.TryGetValue(id, out var m) ? m.Name : id));
                var mLbl = UiTheme.MakeLabel($"Mutations: {muts}", 11, UiTheme.AccentCyan);
                mLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                v.AddChild(mLbl);
            }
            v.AddChild(UiTheme.MakeDivider());
            var lore = UiTheme.MakeLabel($"\"{fish.Lore}\"", 11, UiTheme.TextSecondary);
            lore.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            v.AddChild(lore);
        }
        else
        {
            var hint = UiTheme.MakeLabel("Undiscovered silhouette.\nFish in the matching habitat & weather to record this species.", 11, UiTheme.TextMuted);
            hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            v.AddChild(hint);
        }
    }

    private void BuildRodDetail(VBoxContainer v, GameSession g)
    {
        if (_selectedJournalId == null || !g.Db.Rods.TryGetValue(_selectedJournalId, out var rod))
        {
            v.AddChild(UiTheme.MakeLabel("Select a rod", 12, UiTheme.TextMuted));
            return;
        }
        bool owned = g.Profile.OwnedRods.Contains(rod.Id);
        bool equipped = g.Profile.EquippedRodId == rod.Id;

        v.AddChild(UiTheme.MakeLabel($"Control:    {rod.Base.GetValueOrDefault(Stat.Control):F2}", 12, UiTheme.TextPrimary));
        v.AddChild(UiTheme.MakeLabel($"Luck:       {rod.Base.GetValueOrDefault(Stat.Luck):F0}%", 12, UiTheme.TextPrimary));
        v.AddChild(UiTheme.MakeLabel($"Bite Speed: {rod.Base.GetValueOrDefault(Stat.BiteSpeed):F2}x", 12, UiTheme.TextPrimary));
        v.AddChild(UiTheme.MakeLabel($"Resilience: {rod.Base.GetValueOrDefault(Stat.Resilience):F0}", 12, UiTheme.TextPrimary));

        var preview = ItemArtGenerator.MakeAsciiPreview(rod.Id, new Vector2(115, 160), new Vector2(22, 34), silhouette: !owned);
        preview.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        v.AddChild(preview);

        var title = UiTheme.MakeLabel(owned ? rod.Name : "???", 15, owned ? UiTheme.TextPrimary : UiTheme.TextMuted);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        v.AddChild(title);

        string rodInfo = FormatModifiers(rod.Modifiers);
        if (string.IsNullOrEmpty(rodInfo)) rodInfo = $"Enchant Slots: {rod.EnchantSlots}";
        var desc = UiTheme.MakeLabel(owned ? rodInfo : $"Cost: {rod.Price} C$ in Equipment", 11, UiTheme.TextSecondary);
        desc.HorizontalAlignment = HorizontalAlignment.Center;
        desc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        v.AddChild(desc);

        if (owned && !equipped)
            v.AddChild(UiTheme.MakeButton("[Equip]", () => g.EquipRod(rod.Id), accent: true));
    }

    // =========================================================================
    // 2. EQUIPMENT & SHOP (Fisch format: Tall Rod Cards + Right Baits Sidebar)
    // =========================================================================
    private void BuildEquipmentShopView()
    {
        var g = GameSession.Instance;
        var frame = MakeCenteredWindow(980, 520);
        var outer = new VBoxContainer();
        outer.AddThemeConstantOverride("separation", 10);

        // Top bar
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 12);
        header.AddChild(UiTheme.MakeLabel("Fishing Rods & Equipment", 19, UiTheme.TextPrimary));
        var unlockedLbl = UiTheme.MakeLabel($"{g.Profile.OwnedRods.Count}/{g.Db.Rods.Count} Unlocked", 13, UiTheme.TextSecondary);
        unlockedLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        header.AddChild(unlockedLbl);
        header.AddChild(UiTheme.MakeLabel($"{g.Profile.Coins:N0} C$", 16, UiTheme.AccentGold));
        header.AddChild(MakeCloseBtn());
        outer.AddChild(header);

        var split = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        split.AddThemeConstantOverride("separation", 12);

        // Left: Horizontal row of tall vertical Rod cards
        var rodScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        var rodRow = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        rodRow.AddThemeConstantOverride("separation", 10);

        foreach (var rod in g.Db.Rods.Values.OrderBy(r => r.Price))
        {
            bool owned = g.Profile.OwnedRods.Contains(rod.Id);
            bool equipped = g.Profile.EquippedRodId == rod.Id;
            bool canAfford = g.Profile.Coins >= rod.Price;

            Color cardBorder = equipped ? UiTheme.BorderAccent : (owned ? UiTheme.BorderAmber : UiTheme.BorderMuted);
            var card = UiTheme.MakePanel(cardBorder, padX: 12, padY: 12, deep: true);
            card.CustomMinimumSize = new Vector2(210, 420);
            card.MouseFilter = MouseFilterEnum.Stop;

            var cv = new VBoxContainer();
            cv.AddThemeConstantOverride("separation", 4);

            cv.AddChild(UiTheme.MakeLabel($"Bite Speed: {rod.Base.GetValueOrDefault(Stat.BiteSpeed):F2}x", 11, UiTheme.TextSecondary));
            cv.AddChild(UiTheme.MakeLabel($"Luck:       {rod.Base.GetValueOrDefault(Stat.Luck):F0}%", 11, UiTheme.TextSecondary));
            cv.AddChild(UiTheme.MakeLabel($"Control:    {rod.Base.GetValueOrDefault(Stat.Control):F2}", 11, UiTheme.TextSecondary));
            cv.AddChild(UiTheme.MakeLabel($"Resilience: {rod.Base.GetValueOrDefault(Stat.Resilience):F0}", 11, UiTheme.TextSecondary));

            var art = ItemArtGenerator.MakeAsciiPreview(rod.Id, new Vector2(120, 175), new Vector2(24, 38), silhouette: false);
            art.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
            art.SizeFlagsVertical = SizeFlags.ExpandFill;
            cv.AddChild(art);

            var rName = UiTheme.MakeLabel($"[{rod.Name}]", 13, equipped ? UiTheme.AccentCyan : UiTheme.TextPrimary);
            rName.HorizontalAlignment = HorizontalAlignment.Center;
            cv.AddChild(rName);

            var ench = g.Profile.GetRodEnchant(rod.Id);
            if (ench != null)
            {
                var enchLbl = UiTheme.MakeLabel($"★ {ench.Name} ★", 11, new Color(ench.ColorHex));
                enchLbl.HorizontalAlignment = HorizontalAlignment.Center;
                cv.AddChild(enchLbl);
            }

            string modTxt = FormatModifiers(rod.Modifiers);
            if (string.IsNullOrEmpty(modTxt)) modTxt = $"Cast: {rod.Base.GetValueOrDefault(Stat.CastDistance):F1}x";
            var desc = UiTheme.MakeLabel(modTxt, 10, UiTheme.TextMuted);
            desc.HorizontalAlignment = HorizontalAlignment.Center;
            desc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            desc.CustomMinimumSize = new Vector2(0, 34);
            cv.AddChild(desc);

            if (equipped)
            {
                var eqBtn = UiTheme.MakeButton("[Equipped]", () => { }, accent: false, fontSize: 12);
                eqBtn.Disabled = true;
                cv.AddChild(eqBtn);
            }
            else if (owned)
            {
                cv.AddChild(MakeGreenBtn("[Equip]", () => g.EquipRod(rod.Id)));
            }
            else
            {
                var buyBtn = MakeGreenBtn($"[Buy · {rod.Price} C$]", () => g.BuyRod(rod.Id));
                buyBtn.Disabled = !canAfford;
                cv.AddChild(buyBtn);
            }

            card.AddChild(cv);
            rodRow.AddChild(card);
        }

        rodScroll.AddChild(rodRow);
        split.AddChild(rodScroll);

        // Right: Baits / Bobbers / Lanterns sidebar (matching Fisch Equipment layout)
        var baitPanel = UiTheme.MakePanel(UiTheme.BorderMuted, padX: 12, padY: 10, deep: true);
        baitPanel.CustomMinimumSize = new Vector2(280, 0);
        baitPanel.MouseFilter = MouseFilterEnum.Stop;
        var bv = new VBoxContainer();
        bv.AddThemeConstantOverride("separation", 8);

        var tabRow = new HBoxContainer();
        tabRow.AddThemeConstantOverride("separation", 4);
        tabRow.AddChild(MakeGearTabBtn("[Baits]", GearSidebarTab.Baits));
        tabRow.AddChild(MakeGearTabBtn("[Bobbers]", GearSidebarTab.Bobbers));
        tabRow.AddChild(MakeGearTabBtn("[Lanterns]", GearSidebarTab.Lanterns));
        bv.AddChild(tabRow);
        bv.AddChild(UiTheme.MakeDivider());

        var baitScroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        var baitList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        baitList.AddThemeConstantOverride("separation", 8);

        if (_gearTab == GearSidebarTab.Baits)
        {
            foreach (var bait in g.Db.Baits.Values.OrderBy(b => b.Price))
            {
                int count = g.Profile.BaitCounts.GetValueOrDefault(bait.Id);
                bool equipped = g.Profile.EquippedBaitId == bait.Id;
                bool canAfford = g.Profile.Coins >= bait.Price;

                var bc = UiTheme.MakePanel(equipped ? UiTheme.BorderAccent : UiTheme.BorderMuted, padX: 10, padY: 8, deep: false);
                bc.MouseFilter = MouseFilterEnum.Stop;
                var bcv = new VBoxContainer();
                bcv.AddThemeConstantOverride("separation", 4);

                var modLbl = UiTheme.MakeLabel(FormatModifiers(bait.Modifiers), 10, UiTheme.TextSecondary);
                modLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                bcv.AddChild(modLbl);

                var bArt = ItemArtGenerator.MakeAsciiPreview(bait.Id, new Vector2(60, 60), new Vector2(18, 18));
                bArt.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
                bcv.AddChild(bArt);

                var bName = UiTheme.MakeLabel($"[{bait.Name}]  x{count}", 12, equipped ? UiTheme.AccentCyan : UiTheme.TextPrimary);
                bName.HorizontalAlignment = HorizontalAlignment.Center;
                bcv.AddChild(bName);

                var btnRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
                btnRow.AddThemeConstantOverride("separation", 6);
                var buyB = MakeGreenBtn($"Buy +{bait.Stack} ({bait.Price} C$)", () => g.BuyBait(bait.Id));
                buyB.Disabled = !canAfford;
                btnRow.AddChild(buyB);

                if (equipped)
                    btnRow.AddChild(UiTheme.MakeButton("Off", () => g.EquipBait(null), fontSize: 11, padX: 8, padY: 4));
                else if (count > 0)
                    btnRow.AddChild(MakeGreenBtn("Equip", () => g.EquipBait(bait.Id)));

                bcv.AddChild(btnRow);
                bc.AddChild(bcv);
                baitList.AddChild(bc);
            }
        }
        else if (_gearTab == GearSidebarTab.Bobbers)
        {
            foreach (var bob in GearCatalog.Bobbers)
            {
                bool owned = g.Profile.OwnedBobbers.Contains(bob.Id);
                bool equipped = g.Profile.EquippedBobberId == bob.Id;
                bool canAfford = g.Profile.Coins >= bob.Price;

                var bc = UiTheme.MakePanel(equipped ? UiTheme.BorderAccent : UiTheme.BorderMuted, padX: 10, padY: 8, deep: false);
                bc.MouseFilter = MouseFilterEnum.Stop;
                var bcv = new VBoxContainer();
                bcv.AddThemeConstantOverride("separation", 4);

                var descLbl = UiTheme.MakeLabel(bob.Description, 10, UiTheme.TextSecondary);
                descLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                bcv.AddChild(descLbl);

                var bArt = ItemArtGenerator.MakeAsciiPreview(bob.Id, new Vector2(58, 58), new Vector2(18, 18));
                bArt.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
                bcv.AddChild(bArt);

                var bName = UiTheme.MakeLabel($"[{bob.Name}]", 12, equipped ? UiTheme.AccentCyan : UiTheme.TextPrimary);
                bName.HorizontalAlignment = HorizontalAlignment.Center;
                bcv.AddChild(bName);

                if (equipped)
                {
                    var eq = UiTheme.MakeButton("[Equipped]", () => { }, fontSize: 11, padX: 8, padY: 4);
                    eq.Disabled = true;
                    bcv.AddChild(eq);
                }
                else if (owned)
                {
                    bcv.AddChild(MakeGreenBtn("[Equip]", () => g.EquipBobber(bob.Id)));
                }
                else
                {
                    var buyB = MakeGreenBtn($"[Buy · {bob.Price} C$]", () => g.BuyBobber(bob.Id));
                    buyB.Disabled = !canAfford;
                    bcv.AddChild(buyB);
                }

                bc.AddChild(bcv);
                baitList.AddChild(bc);
            }
        }
        else
        {
            foreach (var lan in GearCatalog.Lanterns)
            {
                bool owned = g.Profile.OwnedLanterns.Contains(lan.Id);
                bool equipped = g.Profile.EquippedLanternId == lan.Id;
                bool canAfford = g.Profile.Coins >= lan.Price;

                var bc = UiTheme.MakePanel(equipped ? UiTheme.BorderAccent : UiTheme.BorderMuted, padX: 10, padY: 8, deep: false);
                bc.MouseFilter = MouseFilterEnum.Stop;
                var bcv = new VBoxContainer();
                bcv.AddThemeConstantOverride("separation", 4);

                var descLbl = UiTheme.MakeLabel(lan.Description, 10, UiTheme.TextSecondary);
                descLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                bcv.AddChild(descLbl);

                var bArt = ItemArtGenerator.MakeAsciiPreview(lan.Id, new Vector2(58, 58), new Vector2(18, 18));
                bArt.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
                bcv.AddChild(bArt);

                var bName = UiTheme.MakeLabel($"[{lan.Name}]", 12, equipped ? UiTheme.AccentAmber : UiTheme.TextPrimary);
                bName.HorizontalAlignment = HorizontalAlignment.Center;
                bcv.AddChild(bName);

                if (equipped)
                {
                    var eq = UiTheme.MakeButton("[Equipped]", () => { }, fontSize: 11, padX: 8, padY: 4);
                    eq.Disabled = true;
                    bcv.AddChild(eq);
                }
                else if (owned)
                {
                    bcv.AddChild(MakeGreenBtn("[Equip]", () => g.EquipLantern(lan.Id)));
                }
                else
                {
                    var buyB = MakeGreenBtn($"[Buy · {lan.Price} C$]", () => g.BuyLantern(lan.Id));
                    buyB.Disabled = !canAfford;
                    bcv.AddChild(buyB);
                }

                bc.AddChild(bcv);
                baitList.AddChild(bc);
            }
        }

        baitScroll.AddChild(baitList);
        bv.AddChild(baitScroll);
        baitPanel.AddChild(bv);
        split.AddChild(baitPanel);

        outer.AddChild(split);
        frame.AddChild(outer);
        _rootContainer.AddChild(frame);
    }

    private Button MakeGearTabBtn(string label, GearSidebarTab tab)
    {
        bool active = _gearTab == tab;
        var b = UiTheme.MakeButton(label, () => { _gearTab = tab; Refresh(); }, accent: active, fontSize: 11, padX: 6, padY: 4);
        b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return b;
    }

    // =========================================================================
    // 3. FISH BAG / INVENTORY (Fisch format: Left Sort By + Top Sell + 5-col Grid)
    // =========================================================================
    private void BuildBagView()
    {
        var g = GameSession.Instance;
        var container = new HBoxContainer
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.5f,
            AnchorBottom = 0.5f,
            OffsetLeft = -490,
            OffsetRight = 490,
            OffsetTop = -255,
            OffsetBottom = 225,
        };
        container.AddThemeConstantOverride("separation", 12);

        // Left: Color-coded Sort By column (matching Fisch Screenshot 7)
        var sortCol = new VBoxContainer { CustomMinimumSize = new Vector2(126, 0) };
        sortCol.AddThemeConstantOverride("separation", 8);
        var sortTitle = UiTheme.MakeLabel("Sort By", 15, UiTheme.TextPrimary);
        sortTitle.HorizontalAlignment = HorizontalAlignment.Center;
        sortCol.AddChild(sortTitle);
        sortCol.AddChild(UiTheme.MakeDivider());

        (SortMode Mode, string Label, Color Border)[] sorts =
        [
            (SortMode.Weight, "Weight", UiTheme.BorderAccent),
            (SortMode.Favorite, "Favorite", UiTheme.BorderGold),
            (SortMode.Rarity, "Rarity", UiTheme.AccentCoral),
            (SortMode.Name, "Name", new Color("c78cff")),
            (SortMode.Value, "Value", UiTheme.AccentMint),
        ];

        foreach (var s in sorts)
        {
            var mode = s.Mode;
            bool active = _sort == mode;
            var btn = new Button
            {
                Text = (active ? "▲ " : "  ") + s.Label,
                FocusMode = FocusModeEnum.None,
                Alignment = HorizontalAlignment.Left,
            };
            btn.AddThemeFontOverride("font", UiTheme.MonoFont);
            btn.AddThemeFontSizeOverride("font_size", 12);
            btn.AddThemeColorOverride("font_color", active ? Colors.White : s.Border);
            btn.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(active ? UiTheme.BgSlotActive : UiTheme.BgDeep, s.Border, 10, 6, active ? 2 : 1));
            btn.AddThemeStyleboxOverride("hover", UiTheme.MakeBox(UiTheme.BgSlotHover, s.Border, 10, 6, 2));
            btn.Pressed += () => { AudioManager.Instance?.PlaySfx("ui_click", -6f); _sort = mode; Refresh(); };
            sortCol.AddChild(btn);
        }
        container.AddChild(sortCol);

        // Right/Center: Top actions + dark square fish grid
        var mainCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        mainCol.AddThemeConstantOverride("separation", 8);

        int unlockedVal = g.Profile.Inventory.Where(f => !f.Locked).Sum(f => f.Value);
        var topActions = new HBoxContainer();
        topActions.AddThemeConstantOverride("separation", 10);

        var sellAllBtn = MakeGreenBtn($"Sell All Unlocked  (+{unlockedVal:N0} C$)", () => g.SellAllUnlocked());
        sellAllBtn.Disabled = unlockedVal <= 0;
        topActions.AddChild(sellAllBtn);

        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        topActions.AddChild(spacer);
        topActions.AddChild(UiTheme.MakeLabel($"{g.Profile.Coins:N0} C$", 15, UiTheme.AccentGold));
        topActions.AddChild(MakeCloseBtn());
        mainCol.AddChild(topActions);

        var gridPanel = UiTheme.MakePanel(UiTheme.BorderMuted, padX: 14, padY: 12, deep: true);
        gridPanel.SizeFlagsVertical = SizeFlags.ExpandFill;
        gridPanel.MouseFilter = MouseFilterEnum.Stop;

        var gv = new VBoxContainer();
        gv.AddThemeConstantOverride("separation", 8);

        var bar = new HBoxContainer();
        bar.AddThemeConstantOverride("separation", 10);
        bar.AddChild(UiTheme.MakeLabel($"{g.Profile.Inventory.Count} Fish", 14, UiTheme.AccentAmber));
        var search = MakeSearchInput("Search Fish..");
        search.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        bar.AddChild(search);
        gv.AddChild(bar);

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        var grid = new GridContainer { Columns = 5, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);

        var sorted = SortInventory(g.Profile.Inventory, g)
            .Where(f => MatchesSearch(g.Db.Fish[f.FishId].Name))
            .ToList();

        if (sorted.Count == 0)
        {
            gv.AddChild(UiTheme.MakeLabel("No fish in bag yet. Cast your line from a dock or shore!", 12, UiTheme.TextMuted));
        }
        else
        {
            foreach (var item in sorted)
            {
                var fish = g.Db.Fish[item.FishId];
                var rCol = UiTheme.RarityColor(fish.Rarity);
                Color? mutTint = item.MutationId != null && g.Db.Mutations.TryGetValue(item.MutationId, out var mut)
                    ? new Color(mut.Tint)
                    : null;
                string mutName = item.MutationId != null && g.Db.Mutations.TryGetValue(item.MutationId, out var m2) ? $"{m2.Name} " : "";

                var tile = UiTheme.MakePanel(item.Locked ? UiTheme.BorderGold : new Color(rCol.R, rCol.G, rCol.B, 0.45f), padX: 6, padY: 6, deep: false);
                tile.CustomMinimumSize = new Vector2(142, 134);
                tile.MouseFilter = MouseFilterEnum.Stop;

                var tv = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
                tv.AddThemeConstantOverride("separation", 2);

                var topRow = new HBoxContainer();
                var starBtn = UiTheme.MakeButton(item.Locked ? "★" : "☆", () => g.ToggleLock(item.InstanceId), accent: item.Locked, fontSize: 11, padX: 5, padY: 1);
                topRow.AddChild(starBtn);
                var wtLbl = UiTheme.MakeLabel($"{item.WeightKg:F2}kg", 10, UiTheme.TextMuted);
                wtLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                wtLbl.HorizontalAlignment = HorizontalAlignment.Right;
                topRow.AddChild(wtLbl);
                tv.AddChild(topRow);

                var art = ItemArtGenerator.MakeAsciiPreview(fish.Id, new Vector2(110, 68), new Vector2(30, 18), silhouette: false, tint: mutTint);
                art.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
                tv.AddChild(art);

                var nameLbl = UiTheme.MakeLabel($"{mutName}{fish.Name}", 11, rCol);
                nameLbl.HorizontalAlignment = HorizontalAlignment.Center;
                nameLbl.ClipText = true;
                tv.AddChild(nameLbl);

                var sellBtn = MakeGreenBtn($"Sell {item.Value} C$", () => g.SellFish(item.InstanceId));
                sellBtn.Disabled = item.Locked;
                tv.AddChild(sellBtn);

                tile.AddChild(tv);
                grid.AddChild(tile);
            }
        }

        scroll.AddChild(grid);
        gv.AddChild(scroll);
        gridPanel.AddChild(gv);
        mainCol.AddChild(gridPanel);
        container.AddChild(mainCol);
        _rootContainer.AddChild(container);
    }

    private IEnumerable<CaughtFish> SortInventory(IReadOnlyList<CaughtFish> list, GameSession g) => _sort switch
    {
        SortMode.Weight => list.OrderByDescending(f => f.WeightKg),
        SortMode.Favorite => list.OrderByDescending(f => f.Locked).ThenByDescending(f => f.Value),
        SortMode.Rarity => list.OrderByDescending(f => g.Db.Fish[f.FishId].Rarity).ThenByDescending(f => f.Value),
        SortMode.Name => list.OrderBy(f => g.Db.Fish[f.FishId].Name),
        _ => list.OrderByDescending(f => f.Value),
    };

    private bool MatchesZoneFilter(FishDef fish)
    {
        if (_zoneFilter == "All") return true;
        string z = _zoneFilter.ToLowerInvariant();
        return fish.Tags.Any(t => t.Equals(z, StringComparison.OrdinalIgnoreCase));
    }

    private bool MatchesSearch(string text)
        => string.IsNullOrWhiteSpace(_searchQuery)
        || text.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase);

    private LineEdit MakeSearchInput(string placeholder)
    {
        var edit = new LineEdit
        {
            Text = _searchQuery,
            PlaceholderText = placeholder,
            CustomMinimumSize = new Vector2(0, 28),
        };
        edit.AddThemeFontOverride("font", UiTheme.MonoFont);
        edit.AddThemeFontSizeOverride("font_size", 12);
        edit.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(UiTheme.BgDeep, UiTheme.BorderMuted, 8, 4));
        edit.TextChanged += txt => { _searchQuery = txt; Refresh(); };
        return edit;
    }

    private static PanelContainer MakeCenteredWindow(int w, int h)
    {
        var p = UiTheme.MakePanel(UiTheme.BorderMuted, padX: 16, padY: 14, deep: true);
        p.AnchorLeft = 0.5f;
        p.AnchorRight = 0.5f;
        p.AnchorTop = 0.5f;
        p.AnchorBottom = 0.5f;
        p.OffsetLeft = -w * 0.5f;
        p.OffsetRight = w * 0.5f;
        p.OffsetTop = -h * 0.5f - 18f;
        p.OffsetBottom = h * 0.5f - 18f;
        p.MouseFilter = MouseFilterEnum.Stop;
        return p;
    }

    private static Button MakeSquareCard(int w, int h, Color border, Action onClick)
    {
        var b = new Button { CustomMinimumSize = new Vector2(w, h), FocusMode = FocusModeEnum.None };
        b.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(UiTheme.BgCard, border, 6, 6));
        b.AddThemeStyleboxOverride("hover", UiTheme.MakeBox(UiTheme.BgSlotHover, UiTheme.BorderAccent, 6, 6));
        b.Pressed += () => { AudioManager.Instance?.PlaySfx("ui_click", -6f); onClick(); };
        return b;
    }

    private static Button MakeTabBtn(string text, bool active, Color border, Action onClick)
    {
        var b = new Button { Text = $"  {text}  ", FocusMode = FocusModeEnum.None };
        b.AddThemeFontOverride("font", UiTheme.MonoFont);
        b.AddThemeFontSizeOverride("font_size", 13);
        b.AddThemeColorOverride("font_color", active ? Colors.White : border);
        b.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(active ? UiTheme.BgSlotActive : UiTheme.BgDeep, border, 10, 5, active ? 2 : 1));
        b.AddThemeStyleboxOverride("hover", UiTheme.MakeBox(UiTheme.BgSlotHover, border, 10, 5, 2));
        b.Pressed += () => { AudioManager.Instance?.PlaySfx("ui_click", -6f); onClick(); };
        return b;
    }

    private static Button MakeGreenBtn(string text, Action onClick)
    {
        var b = new Button { Text = text, FocusMode = FocusModeEnum.None };
        b.AddThemeFontOverride("font", UiTheme.MonoFont);
        b.AddThemeFontSizeOverride("font_size", 11);
        b.AddThemeColorOverride("font_color", UiTheme.AccentMint);
        b.AddThemeColorOverride("font_hover_color", Colors.White);
        b.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color("0a1f1a", 0.92f), UiTheme.AccentMint, 8, 4));
        b.AddThemeStyleboxOverride("hover", UiTheme.MakeBox(new Color("13382e", 0.95f), UiTheme.AccentMint, 8, 4));
        b.Pressed += () => { AudioManager.Instance?.PlaySfx("ui_click", -6f); onClick(); };
        return b;
    }

    private Button MakeCloseBtn()
    {
        var b = new Button { Text = " X ", FocusMode = FocusModeEnum.None };
        b.AddThemeFontOverride("font", UiTheme.MonoFont);
        b.AddThemeFontSizeOverride("font_size", 13);
        b.AddThemeColorOverride("font_color", UiTheme.AccentCoral);
        b.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color("240b10", 0.92f), UiTheme.AccentCoral, 8, 4));
        b.AddThemeStyleboxOverride("hover", UiTheme.MakeBox(new Color("3d121a", 0.96f), UiTheme.AccentCoral, 8, 4));
        b.Pressed += () => { AudioManager.Instance?.PlaySfx("ui_click", -6f); Close(); };
        return b;
    }

    private static string FormatModifiers(Modifier[] mods)
    {
        if (mods.Length == 0) return "";
        return string.Join("\n", mods.Select(m =>
        {
            string val = m.Type == ModifierType.Flat ? $"+{m.Value:F0}" : $"+{m.Value:F0}%";
            string cond = m.Condition?.TimeOfDay is not null ? $" ({m.Condition.TimeOfDay})"
                : m.Condition?.Weather is not null ? $" ({m.Condition.Weather})"
                : m.Condition?.Zone is not null ? $" ({m.Condition.Zone})" : "";
            return $"{m.Stat}: {val}{cond}";
        }));
    }

    private static void ClearChildren(Node parent)
    {
        foreach (Node c in parent.GetChildren())
            c.QueueFree();
    }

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
