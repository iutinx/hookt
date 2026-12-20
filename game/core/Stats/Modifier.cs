namespace Hookt.Core.Stats;

/// <summary>Snapshot of the world used to evaluate conditional modifiers.</summary>
public sealed record StatContext(
    TimeOfDay? TimeOfDay = null,
    Weather? Weather = null,
    string? Region = null,
    string? Zone = null);

/// <summary>A condition; null fields mean "don't care".</summary>
public sealed record Condition(
    TimeOfDay? TimeOfDay = null,
    Weather? Weather = null,
    string? Region = null,
    string? Zone = null)
{
    public bool IsMet(StatContext ctx) =>
        (TimeOfDay is null || TimeOfDay == ctx.TimeOfDay) &&
        (Weather is null || Weather == ctx.Weather) &&
        (Region is null || Region == ctx.Region) &&
        (Zone is null || Zone == ctx.Zone);
}

public sealed record Modifier(
    Stat Stat,
    ModifierType Type,
    double Value,
    Condition? Condition = null)
{
    public bool Applies(StatContext ctx) => Condition is null || Condition.IsMet(ctx);
}
