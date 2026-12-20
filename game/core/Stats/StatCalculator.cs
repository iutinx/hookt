namespace Hookt.Core.Stats;

public static class StatCalculator
{
    /// <summary>
    /// final = (base + sum(Flat)) * (1 + sum(Increased)/100) * product(1 + More/100)
    /// </summary>
    public static double Compute(
        Stat stat,
        double baseValue,
        IEnumerable<Modifier> modifiers,
        StatContext? context = null)
    {
        context ??= new StatContext();
        double flat = 0, increased = 0, more = 1;

        foreach (var m in modifiers)
        {
            if (m.Stat != stat || !m.Applies(context)) continue;
            switch (m.Type)
            {
                case ModifierType.Flat: flat += m.Value; break;
                case ModifierType.Increased: increased += m.Value; break;
                case ModifierType.More: more *= 1 + m.Value / 100.0; break;
            }
        }

        return (baseValue + flat) * (1 + increased / 100.0) * more;
    }
}
