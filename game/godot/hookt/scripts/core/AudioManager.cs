#nullable enable
using System.Collections.Generic;
using Godot;
using Hookt.Audio;
using Hookt.World;

namespace Hookt;

/// <summary>
/// Autoload singleton ("Audio") managing:
///  - Audio buses: Master, Ambience, SFX (with runtime 0..1 volume controls for Settings)
///  - Continuous ambient soundscape (water, rain crossfade, wind, distance-attenuated campfire crackle)
///  - Pooled one-shot gameplay & UI SFX (procedural fallbacks, auto-overridable via res://audio/*.wav)
/// </summary>
public partial class AudioManager : Node
{
    public const string BusMaster = "Master";
    public const string BusAmbience = "Ambience";
    public const string BusSfx = "SFX";

    public static AudioManager? Instance { get; private set; }

    public float MasterVolume { get; private set; } = 0.85f;
    public float AmbienceVolume { get; private set; } = 0.75f;
    public float SfxVolume { get; private set; } = 0.85f;

    private AudioStreamPlayer _waterAmb = null!;
    private AudioStreamPlayer _rainAmb = null!;
    private AudioStreamPlayer _windAmb = null!;
    private AudioStreamPlayer _fireAmb = null!;

    private readonly AudioStreamPlayer[] _sfxPool = new AudioStreamPlayer[10];
    private int _sfxCursor;
    private readonly Dictionary<string, AudioStream> _clips = new();

    private FreeGlyphFx? _fx;
    private Node3D? _player;
    private float _rainBlend = 1f;
    private float _fireBlend = 0.3f;

    public override void _Ready()
    {
        Instance = this;
        EnsureBuses();
        ApplyVolumes();
        LoadClips();
        BuildAmbiencePlayers();
        BuildSfxPool();
    }

    public override void _Process(double delta)
    {
        float dt = Mathf.Min(0.1f, (float)delta);
        if (_fx != null && !GodotObject.IsInstanceValid(_fx)) _fx = null;
        if (_player != null && !GodotObject.IsInstanceValid(_player)) _player = null;
        _fx ??= GetTree().GetFirstNodeInGroup("free_glyph_fx") as FreeGlyphFx;
        _player ??= GetTree().GetFirstNodeInGroup("player") as Node3D;

        bool raining = _fx?.RainEnabled ?? false;
        _rainBlend = Mathf.MoveToward(_rainBlend, raining ? 1f : 0f, dt * 0.75f);
        SetPlayerLinear(_rainAmb, _rainBlend * 0.36f);
        SetPlayerLinear(_windAmb, Mathf.Lerp(0.12f, 0.24f, _rainBlend));
        SetPlayerLinear(_waterAmb, 0.26f);

        float targetFire = 0.25f;
        if (_player != null)
        {
            Vector3 firePos = MapQuery.Instance != null
                ? MapQuery.Instance.NearestFire(_player.GlobalPosition)
                : (_fx?.FirePosition ?? new Vector3(-3f, 0.85f, 4f));
            float dist = _player.GlobalPosition.DistanceTo(firePos);
            targetFire = Mathf.Clamp(1f - dist / 14f, 0f, 1f);
            targetFire *= targetFire * 0.45f;
        }
        _fireBlend = Mathf.Lerp(_fireBlend, targetFire, Mathf.Min(1f, dt * 4f));
        SetPlayerLinear(_fireAmb, _fireBlend);
    }

    public void SetMasterVolume(float linear01)
    {
        MasterVolume = Mathf.Clamp(linear01, 0f, 1f);
        ApplyBusVolume(BusMaster, MasterVolume);
    }

    public void SetAmbienceVolume(float linear01)
    {
        AmbienceVolume = Mathf.Clamp(linear01, 0f, 1f);
        ApplyBusVolume(BusAmbience, AmbienceVolume);
    }

    public void SetSfxVolume(float linear01)
    {
        SfxVolume = Mathf.Clamp(linear01, 0f, 1f);
        ApplyBusVolume(BusSfx, SfxVolume);
    }

    public void PlaySfx(string name, float volumeDb = 0f, float pitchScale = 1f)
    {
        if (!_clips.TryGetValue(name, out var stream)) return;
        var p = _sfxPool[_sfxCursor];
        _sfxCursor = (_sfxCursor + 1) % _sfxPool.Length;
        p.Stream = stream;
        p.VolumeDb = volumeDb;
        p.PitchScale = pitchScale;
        p.Play();
    }

    private void EnsureBuses()
    {
        EnsureBus(BusAmbience);
        EnsureBus(BusSfx);
    }

    private static void EnsureBus(string name)
    {
        if (AudioServer.GetBusIndex(name) >= 0) return;
        int idx = AudioServer.BusCount;
        AudioServer.AddBus(idx);
        AudioServer.SetBusName(idx, name);
        AudioServer.SetBusSend(idx, BusMaster);
    }

