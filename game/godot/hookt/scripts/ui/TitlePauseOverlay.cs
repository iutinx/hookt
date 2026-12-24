#nullable enable
using System;
using Godot;
using Hookt.Gameplay;
using Hookt.Render;

namespace Hookt.UI;

public enum AppUiMode { MainMenu, Playing, Paused }

/// <summary>
/// Manages the Main Menu (over the live animated ASCII island), Pause Menu (Esc),
/// and persistent Settings drawer (audio volumes, ASCII glyph size, grass density,
/// outlines, bloom, vignette, day-cycle speed, FPS overlay).
/// </summary>
public partial class TitlePauseOverlay : Control
{
    public AppUiMode Mode { get; private set; } = AppUiMode.MainMenu;
    public bool IsSettingsOpen { get; private set; }
    public bool IsBlockingGameplay => Mode != AppUiMode.Playing;
    public bool IsInMainMenu => Mode == AppUiMode.MainMenu;

    private ColorRect _dimmer = null!;
    private PanelContainer _mainPanel = null!;
    private PanelContainer _pausePanel = null!;
    private PanelContainer _settingsPanel = null!;
    private Button _playBtn = null!;
    private VBoxContainer _settingsList = null!;

    private MenuOverlay? _menuOverlay;
    private FishingController? _fishing;
    private IsoCamera? _iso;

    public override void _Ready()
    {
        AddToGroup("title_pause_overlay");
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        BuildDimmer();
        BuildMainMenu();
        BuildPauseMenu();
        BuildSettingsPanel();

        ParseCliArgs();
        CallDeferred(nameof(ApplyInitialState));
    }

