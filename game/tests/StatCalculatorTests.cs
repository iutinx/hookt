using Hookt.Core.Stats;
using Xunit;

namespace Hookt.Core.Tests;

public class StatCalculatorTests
{
    [Fact]
    public void NoModifiers_ReturnsBase() =>
        Assert.Equal(10, StatCalculator.Compute(Stat.Luck, 10, []));

    [Fact]
    public void FlatThenIncreasedThenMore()
    {
        Modifier[] mods =
        [
            new(Stat.Luck, ModifierType.Flat, 10),
            new(Stat.Luck, ModifierType.Increased, 50),
            new(Stat.Luck, ModifierType.Increased, 50),
            new(Stat.Luck, ModifierType.More, 100),
            new(Stat.Luck, ModifierType.More, 50),
        ];
        // (10+10) * (1+1.0) * 2 * 1.5 = 120
        Assert.Equal(120, StatCalculator.Compute(Stat.Luck, 10, mods), 6);
    }

    [Fact]
    public void IgnoresOtherStats()
    {
        Modifier[] mods = [new(Stat.Control, ModifierType.Flat, 99)];
        Assert.Equal(5, StatCalculator.Compute(Stat.Luck, 5, mods));
    }

    [Fact]
    public void ConditionalModifier_OnlyAppliesWhenMet()
    {
        Modifier[] mods =
        [
            new(Stat.Luck, ModifierType.Increased, 25, new Condition(TimeOfDay: TimeOfDay.Night)),
        ];
        Assert.Equal(100, StatCalculator.Compute(Stat.Luck, 100, mods, new StatContext(TimeOfDay: TimeOfDay.Day)));
        Assert.Equal(125, StatCalculator.Compute(Stat.Luck, 100, mods, new StatContext(TimeOfDay: TimeOfDay.Night)));
    }
}
