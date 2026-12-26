using Hookt.Core.Stats;

namespace Hookt.Core.Economy;

public sealed record WorldEventDef(
    string Id,
    string Name,
    string Announcement,
    string AccentHex,
    string AmbientHex,
    float DurationSeconds,
    double BonusMutationChance,
    bool ForcesRain,
    Modifier[] Modifiers);

public sealed record BobberDef(
    string Id,
    string Name,
    int Price,
    string PrimaryHex,
    string AccentHex,
    string Description,
    Modifier[] Modifiers);

public sealed record LanternDef(
    string Id,
    string Name,
    int Price,
    string LightHex,
    float LightEnergy,
    float LightRange,
    string Description,
    Modifier[] Modifiers);

public static class WorldEventCatalog
{
    public static readonly IReadOnlyList<WorldEventDef> All =
    [
        new(
            "evt_aurora",
            "Aurora Borealis",
            "Tonight is the elusive Aurora Borealis! Luck & mutations are drastically multiplied.",
            "54f5b8",
            "26585c",
            DurationSeconds: 75f,
            BonusMutationChance: 0.18,
            ForcesRain: false,
            Modifiers:
            [
                new Modifier(Stat.Luck, ModifierType.Flat, 65.0),
                new Modifier(Stat.Value, ModifierType.Increased, 20.0),
            ]),
        new(
            "evt_misty_tide",
            "Misty Tide",
            "A silver mist rolls across the cove — elusive bites stir beneath the foam.",
            "96d4ff",
            "364a66",
            DurationSeconds: 70f,
            BonusMutationChance: 0.08,
            ForcesRain: false,
            Modifiers:
            [
                new Modifier(Stat.Luck, ModifierType.Flat, 35.0),
                new Modifier(Stat.BiteSpeed, ModifierType.Increased, 20.0),
            ]),
        new(
            "evt_golden_tide",
            "Golden Tide",
            "Golden light shimmers across the water — every catch fetches bonus coins!",
            "ffd166",
            "5c4a2e",
            DurationSeconds: 65f,
            BonusMutationChance: 0.10,
            ForcesRain: false,
            Modifiers:
            [
                new Modifier(Stat.Value, ModifierType.Increased, 35.0),
                new Modifier(Stat.Luck, ModifierType.Flat, 20.0),
            ]),
        new(
            "evt_storm_surge",
            "Storm Surge",
            "A fierce squall sweeps the island — heavy and rain-loving fish swarm the surface!",
            "68b8ff",
            "25344d",
            DurationSeconds: 75f,
            BonusMutationChance: 0.12,
            ForcesRain: true,
            Modifiers:
            [
                new Modifier(Stat.Luck, ModifierType.Flat, 45.0),
                new Modifier(Stat.BiteSpeed, ModifierType.Increased, 25.0),
            ]),
    ];

    public static WorldEventDef? Find(string? id) =>
        id is null ? null : All.FirstOrDefault(e => e.Id == id);
}

public static class GearCatalog
{
    public const string StarterBobberId = "bobber_cork";
    public const string StarterLanternId = "lantern_none";

    public static readonly IReadOnlyList<BobberDef> Bobbers =
    [
        new(
            "bobber_cork",
            "Classic Cork",
            0,
            "e8483c",
            "f5f2ea",
            "Trusty hand-painted red and ivory fishing float.",
            []),
        new(
            "bobber_sea_glass",
            "Sea Glass Float",
            85,
            "5ef0dc",
            "c8fff6",
            "Polished sea-glass sphere that draws quicker nibbles (+12% Bite Speed).",
            [new Modifier(Stat.BiteSpeed, ModifierType.Increased, 12.0)]),
        new(
            "bobber_amber_bell",
            "Amber Bell",
            180,
            "ffd166",
            "fff0bd",
            "Chiming brass float prized by dusk anglers (+18 Luck).",
            [new Modifier(Stat.Luck, ModifierType.Flat, 18.0)]),
        new(
            "bobber_abyss_orb",
            "Abyssal Orb",
            360,
            "b47cff",
            "e8d4ff",
            "Luminous deep-sea pearl that steadies wild catches (+25 Luck, +10 Resilience).",
            [
                new Modifier(Stat.Luck, ModifierType.Flat, 25.0),
                new Modifier(Stat.Resilience, ModifierType.Flat, 10.0),
            ]),
    ];

    public static readonly IReadOnlyList<LanternDef> Lanterns =
    [
        new(
            "lantern_none",
            "No Lantern",
            0,
            "000000",
            0f,
            0f,
            "Travel light by moonlight and shoreline braziers.",
            []),
        new(
            "lantern_tallow",
            "Tallow Hip Lamp",
            75,
            "ffaa55",
            2.1f,
            7.0f,
            "Cozy warm hip lamp that lights the trail at night (+8 Luck).",
            [new Modifier(Stat.Luck, ModifierType.Flat, 8.0)]),
        new(
            "lantern_seafarer",
            "Seafarer Brass",
            190,
            "ffd278",
            3.0f,
            9.8f,
            "Storm-proof brass lantern with bright golden reach (+14 Luck, +10% Value).",
            [
                new Modifier(Stat.Luck, ModifierType.Flat, 14.0),
                new Modifier(Stat.Value, ModifierType.Increased, 10.0),
            ]),
        new(
            "lantern_aurora",
            "Aurora Prism",
            380,
            "68f5e4",
            3.5f,
            11.5f,
            "Crystalline lantern radiating northern-light glow (+24 Luck, +15% Bite Speed).",
            [
                new Modifier(Stat.Luck, ModifierType.Flat, 24.0),
                new Modifier(Stat.BiteSpeed, ModifierType.Increased, 15.0),
            ]),
    ];

    public static BobberDef FindBobber(string? id) =>
        Bobbers.FirstOrDefault(b => b.Id == id) ?? Bobbers[0];

    public static LanternDef FindLantern(string? id) =>
        Lanterns.FirstOrDefault(l => l.Id == id) ?? Lanterns[0];
}
