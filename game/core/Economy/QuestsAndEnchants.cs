using Hookt.Core.Content;
using Hookt.Core.Fishing;
using Hookt.Core.Rng;
using Hookt.Core.Stats;

namespace Hookt.Core.Economy;

public enum QuestCategory { Major, Challenge }

public enum QuestObjectiveKind
{
    CatchCount,
    CatchInZone,
    CatchRareOrMutated,
    CatchMinWeightKg,
    DiscoverSpeciesCount,
    SellCoinsTotal,
}

public sealed record EnchantDef(
    string Id,
    string Name,
    string ColorHex,
    string Summary,
    Modifier[] Modifiers);

public sealed record QuestDef(
    string Id,
    string Title,
    QuestCategory Category,
    string Description,
    string ObjectiveText,
    QuestObjectiveKind Kind,
    double TargetValue,
    string? TargetZone,
    int RewardCoins,
    int RewardXp,
    string? RewardBaitId = null,
    int RewardBaitCount = 0);

public sealed class QuestProgress
{
    public double Current { get; set; }
    public bool Claimed { get; set; }
}

public static class EnchantCatalog
{
    public const int EnchantCost = 120;

    public static readonly IReadOnlyList<EnchantDef> All =
    [
        new(
            "enchant_swift",
            "Swift",
            "64e8ff",
            "+25% Bite Speed, +0.03 Control",
            [
                new Modifier(Stat.BiteSpeed, ModifierType.Increased, 25.0),
                new Modifier(Stat.Control, ModifierType.Flat, 0.03),
            ]),
        new(
            "enchant_lucky",
            "Lucky",
            "72f59a",
            "+35 Luck, +10% Fish Value",
            [
                new Modifier(Stat.Luck, ModifierType.Flat, 35.0),
                new Modifier(Stat.Value, ModifierType.Increased, 10.0),
            ]),
        new(
            "enchant_resilient",
            "Resilient",
            "c894ff",
            "+20 Resilience, +0.05 Control",
            [
                new Modifier(Stat.Resilience, ModifierType.Flat, 20.0),
                new Modifier(Stat.Control, ModifierType.Flat, 0.05),
            ]),
        new(
            "enchant_gilded",
            "Gilded",
            "ffd166",
            "+30% Fish Value, +15 Luck",
            [
                new Modifier(Stat.Value, ModifierType.Increased, 30.0),
                new Modifier(Stat.Luck, ModifierType.Flat, 15.0),
            ]),
        new(
            "enchant_abyssal",
            "Abyssal",
            "ff7a90",
            "+25 Luck, +15 Resilience, +15% Value",
            [
                new Modifier(Stat.Luck, ModifierType.Flat, 25.0),
                new Modifier(Stat.Resilience, ModifierType.Flat, 15.0),
                new Modifier(Stat.Value, ModifierType.Increased, 15.0),
            ]),
    ];

    public static EnchantDef? Find(string? id) =>
        id is null ? null : All.FirstOrDefault(e => e.Id == id);

    public static EnchantDef RollDifferent(string? currentId, IRandom rng)
    {
        var pool = All.Where(e => e.Id != currentId).ToList();
        return pool[rng.NextInt(0, pool.Count)];
    }
}

public static class QuestCatalog
{
    public static readonly IReadOnlyList<QuestDef> All =
    [
        // Major Quests
        new(
            "q_first_catch",
            "First Light on the Pier",
            QuestCategory.Major,
            "The Old Angler wants to see your casting form before sharing the island's deeper fishing spots.",
            "Catch 3 fish from anywhere around the island.",
            QuestObjectiveKind.CatchCount,
            3,
            null,
            RewardCoins: 90,
            RewardXp: 100,
            RewardBaitId: "bait_worm",
            RewardBaitCount: 8),
        new(
            "q_cove_explorer",
            "Secrets of the Sheltered Cove",
            QuestCategory.Major,
            "Head west to the sheltered cove jetty or east to the cliff deep waters and haul in catches from deeper pockets.",
            "Catch 2 fish from COVE or DEEP waters.",
            QuestObjectiveKind.CatchInZone,
            2,
            "COVE|DEEP",
            RewardCoins: 170,
            RewardXp: 160),
        new(
            "q_night_lantern",
            "Night Watch Angler",
            QuestCategory.Major,
            "Rare and mutated fish surface more often when patience meets luck. Bring back something worthy of the journal.",
            "Catch 1 Rare+ or Mutated fish.",
            QuestObjectiveKind.CatchRareOrMutated,
            1,
            null,
            RewardCoins: 260,
            RewardXp: 240),

        // Challenge Quests
        new(
            "q_heavy_haul",
            "Heavy Line",
            QuestCategory.Challenge,
            "Test your reel tension against a sizable catch.",
            "Land a single fish weighing at least 2.5 kg.",
            QuestObjectiveKind.CatchMinWeightKg,
            2.5,
            null,
            RewardCoins: 180,
            RewardXp: 150),
        new(
            "q_collector",
            "Tidewater Field Notes",
            QuestCategory.Challenge,
            "Fill out your Bestiary by exploring different times of day and zones around the island.",
            "Discover 4 unique fish species in your Bestiary.",
            QuestObjectiveKind.DiscoverSpeciesCount,
            4,
            null,
            RewardCoins: 240,
            RewardXp: 210),
        new(
            "q_merchant_trade",
            "Dockside Commerce",
            QuestCategory.Challenge,
            "Trade your haul with the Dockside Merchant to fund better rods and enchants.",
            "Earn 150 C$ total from selling fish.",
            QuestObjectiveKind.SellCoinsTotal,
            150,
            null,
            RewardCoins: 140,
            RewardXp: 130),
    ];

    public static QuestDef? Find(string? id) =>
        id is null ? null : All.FirstOrDefault(q => q.Id == id);
}