    private void ApplyVolumes()
    {
        ApplyBusVolume(BusMaster, MasterVolume);
        ApplyBusVolume(BusAmbience, AmbienceVolume);
        ApplyBusVolume(BusSfx, SfxVolume);
    }

    private static void ApplyBusVolume(string busName, float linear01)
    {
        int idx = AudioServer.GetBusIndex(busName);
        if (idx < 0) return;
        bool mute = linear01 <= 0.001f;
        AudioServer.SetBusMute(idx, mute);
        if (!mute)
            AudioServer.SetBusVolumeDb(idx, Mathf.LinearToDb(linear01));
    }

    private void LoadClips()
    {
        _clips["amb_water"] = LoadOrSynth("amb_water", SynthAudio.WaterLoop);
        _clips["amb_rain"] = LoadOrSynth("amb_rain", SynthAudio.RainLoop);
        _clips["amb_wind"] = LoadOrSynth("amb_wind", SynthAudio.WindLoop);
        _clips["amb_fire"] = LoadOrSynth("amb_fire", SynthAudio.FireLoop);

        _clips["cast"] = LoadOrSynth("cast", SynthAudio.CastWhoosh);
        _clips["splash"] = LoadOrSynth("splash", SynthAudio.WaterSplash);
        _clips["nibble"] = LoadOrSynth("nibble", SynthAudio.NibbleTap);
        _clips["bite"] = LoadOrSynth("bite", SynthAudio.BiteAlert);
        _clips["hook"] = LoadOrSynth("hook", SynthAudio.HookSet);
        _clips["reel_tick"] = LoadOrSynth("reel_tick", SynthAudio.ReelTick);
        _clips["catch"] = LoadOrSynth("catch", () => SynthAudio.CatchRarityStinger(0));
        _clips["catch_uncommon"] = LoadOrSynth("catch_uncommon", () => SynthAudio.CatchRarityStinger(1));
        _clips["catch_rare"] = LoadOrSynth("catch_rare", () => SynthAudio.CatchRarityStinger(2));
        _clips["catch_epic"] = LoadOrSynth("catch_epic", () => SynthAudio.CatchRarityStinger(3));
        _clips["catch_legendary"] = LoadOrSynth("catch_legendary", () => SynthAudio.CatchRarityStinger(4));
        _clips["level_up"] = LoadOrSynth("level_up", SynthAudio.LevelUpChime);
        _clips["escape"] = LoadOrSynth("escape", SynthAudio.EscapeSfx);
        _clips["ui_click"] = LoadOrSynth("ui_click", SynthAudio.UiClick);
        _clips["coin"] = LoadOrSynth("coin", SynthAudio.CoinChime);
    }

    private static AudioStream LoadOrSynth(string key, System.Func<AudioStream> fallback)
    {
        string wavPath = $"res://audio/{key}.wav";
        if (ResourceLoader.Exists(wavPath))
            return GD.Load<AudioStream>(wavPath);
        string oggPath = $"res://audio/{key}.ogg";
        if (ResourceLoader.Exists(oggPath))
            return GD.Load<AudioStream>(oggPath);
        return fallback();
    }

    private void BuildAmbiencePlayers()
    {
        _waterAmb = MakeAmbPlayer("WaterAmbience", _clips["amb_water"], 0.26f);
        _rainAmb = MakeAmbPlayer("RainAmbience", _clips["amb_rain"], 0.30f);
        _windAmb = MakeAmbPlayer("WindAmbience", _clips["amb_wind"], 0.16f);
        _fireAmb = MakeAmbPlayer("FireAmbience", _clips["amb_fire"], 0.18f);
    }

    private AudioStreamPlayer MakeAmbPlayer(string name, AudioStream stream, float initialLinear)
    {
        var p = new AudioStreamPlayer
        {
            Name = name,
            Bus = BusAmbience,
            Stream = stream,
            VolumeDb = Mathf.LinearToDb(Mathf.Max(0.0001f, initialLinear)),
            Autoplay = true,
        };
        AddChild(p);
        p.Play();
        return p;
    }

    private void BuildSfxPool()
    {
        for (int i = 0; i < _sfxPool.Length; i++)
        {
            var p = new AudioStreamPlayer { Name = $"Sfx{i}", Bus = BusSfx };
            AddChild(p);
            _sfxPool[i] = p;
        }
    }

    private static void SetPlayerLinear(AudioStreamPlayer p, float linear)
    {
        if (linear <= 0.002f)
        {
            p.VolumeDb = -80f;
            return;
        }
        p.VolumeDb = Mathf.LinearToDb(linear);
    }
}
