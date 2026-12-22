using Hookt.Core.Stats;

namespace Hookt.Core.Content;

public enum Rarity { Common, Uncommon, Rare, Epic, Legendary }

public enum FishBehaviorType { Steady, Darting, Heavy, Erratic }

public sealed record WeightRange(double Min, double Max);

public sealed record FishBehavior(
    FishBehaviorType Type,
    double Speed,
    double Erratic,
    double Strength);

public sealed record FishConditions(
    TimeOfDay[]? TimeOfDay = null,
    Weather[]? Weather = null)
{
    public bool IsMet(StatContext ctx)
    {
        if (TimeOfDay is { Length: > 0 } && (ctx.TimeOfDay is null || !TimeOfDay.Contains(ctx.TimeOfDay.Value)))
            return false;
        if (Weather is { Length: > 0 } && (ctx.Weather is null || !Weather.Contains(ctx.Weather.Value)))
            return false;
        return true;
    }
}

public sealed record FishGlyph(string Char, string Color);

public sealed record FishDef(
    string Id,
    string Name,
    Rarity Rarity,
    string[] Tags,
    double BaseValue,
    WeightRange WeightKg,
    FishBehavior Behavior,
    FishConditions? Conditions,
    FishGlyph Glyph,
    string Lore);

public sealed record RodDef(
    string Id,
    string Name,
    int Price,
    Dictionary<Stat, double> Base,
    Modifier[] Modifiers,
    int EnchantSlots);

public sealed record BaitDef(
    string Id,
    string Name,
    int Price,
    int Stack,
    Modifier[] Modifiers);

public sealed record MutationDef(
    string Id,
    string Name,
    double Weight,
    double ValueMultiplier,
    string Tint,
    bool Glow,
    Condition[]? Conditions = null)
{
    public bool IsMet(StatContext ctx) =>
        Conditions is null || Conditions.Length == 0 || Conditions.All(c => c.IsMet(ctx));
}

public sealed record ZoneEntry(string Fish, double Weight);

public sealed record ZoneDef(
    string Id,
    double MinCastDistance,
    ZoneEntry[] Entries);

public sealed record WeatherWeight(Weather Weather, double Weight);

public sealed record RegionDef(
    string Id,
    string Name,
    string Biome,
    ZoneDef[] Zones,
    Dictionary<Rarity, double> RarityWeights,
    WeatherWeight[] Weather);

public sealed class GameDatabase
{
    public IReadOnlyDictionary<string, FishDef> Fish { get; }
    public IReadOnlyDictionary<string, RodDef> Rods { get; }
    public IReadOnlyDictionary<string, BaitDef> Baits { get; }
    public IReadOnlyDictionary<string, MutationDef> Mutations { get; }
    public IReadOnlyDictionary<string, RegionDef> Regions { get; }

    public GameDatabase(
        IReadOnlyDictionary<string, FishDef> fish,
        IReadOnlyDictionary<string, RodDef> rods,
        IReadOnlyDictionary<string, BaitDef> baits,
        IReadOnlyDictionary<string, MutationDef> mutations,
        IReadOnlyDictionary<string, RegionDef> regions)
    {
        Fish = fish;
        Rods = rods;
        Baits = baits;
        Mutations = mutations;
        Regions = regions;
    }
}
