using System.Text.Json;
using Hookt.Core.Content;
using Hookt.Core.Fishing;
using Hookt.Core.Rng;
using Hookt.Core.Stats;

namespace Hookt.Core.Economy;

public sealed record CaughtFish(
    Guid InstanceId,
    string FishId,
    double WeightKg,
    string? MutationId,
    int Value,
    bool Locked = false);

public sealed class BestiaryEntry
{
    public int CaughtCount { get; set; }
    public double RecordWeightKg { get; set; }
    public HashSet<string> MutationsFound { get; set; } = new(StringComparer.Ordinal);
}

public sealed class PlayerProfile
{
    public int Coins { get; private set; }
    public int Level { get; private set; } = 1;
    public int Xp { get; private set; }
    public int XpToNextLevel => XpRequiredForLevel(Level);
    public string EquippedRodId { get; private set; }
    public string? EquippedBaitId { get; private set; }
    public string EquippedBobberId { get; private set; } = GearCatalog.StarterBobberId;
    public string EquippedLanternId { get; private set; } = GearCatalog.StarterLanternId;
    public HashSet<string> OwnedRods { get; } = new(StringComparer.Ordinal);
    public HashSet<string> OwnedBobbers { get; } = new(StringComparer.Ordinal) { GearCatalog.StarterBobberId };
    public HashSet<string> OwnedLanterns { get; } = new(StringComparer.Ordinal) { GearCatalog.StarterLanternId };
    public Dictionary<string, int> BaitCounts { get; } = new(StringComparer.Ordinal);
    public List<CaughtFish> Inventory { get; } = [];
    public Dictionary<string, BestiaryEntry> Bestiary { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> RodEnchants { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, QuestProgress> Quests { get; } = new(StringComparer.Ordinal);
    public string? TrackedQuestId { get; set; } = "q_first_catch";
    public int TotalSalesCoins { get; private set; }

    public PlayerProfile(string starterRodId, int startingCoins = 0)
    {
        EquippedRodId = starterRodId;
        OwnedRods.Add(starterRodId);
        Coins = startingCoins;
    }

    public static int XpRequiredForLevel(int level)
    {
        int n = Math.Max(1, level) - 1;
        return 100 + n * 45 + n * n * 5;
    }

    public static int CalculateCatchXp(CatchResult result)
    {
        int baseXp = result.Fish.Rarity switch
        {
            Rarity.Common => 20,
            Rarity.Uncommon => 38,
            Rarity.Rare => 75,
            Rarity.Epic => 140,
            Rarity.Legendary => 260,
            _ => 20,
        };
        int weightBonus = (int)Math.Round(Math.Max(0.0, result.WeightKg) * 4.5);
        double total = baseXp + weightBonus;
        if (result.Mutation is not null) total *= 1.45;
        return Math.Max(5, (int)Math.Round(total));
    }

    public (int XpGained, int LevelsGained) AddXp(int amount)
    {
        if (amount <= 0) return (0, 0);
        Xp += amount;
        int gained = 0;
        while (Xp >= XpToNextLevel)
        {
            Xp -= XpToNextLevel;
            Level++;
            gained++;
        }
        return (amount, gained);
    }

    public CaughtFish AddCatch(CatchResult result, string? zoneName = null)
    {
        var item = new CaughtFish(
            Guid.NewGuid(),
            result.Fish.Id,
            result.WeightKg,
            result.Mutation?.Id,
            result.Value);
        Inventory.Add(item);

        if (!Bestiary.TryGetValue(result.Fish.Id, out var entry))
        {
            entry = new BestiaryEntry();
            Bestiary[result.Fish.Id] = entry;
        }
        entry.CaughtCount++;
        if (result.WeightKg > entry.RecordWeightKg)
            entry.RecordWeightKg = result.WeightKg;
        if (result.Mutation is not null)
            entry.MutationsFound.Add(result.Mutation.Id);

        AdvanceQuestsOnCatch(result, zoneName);
        return item;
    }

    public int SellFish(Guid instanceId)
    {
        int idx = Inventory.FindIndex(f => f.InstanceId == instanceId);
        if (idx < 0 || Inventory[idx].Locked) return 0;
        int val = Inventory[idx].Value;
        Inventory.RemoveAt(idx);
        Coins += val;
        TotalSalesCoins += val;
        SyncSellQuests();
        return val;
    }

    public int SellAllUnlocked()
    {
        int total = 0;
        for (int i = Inventory.Count - 1; i >= 0; i--)
        {
            if (Inventory[i].Locked) continue;
            total += Inventory[i].Value;
            Inventory.RemoveAt(i);
        }
        Coins += total;
        TotalSalesCoins += total;
        SyncSellQuests();
        return total;
    }

    public EnchantDef? GetRodEnchant(string rodId) =>
        RodEnchants.TryGetValue(rodId, out var id) ? EnchantCatalog.Find(id) : null;

    public EnchantDef? EnchantRod(string rodId, IRandom rng, int cost = EnchantCatalog.EnchantCost)
    {
        if (!OwnedRods.Contains(rodId) || Coins < cost) return null;
        Coins -= cost;
        RodEnchants.TryGetValue(rodId, out var current);
        var rolled = EnchantCatalog.RollDifferent(current, rng);
        RodEnchants[rodId] = rolled.Id;
        return rolled;
    }

    public const int AppraiseCost = 35;

    /// <summary>Re-rolls weight (gently upward-biased) and mutation on an inventory fish for a fee.</summary>
    public CaughtFish? AppraiseFish(Guid instanceId, GameDatabase db, StatContext ctx, IRandom rng, int cost = AppraiseCost)
    {
        int idx = Inventory.FindIndex(f => f.InstanceId == instanceId);
        if (idx < 0 || Coins < cost) return null;
        var existing = Inventory[idx];
        if (!db.Fish.TryGetValue(existing.FishId, out var fish)) return null;

        Coins -= cost;
        // Slight upward bias (0.85 exponent instead of 1.35) so appraisal feels rewarding.
        double t = Math.Pow(rng.NextDouble(), 0.85);
        double newWeight = Math.Round(fish.WeightKg.Min + (fish.WeightKg.Max - fish.WeightKg.Min) * t, 2);

        MutationDef? mut = existing.MutationId is not null && db.Mutations.TryGetValue(existing.MutationId, out var em) ? em : null;
        if (rng.NextDouble() < 0.28)
        {
            var valid = db.Mutations.Values.Where(m => m.IsMet(ctx)).ToList();
            if (valid.Count > 0)
                mut = WeightedPicker.Pick(valid, m => m.Weight, rng);
        }

        int newVal = ValueCalculator.ComputeValue(fish, newWeight, mut, [], ctx);
        var updated = existing with { WeightKg = newWeight, MutationId = mut?.Id, Value = newVal };
        Inventory[idx] = updated;

        if (Bestiary.TryGetValue(fish.Id, out var entry))
        {
            if (newWeight > entry.RecordWeightKg) entry.RecordWeightKg = newWeight;
            if (mut is not null) entry.MutationsFound.Add(mut.Id);
        }
        return updated;
    }

    public QuestProgress GetQuestProgress(string questId)
    {
        if (!Quests.TryGetValue(questId, out var qp))
        {
            qp = new QuestProgress();
            Quests[questId] = qp;
        }
        return qp;
    }

    public bool IsQuestReadyToClaim(QuestDef quest)
    {
        var qp = GetQuestProgress(quest.Id);
        return !qp.Claimed && qp.Current >= quest.TargetValue;
    }

    public bool HasAnyClaimableQuest() => QuestCatalog.All.Any(IsQuestReadyToClaim);

    public (bool Claimed, int CoinsAwarded, int XpAwarded, int LevelsGained) ClaimQuest(string questId)
    {
        var quest = QuestCatalog.Find(questId);
        if (quest is null || !IsQuestReadyToClaim(quest))
            return (false, 0, 0, 0);

        var qp = GetQuestProgress(quest.Id);
        qp.Claimed = true;
        Coins += quest.RewardCoins;
        var (xpGained, lvls) = AddXp(quest.RewardXp);
        if (quest.RewardBaitId is not null && quest.RewardBaitCount > 0)
            BaitCounts[quest.RewardBaitId] = BaitCounts.GetValueOrDefault(quest.RewardBaitId) + quest.RewardBaitCount;

        if (TrackedQuestId == quest.Id)
        {
            TrackedQuestId = QuestCatalog.All.FirstOrDefault(q => !GetQuestProgress(q.Id).Claimed)?.Id;
        }
        return (true, quest.RewardCoins, xpGained, lvls);
    }

    private void AdvanceQuestsOnCatch(CatchResult result, string? zoneName)
    {
        foreach (var q in QuestCatalog.All)
        {
            var qp = GetQuestProgress(q.Id);
            if (qp.Claimed) continue;
            switch (q.Kind)
            {
                case QuestObjectiveKind.CatchCount:
                    qp.Current = Math.Min(q.TargetValue, qp.Current + 1);
                    break;
                case QuestObjectiveKind.CatchInZone:
                    if (!string.IsNullOrEmpty(zoneName) && q.TargetZone is not null)
                    {
                        var zones = q.TargetZone.Split('|');
                        if (zones.Any(z => string.Equals(z, zoneName, StringComparison.OrdinalIgnoreCase)))
                            qp.Current = Math.Min(q.TargetValue, qp.Current + 1);
                    }
                    break;
                case QuestObjectiveKind.CatchRareOrMutated:
                    if (result.Fish.Rarity >= Rarity.Rare || result.Mutation is not null)
                        qp.Current = Math.Min(q.TargetValue, qp.Current + 1);
                    break;
                case QuestObjectiveKind.CatchMinWeightKg:
                    if (result.WeightKg >= q.TargetValue)
                        qp.Current = q.TargetValue;
                    else
                        qp.Current = Math.Max(qp.Current, Math.Round(result.WeightKg, 2));
                    break;
                case QuestObjectiveKind.DiscoverSpeciesCount:
                    qp.Current = Math.Min(q.TargetValue, Bestiary.Count);
                    break;
            }
        }
    }

    private void SyncSellQuests()
    {
        foreach (var q in QuestCatalog.All)
        {
            if (q.Kind != QuestObjectiveKind.SellCoinsTotal) continue;
            var qp = GetQuestProgress(q.Id);
            if (!qp.Claimed)
                qp.Current = Math.Min(q.TargetValue, TotalSalesCoins);
        }
    }

    public bool ToggleLock(Guid instanceId)
    {
        int idx = Inventory.FindIndex(f => f.InstanceId == instanceId);
        if (idx < 0) return false;
        Inventory[idx] = Inventory[idx] with { Locked = !Inventory[idx].Locked };
        return true;
    }

    public bool BuyRod(RodDef rod)
    {
        if (OwnedRods.Contains(rod.Id) || Coins < rod.Price) return false;
        Coins -= rod.Price;
        OwnedRods.Add(rod.Id);
        return true;
    }

    public bool EquipRod(string rodId)
    {
        if (!OwnedRods.Contains(rodId)) return false;
        EquippedRodId = rodId;
        return true;
    }

    public bool BuyBobber(BobberDef bobber)
    {
        if (OwnedBobbers.Contains(bobber.Id) || Coins < bobber.Price) return false;
        Coins -= bobber.Price;
        OwnedBobbers.Add(bobber.Id);
        return true;
    }

    public bool EquipBobber(string bobberId)
    {
        if (!OwnedBobbers.Contains(bobberId)) return false;
        EquippedBobberId = bobberId;
        return true;
    }

    public bool BuyLantern(LanternDef lantern)
    {
        if (OwnedLanterns.Contains(lantern.Id) || Coins < lantern.Price) return false;
        Coins -= lantern.Price;
        OwnedLanterns.Add(lantern.Id);
        return true;
    }

    public bool EquipLantern(string lanternId)
    {
        if (!OwnedLanterns.Contains(lanternId)) return false;
        EquippedLanternId = lanternId;
        return true;
    }

    public bool BuyBait(BaitDef bait)
    {
        if (Coins < bait.Price) return false;
        Coins -= bait.Price;
        BaitCounts[bait.Id] = BaitCounts.GetValueOrDefault(bait.Id) + bait.Stack;
        return true;
    }

    public bool EquipBait(string? baitId)
    {
        if (baitId is null)
        {
            EquippedBaitId = null;
            return true;
        }
        if (BaitCounts.GetValueOrDefault(baitId) <= 0) return false;
        EquippedBaitId = baitId;
        return true;
    }

    /// <summary>Consumes 1 unit of equipped bait if present; clears EquippedBaitId when depleted.</summary>
    public bool ConsumeEquippedBait()
    {
        if (EquippedBaitId is null) return false;
        int count = BaitCounts.GetValueOrDefault(EquippedBaitId);
        if (count <= 0)
        {
            EquippedBaitId = null;
            return false;
        }
        count--;
        if (count == 0)
        {
            BaitCounts.Remove(EquippedBaitId);
            EquippedBaitId = null;
        }
        else
        {
            BaitCounts[EquippedBaitId] = count;
        }
        return true;
    }

    public SaveData ToSaveData() => new()
    {
        Version = SaveData.CurrentVersion,
        Coins = Coins,
        Level = Level,
        Xp = Xp,
        EquippedRodId = EquippedRodId,
        EquippedBaitId = EquippedBaitId,
        EquippedBobberId = EquippedBobberId,
        EquippedLanternId = EquippedLanternId,
        OwnedRods = [.. OwnedRods],
        OwnedBobbers = [.. OwnedBobbers],
        OwnedLanterns = [.. OwnedLanterns],
        BaitCounts = new Dictionary<string, int>(BaitCounts),
        Inventory = [.. Inventory],
        Bestiary = Bestiary.ToDictionary(
            kv => kv.Key,
            kv => new BestiaryEntryDto(kv.Value.CaughtCount, kv.Value.RecordWeightKg, [.. kv.Value.MutationsFound])),
        RodEnchants = new Dictionary<string, string>(RodEnchants),
        Quests = Quests.ToDictionary(kv => kv.Key, kv => new QuestProgressDto(kv.Value.Current, kv.Value.Claimed)),
        TrackedQuestId = TrackedQuestId,
        TotalSalesCoins = TotalSalesCoins,
    };

    public static PlayerProfile FromSaveData(SaveData data)
    {
        if (data.Version != SaveData.CurrentVersion)
            throw new InvalidDataException($"Unsupported save version {data.Version} (expected {SaveData.CurrentVersion}).");

        var profile = new PlayerProfile(data.EquippedRodId, data.Coins)
        {
            Level = Math.Max(1, data.Level),
            Xp = Math.Max(0, data.Xp),
            EquippedBaitId = data.EquippedBaitId,
            EquippedBobberId = string.IsNullOrEmpty(data.EquippedBobberId) ? GearCatalog.StarterBobberId : data.EquippedBobberId,
            EquippedLanternId = string.IsNullOrEmpty(data.EquippedLanternId) ? GearCatalog.StarterLanternId : data.EquippedLanternId,
            TrackedQuestId = data.TrackedQuestId ?? "q_first_catch",
            TotalSalesCoins = Math.Max(0, data.TotalSalesCoins),
        };
        foreach (var r in data.OwnedRods) profile.OwnedRods.Add(r);
        if (data.OwnedBobbers is not null)
            foreach (var b in data.OwnedBobbers) profile.OwnedBobbers.Add(b);
        if (data.OwnedLanterns is not null)
            foreach (var l in data.OwnedLanterns) profile.OwnedLanterns.Add(l);
        foreach (var (k, v) in data.BaitCounts) profile.BaitCounts[k] = v;
        profile.Inventory.AddRange(data.Inventory);
        foreach (var (k, v) in data.Bestiary)
        {
            profile.Bestiary[k] = new BestiaryEntry
            {
                CaughtCount = v.CaughtCount,
                RecordWeightKg = v.RecordWeightKg,
                MutationsFound = [.. v.MutationsFound],
            };
        }
        if (data.RodEnchants is not null)
            foreach (var (k, v) in data.RodEnchants) profile.RodEnchants[k] = v;
        if (data.Quests is not null)
            foreach (var (k, v) in data.Quests)
                profile.Quests[k] = new QuestProgress { Current = v.Current, Claimed = v.Claimed };
        return profile;
    }

    public string ToJson() => JsonSerializer.Serialize(ToSaveData(), SaveJsonOptions);

    public static PlayerProfile FromJson(string json)
    {
        var dto = JsonSerializer.Deserialize<SaveData>(json, SaveJsonOptions)
            ?? throw new InvalidDataException("Invalid save JSON.");
        return FromSaveData(dto);
    }

    private static readonly JsonSerializerOptions SaveJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };
}

public sealed record BestiaryEntryDto(int CaughtCount, double RecordWeightKg, List<string> MutationsFound);
public sealed record QuestProgressDto(double Current, bool Claimed);

public sealed class SaveData
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;
    public int Coins { get; set; }
    public int Level { get; set; } = 1;
    public int Xp { get; set; }
    public string EquippedRodId { get; set; } = "";
    public string? EquippedBaitId { get; set; }
    public string? EquippedBobberId { get; set; }
    public string? EquippedLanternId { get; set; }
    public List<string> OwnedRods { get; set; } = [];
    public List<string>? OwnedBobbers { get; set; }
    public List<string>? OwnedLanterns { get; set; }
    public Dictionary<string, int> BaitCounts { get; set; } = [];
    public List<CaughtFish> Inventory { get; set; } = [];
    public Dictionary<string, BestiaryEntryDto> Bestiary { get; set; } = [];
    public Dictionary<string, string>? RodEnchants { get; set; }
    public Dictionary<string, QuestProgressDto>? Quests { get; set; }
    public string? TrackedQuestId { get; set; }
    public int TotalSalesCoins { get; set; }
}
