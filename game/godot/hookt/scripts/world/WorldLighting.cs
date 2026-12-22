#nullable enable
using System;
using Godot;

namespace Hookt.World;

/// <summary>
/// Manages world lighting: day/night cycle (sun/moon, ambient, background) and campfire flicker.
/// Keys: T cycles time of day (Night / Dawn / Day / Dusk), P toggles auto-cycle.
/// CLI: "-- --time=night|dawn|day|dusk" freezes at that phase for captures.
/// </summary>
public partial class WorldLighting : Node3D
{
    /// <summary>Normalized time of day in [0, 1): 0.0 = midnight, 0.25 = dawn, 0.5 = noon, 0.75 = dusk.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float TimeOfDay = 0.0f;
    [Export] public float DayLengthSeconds = 60f;
    [Export] public bool AutoCycle = true;
    [Export] public Vector3 FirePosition = new(-3f, 1.2f, 4f);

    public Color CurrentBgColor { get; private set; } = new("050714");
    public float CurrentFireFlicker { get; private set; } = 1f;
    /// <summary>0 at midnight, 1 at noon.</summary>
    public float DayFactor => 0.5f - 0.5f * Mathf.Cos(TimeOfDay * Mathf.Tau);

    private Godot.Environment _env = null!;
    private DirectionalLight3D _skyLight = null!;
    private OmniLight3D _fireLight = null!;
    private StandardMaterial3D? _fireMat;
    private float _elapsed;

    public override void _Ready()
    {
        AddToGroup("world_lighting");
        ParseCliTime();

        _env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = CurrentBgColor,
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("2a3550"),
            AmbientLightEnergy = 0.8f,
        };
        AddChild(new WorldEnvironment { Environment = _env });

        _skyLight = new DirectionalLight3D
        {
            Name = "SkyLight",
            ShadowEnabled = true,
            RotationDegrees = new Vector3(-50, -30, 0),
        };
        AddChild(_skyLight);

        _fireLight = new OmniLight3D
        {
            Name = "FireLight",
            LightColor = new Color("ff9b4a"),
            LightEnergy = 3.2f,
            OmniRange = 9.5f,
            Position = FirePosition,
        };
        AddChild(_fireLight);

        ApplyTimeOfDay();
    }

    public void BindFireMaterial(StandardMaterial3D mat) => _fireMat = mat;

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _elapsed += dt;

        if (AutoCycle && DayLengthSeconds > 0f)
        {
            TimeOfDay = (TimeOfDay + dt / DayLengthSeconds) % 1f;
            ApplyTimeOfDay();
        }

        UpdateFireFlicker();
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } k) return;
        if (k.Keycode == Key.T)
        {
            // Jump to next quarter: 0.0 Night -> 0.25 Dawn -> 0.5 Day -> 0.75 Dusk.
            TimeOfDay = (Mathf.Floor(TimeOfDay * 4f + 0.01f) + 1f) % 4f * 0.25f;
            ApplyTimeOfDay();
        }
        else if (k.Keycode == Key.P)
        {
            AutoCycle = !AutoCycle;
        }
    }

    private void UpdateFireFlicker()
    {
        // Multi-sine flicker matching the prototype feel.
        float fl = 0.85f
            + 0.12f * Mathf.Sin(_elapsed * 17f)
            + 0.08f * Mathf.Sin(_elapsed * 31.7f + 1f)
            + 0.05f * Mathf.Sin(_elapsed * 5.3f);
        CurrentFireFlicker = fl;

        // Campfire shines brightest at night and dims slightly in bright noon daylight.
        float nightWeight = 0.65f + 0.35f * Mathf.Cos(TimeOfDay * Mathf.Tau);
        _fireLight.LightEnergy = 3.6f * fl * Mathf.Lerp(0.45f, 1.0f, nightWeight);
        _fireLight.OmniRange = 9.0f + 1.2f * fl;

        if (_fireMat != null)
            _fireMat.EmissionEnergyMultiplier = 1.4f + 0.9f * fl;
    }

    private void ApplyTimeOfDay()
    {
        // 4 keyframes: 0.0 Night, 0.25 Dawn, 0.50 Day, 0.75 Dusk.
        float phase = TimeOfDay * 4f;
        int i0 = Mathf.FloorToInt(phase) % 4;
        int i1 = (i0 + 1) % 4;
        float frac = phase - Mathf.Floor(phase);
        // Smoothstep blend for gentle transitions.
        float s = frac * frac * (3f - 2f * frac);

        Color[] bg = [new("050714"), new("1a182b"), new("142538"), new("1c1224")];
        Color[] amb = [new("2a3550"), new("5e4b5c"), new("6d8299"), new("5c3d46")];
        float[] ambE = [0.75f, 0.95f, 1.25f, 0.85f];
        Color[] dir = [new("9fb4e8"), new("f0a875"), new("fff4dc"), new("e8845a")];
        float[] dirE = [0.85f, 1.15f, 1.45f, 1.05f];
        float[] pitch = [-50f, -28f, -62f, -26f];
        float[] yaw = [-30f, 55f, 10f, -70f];

        CurrentBgColor = bg[i0].Lerp(bg[i1], s);
        _env.BackgroundColor = CurrentBgColor;
        _env.AmbientLightColor = amb[i0].Lerp(amb[i1], s);
        _env.AmbientLightEnergy = Mathf.Lerp(ambE[i0], ambE[i1], s);

        _skyLight.LightColor = dir[i0].Lerp(dir[i1], s);
        _skyLight.LightEnergy = Mathf.Lerp(dirE[i0], dirE[i1], s);
        _skyLight.RotationDegrees = new Vector3(
            Mathf.Lerp(pitch[i0], pitch[i1], s),
            Mathf.Lerp(yaw[i0], yaw[i1], s),
            0f);
    }

    private void ParseCliTime()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (!arg.StartsWith("--time=", StringComparison.OrdinalIgnoreCase)) continue;
            string val = arg["--time=".Length..].ToLowerInvariant();
            TimeOfDay = val switch
            {
                "night" => 0.0f,
                "dawn" => 0.25f,
                "day" => 0.50f,
                "dusk" => 0.75f,
                _ => TimeOfDay,
            };
            AutoCycle = false;
        }
    }
}
