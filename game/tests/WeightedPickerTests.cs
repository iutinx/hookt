using Hookt.Core.Rng;
using Xunit;

namespace Hookt.Core.Tests;

public class WeightedPickerTests
{
    [Fact]
    public void SameSeed_ProducesIdenticalSequence()
    {
        string[] items = ["a", "b", "c"];
        double[] weights = [10, 30, 60];
        var r1 = new SeededRandom(12345);
        var r2 = new SeededRandom(12345);

        for (int i = 0; i < 50; i++)
        {
            var p1 = WeightedPicker.Pick(items, x => weights[Array.IndexOf(items, x)], r1);
            var p2 = WeightedPicker.Pick(items, x => weights[Array.IndexOf(items, x)], r2);
            Assert.Equal(p1, p2);
        }
    }

    [Fact]
    public void ZeroAndNegativeWeights_AreNeverPicked()
    {
        (string Name, double W)[] items = [("zero", 0), ("neg", -5), ("only", 1)];
        var rng = new SeededRandom(7);
        for (int i = 0; i < 100; i++)
            Assert.Equal("only", WeightedPicker.Pick(items, x => x.W, rng).Name);
    }

    [Fact]
    public void EmptyOrZeroTotal_Throws()
    {
        var rng = new SeededRandom(1);
        Assert.Throws<InvalidOperationException>(() =>
            WeightedPicker.Pick(Array.Empty<string>(), _ => 1, rng));
        Assert.Throws<InvalidOperationException>(() =>
            WeightedPicker.Pick(["a"], _ => 0, rng));
    }

    [Fact]
    public void Distribution_ApproximatesWeights()
    {
        (string Name, double W)[] items = [("a", 75), ("b", 25)];
        var rng = new SeededRandom(99);
        int aCount = 0;
        const int n = 20_000;
        for (int i = 0; i < n; i++)
            if (WeightedPicker.Pick(items, x => x.W, rng).Name == "a") aCount++;

        Assert.InRange(aCount / (double)n, 0.73, 0.77);
    }
}
