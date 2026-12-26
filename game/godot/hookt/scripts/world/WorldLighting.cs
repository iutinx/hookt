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
    private readonly System.Collections.Generic.List<(OmniLight3D Light, Material? Mat, float BaseEnergy, float BaseRange, float Phase)> _fireLights = new();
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

        ApplyTimeOfDay();
    }

    public void RegisterPointLight(Vector3 worldPos, Material? mat = null, float baseEnergy = 3.6f, float baseRange = 9.5f, string hexColor = "ff9b4a")
    {
        var light = new OmniLight3D
        {
            Name = $"WarmLight{_fireLights.Count}",
            LightColor = new Color(hexColor),
            LightEnergy = baseEnergy,
            OmniRange = baseRange,
            Position = worldPos,
        };
        AddChild(light);
        _fireLights.Add((light, mat, baseEnergy, baseRange, _fireLights.Count * 1.7f));
    }

    public void RegisterExistingPointLight(OmniLight3D light, Material? mat = null)
    {
        _fireLights.Add((light, mat, light.LightEnergy, light.OmniRange, _fireLights.Count * 1.7f));
    }

    public void BindFireMaterial(StandardMaterial3D mat)
        => RegisterPointLight(FirePosition, mat);

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _elapsed += dt;

        if (AutoCycle && DayLengthSeconds > 0f)
            TimeOfDay = (TimeOfDay + dt / DayLengthSeconds) % 1f;

        ApplyTimeOfDay();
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

        // Campfire & lantern lights shine brightest at night and dim slightly in bright noon daylight.
        float nightWeight = 0.65f + 0.35f * Mathf.Cos(TimeOfDay * Mathf.Tau);
        float nightScale = Mathf.Lerp(0.45f, 1.0f, nightWeight);
        for (int i = 0; i < _fireLights.Count; i++)
        {
            var (light, mat, baseE, baseR, phase) = _fireLights[i];
            float localFl = 0.88f + 0.08f * Mathf.Sin(_elapsed * 15f + phase) + 0.05f * Mathf.Sin(_elapsed * 29f + phase * 1.3f);
            light.LightEnergy = baseE * localFl * nightScale;
            light.OmniRange = baseR + 0.8f * localFl;
            if (mat is StandardMaterial3D std)
                std.EmissionEnergyMultiplier = 1.4f + 0.9f * localFl;
            else if (mat is ShaderMaterial sm)
                sm.SetShaderParameter("emission_strength", 1.15f + 0.75f * localFl);
        }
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

        Color[] bg = [new("050714"), new("141426"), new("0e1f33"), new("171122")];
        Color[] amb = [new("2a3550"), new("52445a"), new("506c8c"), new("503642")];
        float[] ambE = [0.72f, 0.68f, 0.66f, 0.64f];
        Color[] dir = [new("9fb4e8"), new("f0a875"), new("fff4dc"), new("e8845a")];
        float[] dirE = [0.85f, 1.08f, 1.42f, 1.00f];
        float[] pitch = [-50f, -28f, -56f, -26f];
        float[] yaw = [-30f, 55f, 18f, -70f];

        Color targetBg = bg[i0].Lerp(bg[i1], s);
        Color targetAmb = amb[i0].Lerp(amb[i1], s);
        float targetAmbE = Mathf.Lerp(ambE[i0], ambE[i1], s);

        // Blend active world event atmosphere (e.g., Aurora Borealis emerald-cyan glow, Golden Tide warmth).
        var ev = GameSession.Instance?.ActiveEvent;
        if (ev != null)
        {
            Color evAmb = new(ev.AmbientHex);
            float pulse = 0.85f + 0.15f * Mathf.Sin(_elapsed * 1.4f);
            targetBg = targetBg.Lerp(evAmb * 0.28f, 0.55f);
            targetAmb = targetAmb.Lerp(evAmb, 0.52f * pulse);
            targetAmbE *= 1.12f;
            if (ev.ForcesRain && GetTree().GetFirstNodeInGroup("free_glyph_fx") is FreeGlyphFx fx && !fx.RainEnabled)
                fx.SetRain(true);
        }

        CurrentBgColor = targetBg;
        _env.BackgroundColor = CurrentBgColor;
        _env.AmbientLightColor = targetAmb;
        _env.AmbientLightEnergy = targetAmbE;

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
