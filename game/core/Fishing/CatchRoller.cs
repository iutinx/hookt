using Hookt.Core.Content;
using Hookt.Core.Rng;
using Hookt.Core.Stats;

namespace Hookt.Core.Fishing;

public sealed record CatchResult(
    FishDef Fish,
    double WeightKg,
    MutationDef? Mutation,
    int Value);

public static class ValueCalculator
{
    /// <summary>
    /// Size factor maps [Min, Max] weight linearly into [0.75, 1.50].
    /// </summary>
    public static int ComputeValue(
        FishDef fish,
        double weightKg,
        MutationDef? mutation,
        IEnumerable<Modifier> modifiers,
        StatContext? context = null)
    {
        double span = Math.Max(fish.WeightKg.Max - fish.WeightKg.Min, 0.0001);
        double t = Math.Clamp((weightKg - fish.WeightKg.Min) / span, 0.0, 1.0);
        double sizeFactor = 0.75 + 0.75 * t;
        double mutMult = mutation?.ValueMultiplier ?? 1.0;
        double raw = fish.BaseValue * sizeFactor * mutMult;
        double final = StatCalculator.Compute(Stat.Value, raw, modifiers, context);
        return Math.Max(1, (int)Math.Round(final));
    }
}

public static class CatchRoller
{
    /// <summary>
    /// Rolls a catch for a cast in <paramref name="region"/> at normalized <paramref name="castDistance"/> [0..1].
    /// Order: resolve zone -> filter eligible fish -> pick rarity (luck-shifted) -> pick fish -> roll size -> roll mutation -> value.
    /// </summary>
    public static CatchResult Roll(
        GameDatabase db,
        RegionDef region,
        double castDistance,
        RodDef rod,
        BaitDef? bait,
        IEnumerable<Modifier>? extraModifiers,
        StatContext context,
        IRandom rng,
        double baseMutationChance = 0.08)
    {
        var allMods = CollectModifiers(rod, bait, extraModifiers);
        var zone = ResolveZone(region, castDistance);
        var effectiveCtx = context with { Region = region.Id, Zone = zone.Id };

        double baseLuck = rod.Base.GetValueOrDefault(Stat.Luck, 0.0);
        double luck = Math.Max(0.0, StatCalculator.Compute(Stat.Luck, baseLuck, allMods, effectiveCtx));

        // Filter zone entries to fish whose time/weather conditions are met.
        var eligible = new List<(FishDef Fish, double Weight)>();
        foreach (var entry in zone.Entries)
        {
            var fish = db.Fish[entry.Fish];
            if (fish.Conditions is null || fish.Conditions.IsMet(effectiveCtx))
                eligible.Add((fish, entry.Weight));
        }
        if (eligible.Count == 0)
            throw new InvalidOperationException($"No eligible fish in region '{region.Id}' zone '{zone.Id}' for context {effectiveCtx}.");

        // Group eligible fish by rarity, then pick rarity using luck-shifted weights.
        var byRarity = eligible.GroupBy(e => e.Fish.Rarity).ToList();
        var pickedGroup = WeightedPicker.Pick(
            byRarity,
            g => ShiftRarityWeight(region.RarityWeights.GetValueOrDefault(g.Key, 0.0), g.Key, luck),
            rng);

        var picked = WeightedPicker.Pick(pickedGroup.ToList(), e => e.Weight, rng).Fish;

        // Roll weight skewed slightly toward normal sizes so record-sized catches feel special.
        double sizeT = Math.Pow(rng.NextDouble(), 1.35);
        double weightKg = Math.Round(picked.WeightKg.Min + (picked.WeightKg.Max - picked.WeightKg.Min) * sizeT, 2);

        // Roll mutation (luck gently increases mutation odds, capped at 50%).
        double mutChance = Math.Clamp(baseMutationChance * (1.0 + luck * 0.005), 0.0, 0.5);
        MutationDef? mutation = null;
        if (rng.NextDouble() < mutChance)
        {
            var validMuts = db.Mutations.Values.Where(m => m.IsMet(effectiveCtx)).ToList();
            if (validMuts.Count > 0)
                mutation = WeightedPicker.Pick(validMuts, m => m.Weight, rng);
        }

        int value = ValueCalculator.ComputeValue(picked, weightKg, mutation, allMods, effectiveCtx);
        return new CatchResult(picked, weightKg, mutation, value);
    }

    public static ZoneDef ResolveZone(RegionDef region, double castDistance)
    {
        ZoneDef? best = null;
        foreach (var z in region.Zones)
        {
            if (castDistance >= z.MinCastDistance && (best is null || z.MinCastDistance > best.MinCastDistance))
                best = z;
        }
        return best ?? region.Zones[0];
    }

    public static double ShiftRarityWeight(double baseWeight, Rarity rarity, double luck)
    {
        if (baseWeight <= 0) return 0;
        double factor = rarity switch
        {
            Rarity.Common => 1.0,
            Rarity.Uncommon => 1.0 + luck * 0.006,
            Rarity.Rare => 1.0 + luck * 0.015,
            Rarity.Epic => 1.0 + luck * 0.030,
            Rarity.Legendary => 1.0 + luck * 0.050,
            _ => 1.0,
        };
        return baseWeight * Math.Max(0.0, factor);
    }

    public static List<Modifier> CollectModifiers(RodDef rod, BaitDef? bait, IEnumerable<Modifier>? extra)
    {
        var list = new List<Modifier>(rod.Modifiers);
        if (bait is not null) list.AddRange(bait.Modifiers);
        if (extra is not null) list.AddRange(extra);
        return list;
    }

    public static double ComputeRodStat(
        Stat stat,
        RodDef rod,
        BaitDef? bait,
        IEnumerable<Modifier>? extra,
        StatContext context)
    {
        double baseVal = rod.Base.GetValueOrDefault(stat, 0.0);
        return StatCalculator.Compute(stat, baseVal, CollectModifiers(rod, bait, extra), context);
    }
}