    public override void _Process(double delta)
    {
        _iso ??= GetTree().GetFirstNodeInGroup("iso_camera") as IsoCamera;
        if (_iso != null)
            _iso.MenuScenicMode = Mode == AppUiMode.MainMenu;
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }) return;

        if (IsSettingsOpen)
        {
            CloseSettings();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (Mode == AppUiMode.Paused)
        {
            ResumeGame();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (Mode == AppUiMode.Playing)
        {
            _menuOverlay ??= GetTree().GetFirstNodeInGroup("menu_overlay") as MenuOverlay;
            _fishing ??= GetTree().GetFirstNodeInGroup("fishing_controller") as FishingController;
            if (_menuOverlay?.IsOpen ?? false) return;
            if (_fishing != null && _fishing.State != FishingState.Idle) return;

            OpenPause();
            GetViewport().SetInputAsHandled();
        }
    }

    private void ApplyInitialState()
    {
        GameSession.Instance?.Settings.ApplyToTree(GetTree());
        RefreshPlayButtonLabel();
        SyncVisibility();
    }

    public void StartPlaying()
    {
        Mode = AppUiMode.Playing;
        IsSettingsOpen = false;
        SyncVisibility();
    }

    public void OpenPause()
    {
        Mode = AppUiMode.Paused;
        IsSettingsOpen = false;
        SyncVisibility();
    }

    public void ResumeGame()
    {
        Mode = AppUiMode.Playing;
        IsSettingsOpen = false;
        SyncVisibility();
    }

    public void ReturnToMainMenu()
    {
        _menuOverlay ??= GetTree().GetFirstNodeInGroup("menu_overlay") as MenuOverlay;
        _menuOverlay?.Close();
        GameSession.Instance?.Save();
        Mode = AppUiMode.MainMenu;
        IsSettingsOpen = false;
        RefreshPlayButtonLabel();
        SyncVisibility();
    }

    private void OpenSettings()
    {
        IsSettingsOpen = true;
        RebuildSettingsControls();
        SyncVisibility();
    }

    private void CloseSettings()
    {
        IsSettingsOpen = false;
        GameSession.Instance?.SaveSettingsOnly();
        SyncVisibility();
    }

    private void SyncVisibility()
    {
        bool showDim = Mode == AppUiMode.Paused || IsSettingsOpen;
        _dimmer.Visible = showDim;
        _mainPanel.Visible = Mode == AppUiMode.MainMenu && !IsSettingsOpen;
        _pausePanel.Visible = Mode == AppUiMode.Paused && !IsSettingsOpen;
        _settingsPanel.Visible = IsSettingsOpen;
        MouseFilter = (Mode != AppUiMode.Playing) ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
    }

    private void RefreshPlayButtonLabel()
    {
        bool hasSave = GameSession.Instance?.HasSavedProfile ?? false;
        _playBtn.Text = hasSave ? "  Continue  " : "  Play  ";
    }

    private void BuildDimmer()
    {
        _dimmer = new ColorRect
        {
            Color = new Color("030612", 0.56f),
            Visible = false,
            MouseFilter = MouseFilterEnum.Stop,
        };
        _dimmer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_dimmer);
    }

    private void BuildMainMenu()
    {
        _mainPanel = MakeCard(340, 290);
        _mainPanel.AnchorLeft = 0.5f;
        _mainPanel.AnchorRight = 0.5f;
        _mainPanel.AnchorTop = 0.5f;
        _mainPanel.AnchorBottom = 0.5f;
        _mainPanel.OffsetLeft = -170;
        _mainPanel.OffsetRight = 170;
        _mainPanel.OffsetTop = -145;
        _mainPanel.OffsetBottom = 145;

        var v = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        v.AddThemeConstantOverride("separation", 10);

        var art = MakeLabel("≈ ~  H O O K T  ~ ≈", 24, new Color("9ff7ff"));
        art.HorizontalAlignment = HorizontalAlignment.Center;
        v.AddChild(art);

        var sub = MakeLabel("an ascii fishing sanctuary", 13, new Color("9ab0d4"));
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        v.AddChild(sub);

        v.AddChild(new Control { CustomMinimumSize = new Vector2(0, 12) });

        _playBtn = MakeButton("  Play  ", StartPlaying, accent: true);
        v.AddChild(_playBtn);
        v.AddChild(MakeButton("  Settings  ", OpenSettings));
        v.AddChild(MakeButton("  Quit  ", () =>
        {
            GameSession.Instance?.Save();
            GetTree().Quit();
        }));

        v.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        var hint = MakeLabel("WASD move · Hold LMB cast/reel · Esc pause", 11, new Color("7488aa"));
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        v.AddChild(hint);

        _mainPanel.AddChild(v);
        AddChild(_mainPanel);
    }

    private void BuildPauseMenu()
    {
        _pausePanel = MakeCard(290, 250);
        _pausePanel.AnchorLeft = 0.5f;
        _pausePanel.AnchorRight = 0.5f;
        _pausePanel.AnchorTop = 0.5f;
        _pausePanel.AnchorBottom = 0.5f;
        _pausePanel.OffsetLeft = -145;
        _pausePanel.OffsetRight = 145;
        _pausePanel.OffsetTop = -125;
        _pausePanel.OffsetBottom = 125;

        var v = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        v.AddThemeConstantOverride("separation", 10);

        var title = MakeLabel("PAUSED", 20, new Color("e6efff"));
        title.HorizontalAlignment = HorizontalAlignment.Center;
        v.AddChild(title);
        v.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });

        v.AddChild(MakeButton("Resume", ResumeGame, accent: true));
        v.AddChild(MakeButton("Settings", OpenSettings));
        v.AddChild(MakeButton("Main Menu", ReturnToMainMenu));
        v.AddChild(MakeButton("Quit", () =>
        {
            GameSession.Instance?.Save();
            GetTree().Quit();
        }));

        _pausePanel.AddChild(v);
        AddChild(_pausePanel);
    }

    private void BuildSettingsPanel()
    {
        _settingsPanel = MakeCard(500, 470);
        _settingsPanel.AnchorLeft = 0.5f;
        _settingsPanel.AnchorRight = 0.5f;
        _settingsPanel.AnchorTop = 0.5f;
        _settingsPanel.AnchorBottom = 0.5f;
        _settingsPanel.OffsetLeft = -250;
        _settingsPanel.OffsetRight = 250;
        _settingsPanel.OffsetTop = -235;
        _settingsPanel.OffsetBottom = 235;
        _settingsPanel.Visible = false;

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 10);

        var header = new HBoxContainer();
        var title = MakeLabel("SETTINGS", 18, new Color("e6efff"));
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        header.AddChild(title);
        header.AddChild(MakeButton("Reset Defaults", () =>
        {
            var g = GameSession.Instance;
            if (g == null) return;
            g.Settings.ResetDefaults();
            g.ApplyAndSaveSettings();
            RebuildSettingsControls();
        }));
        header.AddChild(MakeButton("Back", CloseSettings, accent: true));
        root.AddChild(header);

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        _settingsList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _settingsList.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_settingsList);
        root.AddChild(scroll);

        _settingsPanel.AddChild(root);
        AddChild(_settingsPanel);
    }

    private void RebuildSettingsControls()
    {
        foreach (Node c in _settingsList.GetChildren())
            c.QueueFree();

        var g = GameSession.Instance;
        if (g == null) return;
        var s = g.Settings;

        AddSectionHeader("AUDIO");
        AddSlider("Master Volume", 0f, 1f, 0.05f, s.MasterVolume, v => $"{Mathf.RoundToInt(v * 100)}%",
            v => { s.MasterVolume = v; g.ApplyAndSaveSettings(); });
        AddSlider("Ambience Volume", 0f, 1f, 0.05f, s.AmbienceVolume, v => $"{Mathf.RoundToInt(v * 100)}%",
            v => { s.AmbienceVolume = v; g.ApplyAndSaveSettings(); });
        AddSlider("SFX Volume", 0f, 1f, 0.05f, s.SfxVolume, v => $"{Mathf.RoundToInt(v * 100)}%",
            v => { s.SfxVolume = v; g.ApplyAndSaveSettings(); });

        AddSectionHeader("ASCII RENDERER");
        AddSlider("Glyph Size", 6f, 16f, 1f, s.CellWidth, v => $"{Mathf.RoundToInt(v)} px",
            v => { s.CellWidth = Mathf.RoundToInt(v); g.ApplyAndSaveSettings(); });
        AddSlider("Grass Density", 0f, 1f, 0.05f, s.GrassDensity, v => $"{Mathf.RoundToInt(v * 100)}%",
            v => { s.GrassDensity = v; g.ApplyAndSaveSettings(); });
        AddSlider("Edge Outlines", 0f, 1f, 0.05f, s.OutlineStrength, v => $"{Mathf.RoundToInt(v * 100)}%",
            v => { s.OutlineStrength = v; g.ApplyAndSaveSettings(); });
        AddSlider("Bloom", 0f, 1f, 0.05f, s.BloomStrength, v => $"{Mathf.RoundToInt(v * 100)}%",
            v => { s.BloomStrength = v; g.ApplyAndSaveSettings(); });
        AddSlider("Vignette", 0f, 1f, 0.05f, s.VignetteStrength, v => $"{Mathf.RoundToInt(v * 100)}%",
            v => { s.VignetteStrength = v; g.ApplyAndSaveSettings(); });
        AddToggle("Show FPS Overlay (F3)", s.ShowPerfOverlay,
            on => { s.ShowPerfOverlay = on; g.ApplyAndSaveSettings(); });

        AddSectionHeader("WORLD");
        AddSlider("Day Length", 30f, 300f, 15f, s.DayLengthSeconds, v => $"{Mathf.RoundToInt(v)} s",
            v => { s.DayLengthSeconds = v; g.ApplyAndSaveSettings(); });
    }

    private void AddSectionHeader(string text)
    {
        var l = MakeLabel(text, 12, new Color("7ce8ff"));
        l.CustomMinimumSize = new Vector2(0, 22);
        l.VerticalAlignment = VerticalAlignment.Bottom;
        _settingsList.AddChild(l);
    }

    private void AddSlider(string label, float min, float max, float step, float value, Func<float, string> fmt, Action<float> onChanged)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);

        var nameLbl = MakeLabel(label, 13, new Color("c9d6eb"));
        nameLbl.CustomMinimumSize = new Vector2(150, 0);

        var slider = new HSlider
        {
            MinValue = min,
            MaxValue = max,
            Step = step,
            Value = value,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.None,
        };

        var valLbl = MakeLabel(fmt(value), 13, new Color("ffd166"));
        valLbl.CustomMinimumSize = new Vector2(64, 0);
        valLbl.HorizontalAlignment = HorizontalAlignment.Right;

        slider.ValueChanged += v =>
        {
            float fv = (float)v;
            valLbl.Text = fmt(fv);
            onChanged(fv);
        };

        row.AddChild(nameLbl);
        row.AddChild(slider);
        row.AddChild(valLbl);
        _settingsList.AddChild(row);
    }

    private void AddToggle(string label, bool value, Action<bool> onChanged)
    {
        var row = new HBoxContainer();
        var nameLbl = MakeLabel(label, 13, new Color("c9d6eb"));
        nameLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        var check = new CheckButton { ButtonPressed = value, FocusMode = FocusModeEnum.None };
        check.Toggled += on =>
        {
            AudioManager.Instance?.PlaySfx("ui_click", volumeDb: -6f);
            onChanged(on);
        };

        row.AddChild(nameLbl);
        row.AddChild(check);
        _settingsList.AddChild(row);
    }

    private void ParseCliArgs()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.Equals("--play", StringComparison.OrdinalIgnoreCase)
                || arg.StartsWith("--menu=", StringComparison.OrdinalIgnoreCase))
            {
                Mode = AppUiMode.Playing;
            }
            else if (arg.Equals("--settings", StringComparison.OrdinalIgnoreCase))
            {
                Mode = AppUiMode.MainMenu;
                IsSettingsOpen = true;
            }
        }
    }

    private static PanelContainer MakeCard(int w, int h)
    {
        var p = new PanelContainer
        {
            CustomMinimumSize = new Vector2(w, h),
            MouseFilter = MouseFilterEnum.Stop,
        };
        p.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color("060a18", 0.90f),
            BorderColor = new Color("7ce8ff", 0.45f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 20,
            ContentMarginRight = 20,
            ContentMarginTop = 18,
            ContentMarginBottom = 18,
        });
        return p;
    }

    private static Button MakeButton(string text, Action onClick, bool accent = false)
    {
        var b = new Button { Text = text, FocusMode = FocusModeEnum.None };
        b.AddThemeFontSizeOverride("font_size", 14);
        b.AddThemeStyleboxOverride("normal", new StyleBoxFlat
        {
            BgColor = accent ? new Color("16344a") : new Color("0e1629"),
            BorderColor = accent ? new Color("7ce8ff", 0.75f) : new Color("5a6f96", 0.45f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 12,
            ContentMarginRight = 12,
            ContentMarginTop = 7,
            ContentMarginBottom = 7,
        });
        b.AddThemeStyleboxOverride("hover", new StyleBoxFlat
        {
            BgColor = new Color("1f425e"),
            BorderColor = new Color("9ff7ff", 0.95f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 12,
            ContentMarginRight = 12,
            ContentMarginTop = 7,
            ContentMarginBottom = 7,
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
}
