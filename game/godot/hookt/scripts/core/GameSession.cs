#nullable enable
using System;
using Godot;
using Hookt.Core.Content;
using Hookt.Core.Economy;
using Hookt.Core.Fishing;
using Hookt.Core.Rng;
using Hookt.Core.Stats;
using Hookt.World;

namespace Hookt;

/// <summary>
/// Autoload singleton ("Game") that owns Hookt.Core state (database, profile, RNG)
/// and bridges Godot world state (time of day, weather) into StatContext.
/// </summary>
public partial class GameSession : Node
{
    public static GameSession Instance { get; private set; } = null!;

    public GameDatabase Db { get; private set; } = null!;
    public PlayerProfile Profile { get; private set; } = null!;
    public IRandom Rng { get; private set; } = null!;
    public RegionDef CurrentRegion { get; private set; } = null!;

    public event Action<CatchResult, bool, bool>? CatchRecorded;
    public event Action? ProfileChanged;

    public override void _Ready()
    {
        Instance = this;
        Db = ContentLoader.LoadFromJson(
            ReadText("res://data/fish.json"),
            ReadText("res://data/rods.json"),
            ReadText("res://data/baits.json"),
            ReadText("res://data/mutations.json"),
            ReadText("res://data/regions.json"));

        var errors = ContentValidator.Validate(Db);
        if (errors.Count > 0)
            GD.PushError("[GameSession] Content validation errors:\n" + string.Join("\n", errors));

        Rng = new SeededRandom((int)(Time.GetTicksUsec() & 0x7FFFFFFF));
        Profile = new PlayerProfile("rod_driftwood", startingCoins: 0);
        CurrentRegion = Db.Regions["region_starter"];
    }

    public RodDef CurrentRod => Db.Rods[Profile.EquippedRodId];
    public BaitDef? CurrentBait => Profile.EquippedBaitId is not null && Db.Baits.TryGetValue(Profile.EquippedBaitId, out var b) ? b : null;

    public StatContext CurrentContext(string? zone = null)
    {
        var lighting = GetTree().GetFirstNodeInGroup("world_lighting") as WorldLighting;
        var fx = GetTree().GetFirstNodeInGroup("free_glyph_fx") as FreeGlyphFx;

        var tod = TimeOfDay.Night;
        if (lighting != null)
        {
            float t = lighting.TimeOfDay;
            tod = t switch
            {
                < 0.15f or >= 0.85f => TimeOfDay.Night,
                < 0.35f => TimeOfDay.Dawn,
                < 0.65f => TimeOfDay.Day,
                _ => TimeOfDay.Dusk,
            };
        }

        var weather = (fx?.RainEnabled ?? false) ? Weather.Rain : Weather.Clear;
        return new StatContext(tod, weather, CurrentRegion.Id, zone);
    }

    public double ComputeStat(Stat stat, string? zone = null) =>
        CatchRoller.ComputeRodStat(stat, CurrentRod, CurrentBait, null, CurrentContext(zone));

    public CatchResult RollCatch(double castDistance)
    {
        var ctx = CurrentContext();
        return CatchRoller.Roll(Db, CurrentRegion, castDistance, CurrentRod, CurrentBait, null, ctx, Rng);
    }

    public (CaughtFish Item, bool IsNewSpecies, bool IsNewRecord) RecordCatch(CatchResult result)
    {
        bool hadSpecies = Profile.Bestiary.TryGetValue(result.Fish.Id, out var prev);
        bool isNewRecord = !hadSpecies || result.WeightKg > prev!.RecordWeightKg;
        var item = Profile.AddCatch(result);
        Profile.ConsumeEquippedBait();
        CatchRecorded?.Invoke(result, !hadSpecies, isNewRecord);
        ProfileChanged?.Invoke();
        return (item, !hadSpecies, isNewRecord);
    }

    public int SellAllUnlocked()
    {
        int earned = Profile.SellAllUnlocked();
        if (earned > 0) ProfileChanged?.Invoke();
        return earned;
    }

    private static string ReadText(string resPath)
    {
        using var f = FileAccess.Open(resPath, FileAccess.ModeFlags.Read);
        return f.GetAsText();
    }
}
