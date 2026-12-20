namespace Hookt.Core.Stats;

public enum Stat
{
    Luck,
    Control,
    Resilience,
    LineStrength,
    BiteSpeed,
    LureSpeed,
    CastDistance,
    Value,
}

public enum ModifierType
{
    /// <summary>Added to the base value.</summary>
    Flat,
    /// <summary>Percent; all Increased modifiers are summed into one pool.</summary>
    Increased,
    /// <summary>Percent; each More modifier multiplies separately.</summary>
    More,
}

public enum TimeOfDay { Day, Dusk, Night, Dawn }

public enum Weather { Clear, Rain, Fog }
