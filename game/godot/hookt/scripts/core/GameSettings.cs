#nullable enable
using System;
using System.Text.Json;
using Godot;
using Hookt.Render;
using Hookt.World;

namespace Hookt;

/// <summary>
/// Persisted user settings (user://settings.json) covering audio, ASCII renderer, and world tuning.
/// </summary>
public sealed class GameSettings
{
    public const string SettingsPath = "user://settings.json";

    public int CellWidth { get; set; } = 8;
    public float GrassDensity { get; set; } = 1.0f;
    public float OutlineStrength { get; set; } = 0.60f;
    public float BloomStrength { get; set; } = 0.45f;
    public float VignetteStrength { get; set; } = 0.55f;
    public float MasterVolume { get; set; } = 0.85f;
    public float AmbienceVolume { get; set; } = 0.75f;
    public float SfxVolume { get; set; } = 0.85f;
    public float DayLengthSeconds { get; set; } = 60f;
    public bool ShowPerfOverlay { get; set; } = false;

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static GameSettings Load()
    {
        if (!FileAccess.FileExists(SettingsPath))
            return new GameSettings();
        try
        {
            using var f = FileAccess.Open(SettingsPath, FileAccess.ModeFlags.Read);
            var loaded = JsonSerializer.Deserialize<GameSettings>(f.GetAsText());
            return loaded ?? new GameSettings();
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[GameSettings] Failed to load settings, using defaults: {ex.Message}");
            return new GameSettings();
        }
    }

    public void Save()
    {
        try
        {
            using var f = FileAccess.Open(SettingsPath, FileAccess.ModeFlags.Write);
            f?.StoreString(JsonSerializer.Serialize(this, JsonOpts));
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[GameSettings] Failed to save settings: {ex.Message}");
        }
    }

    public void ResetDefaults()
    {
        var d = new GameSettings();
        CellWidth = d.CellWidth;
        GrassDensity = d.GrassDensity;
        OutlineStrength = d.OutlineStrength;
        BloomStrength = d.BloomStrength;
        VignetteStrength = d.VignetteStrength;
        MasterVolume = d.MasterVolume;
        AmbienceVolume = d.AmbienceVolume;
        SfxVolume = d.SfxVolume;
        DayLengthSeconds = d.DayLengthSeconds;
        ShowPerfOverlay = d.ShowPerfOverlay;
    }

    public void ApplyToTree(SceneTree tree)
    {
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.SetMasterVolume(MasterVolume);
            AudioManager.Instance.SetAmbienceVolume(AmbienceVolume);
            AudioManager.Instance.SetSfxVolume(SfxVolume);
        }

        if (tree.GetFirstNodeInGroup("ascii_view") is AsciiView view)
        {
            view.SetCellWidth(CellWidth);
            view.OutlineStrength = OutlineStrength;
            view.BloomStrength = BloomStrength;
            view.VignetteStrength = VignetteStrength;
            view.ShowPerfOverlay = ShowPerfOverlay;
        }

        if (tree.GetFirstNodeInGroup("free_glyph_fx") is FreeGlyphFx fx)
            fx.SetGrassDensity(GrassDensity);

        if (tree.GetFirstNodeInGroup("world_lighting") is WorldLighting lighting)
            lighting.DayLengthSeconds = Mathf.Clamp(DayLengthSeconds, 15f, 600f);
    }
}
