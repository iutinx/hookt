namespace Hookt.Core.Rng;

public static class WeightedPicker
{
    public static T Pick<T>(IReadOnlyList<T> items, Func<T, double> weightOf, IRandom rng)
    {
        double total = 0;
        for (int i = 0; i < items.Count; i++)
        {
            double w = weightOf(items[i]);
            if (w > 0) total += w;
        }
        if (total <= 0)
            throw new InvalidOperationException("Cannot pick from empty or zero-weight pool.");

        double roll = rng.NextDouble() * total;
        double acc = 0;
        T? lastPositive = default;
        for (int i = 0; i < items.Count; i++)
        {
            double w = weightOf(items[i]);
            if (w <= 0) continue;
            lastPositive = items[i];
            acc += w;
            if (roll < acc) return items[i];
        }
        return lastPositive!;
    }
}
