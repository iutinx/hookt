using Hookt.Core.Content;
using Hookt.Core.Fishing;
using Hookt.Core.Rng;
using Hookt.Core.Stats;
using Xunit;
using Xunit.Abstractions;

namespace Hookt.Core.Tests;

public class CatchRollerTests(ITestOutputHelper output)
{
    private readonly GameDatabase _db = ContentLoader.LoadFromDirectory(ContentValidationTests.DataDir);

    [Fact]
    public void Roll_IsDeterministicWithSameSeed()
    {
        var region = _db.Regions["region_starter"];
        var rod = _db.Rods["rod_driftwood"];
        var ctx = new StatContext(TimeOfDay.Night, Weather.Rain);

        var a = CatchRoller.Roll(_db, region, 0.8, rod, null, null, ctx, new SeededRandom(777));
        var b = CatchRoller.Roll(_db, region, 0.8, rod, null, null, ctx, new SeededRandom(777));

        Assert.Equal(a.Fish.Id, b.Fish.Id);
        Assert.Equal(a.WeightKg, b.WeightKg);
        Assert.Equal(a.Mutation?.Id, b.Mutation?.Id);
        Assert.Equal(a.Value, b.Value);
    }

    [Fact]
    public void TimeAndWeatherConditions_FilterFish()
    {
        var region = _db.Regions["region_starter"];
        var rod = _db.Rods["rod_tidecaller"];
        var dayClear = new StatContext(TimeOfDay.Day, Weather.Clear);
        var rng = new SeededRandom(42);

        for (int i = 0; i < 400; i++)
        {
            var r = CatchRoller.Roll(_db, region, 0.9, rod, null, null, dayClear, rng);
            Assert.NotEqual("fish_moonscale", r.Fish.Id);
            Assert.NotEqual("fish_lantern_eel", r.Fish.Id);
            Assert.NotEqual("fish_raindarter", r.Fish.Id);
            Assert.NotEqual("mut_luminous", r.Mutation?.Id);
        }
    }

    [Fact]
    public void ShallowCast_NeverCatchesDeepOnlyFish()
    {
        var region = _db.Regions["region_starter"];
        var rod = _db.Rods["rod_tidecaller"];
        var ctx = new StatContext(TimeOfDay.Night, Weather.Rain);
        var rng = new SeededRandom(123);

        for (int i = 0; i < 400; i++)
        {
            var r = CatchRoller.Roll(_db, region, 0.2, rod, null, null, ctx, rng);
            Assert.NotEqual("fish_ironcarp", r.Fish.Id);
            Assert.NotEqual("fish_lantern_eel", r.Fish.Id);
            Assert.NotEqual("mut_abyssal", r.Mutation?.Id);
        }
    }

    [Fact]
    public void HigherLuck_IncreasesRarePlusRate()
    {
        var region = _db.Regions["region_starter"];
        var starter = _db.Rods["rod_driftwood"];
        var best = _db.Rods["rod_tidecaller"];
        var bait = _db.Baits["bait_deep_lure"];
        var ctx = new StatContext(TimeOfDay.Night, Weather.Rain);

        const int n = 10_000;
        int rareLow = 0, rareHigh = 0;
        var r1 = new SeededRandom(1);
        var r2 = new SeededRandom(1);
        for (int i = 0; i < n; i++)
        {
            if (CatchRoller.Roll(_db, region, 0.8, starter, null, null, ctx, r1).Fish.Rarity >= Rarity.Rare) rareLow++;
            if (CatchRoller.Roll(_db, region, 0.8, best, bait, null, ctx, r2).Fish.Rarity >= Rarity.Rare) rareHigh++;
        }
        Assert.True(rareHigh > rareLow * 1.4, $"Expected high luck rare+ ({rareHigh}) >> low luck ({rareLow})");
    }

    [Fact]
    public void ValueCalculator_ScalesWithSizeMutationAndModifiers()
    {
        var fish = _db.Fish["fish_ashgill"]; // base 12, 0.3..2.1
        var mut = _db.Mutations["mut_gilded"]; // 2.2x
        Modifier[] mods = [new(Stat.Value, ModifierType.Increased, 50)];

        int minPlain = ValueCalculator.ComputeValue(fish, fish.WeightKg.Min, null, []);
        int maxPlain = ValueCalculator.ComputeValue(fish, fish.WeightKg.Max, null, []);
        int maxMutMod = ValueCalculator.ComputeValue(fish, fish.WeightKg.Max, mut, mods);

        Assert.Equal(9, minPlain);   // 12 * 0.75 = 9
        Assert.Equal(18, maxPlain);  // 12 * 1.50 = 18
        Assert.Equal(59, maxMutMod); // 12 * 1.50 * 2.2 * 1.5 = 59.4 -> 59
    }

    [Fact]
    public void MonteCarlo_BalanceReport_50kRolls()
    {
        var region = _db.Regions["region_starter"];
        var rod = _db.Rods["rod_driftwood"];
        var ctx = new StatContext(TimeOfDay.Night, Weather.Rain);
        var rng = new SeededRandom(2026);

        const int n = 50_000;
        var counts = new Dictionary<Rarity, int>();
        long totalValue = 0;
        int mutated = 0;

        for (int i = 0; i < n; i++)
        {
            var r = CatchRoller.Roll(_db, region, 0.8, rod, null, null, ctx, rng);
            counts[r.Fish.Rarity] = counts.GetValueOrDefault(r.Fish.Rarity) + 1;
            totalValue += r.Value;
            if (r.Mutation is not null) mutated++;
        }

        double avgCoins = totalValue / (double)n;
        output.WriteLine($"50k rolls (Driftwood, Deep, Night+Rain): avg={avgCoins:F1} coins, mutated={mutated * 100.0 / n:F2}%");
        foreach (Rarity rar in Enum.GetValues<Rarity>())
            output.WriteLine($"  {rar,-10}: {counts.GetValueOrDefault(rar) * 100.0 / n:F2}%");

        Assert.True(counts[Rarity.Common] > counts[Rarity.Uncommon]);
        Assert.True(counts[Rarity.Uncommon] > counts[Rarity.Rare]);
        Assert.True(counts[Rarity.Rare] > counts[Rarity.Epic]);
        Assert.True(counts[Rarity.Epic] > counts[Rarity.Legendary]);
        Assert.InRange(avgCoins, 20.0, 50.0);
    }
}
