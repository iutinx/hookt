namespace Hookt.Core.Rng;

/// <summary>Injectable RNG so all rolls are deterministic in tests and server-ready.</summary>
public interface IRandom
{
    /// <summary>Uniform double in [0, 1).</summary>
    double NextDouble();
    /// <summary>Uniform integer in [minInclusive, maxExclusive).</summary>
    int NextInt(int minInclusive, int maxExclusive);
    /// <summary>Uniform double in [min, max).</summary>
    double NextRange(double min, double max) => min + NextDouble() * (max - min);
}

public sealed class SeededRandom(int seed) : IRandom
{
    private readonly Random _rng = new(seed);
    public double NextDouble() => _rng.NextDouble();
    public int NextInt(int minInclusive, int maxExclusive) => _rng.Next(minInclusive, maxExclusive);
}
