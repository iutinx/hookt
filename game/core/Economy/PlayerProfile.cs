using System.Text.Json;
using Hookt.Core.Content;
using Hookt.Core.Fishing;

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
    public string EquippedRodId { get; private set; }
    public string? EquippedBaitId { get; private set; }
    public HashSet<string> OwnedRods { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> BaitCounts { get; } = new(StringComparer.Ordinal);
    public List<CaughtFish> Inventory { get; } = [];
    public Dictionary<string, BestiaryEntry> Bestiary { get; } = new(StringComparer.Ordinal);

    public PlayerProfile(string starterRodId, int startingCoins = 0)
    {
        EquippedRodId = starterRodId;
        OwnedRods.Add(starterRodId);
        Coins = startingCoins;
    }

    public CaughtFish AddCatch(CatchResult result)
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

        return item;
    }

    public int SellFish(Guid instanceId)
    {
        int idx = Inventory.FindIndex(f => f.InstanceId == instanceId);
        if (idx < 0 || Inventory[idx].Locked) return 0;
        int val = Inventory[idx].Value;
        Inventory.RemoveAt(idx);
        Coins += val;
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
        return total;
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
        EquippedRodId = EquippedRodId,
        EquippedBaitId = EquippedBaitId,
        OwnedRods = [.. OwnedRods],
        BaitCounts = new Dictionary<string, int>(BaitCounts),
        Inventory = [.. Inventory],
        Bestiary = Bestiary.ToDictionary(
            kv => kv.Key,
            kv => new BestiaryEntryDto(kv.Value.CaughtCount, kv.Value.RecordWeightKg, [.. kv.Value.MutationsFound])),
    };

    public static PlayerProfile FromSaveData(SaveData data)
    {
        if (data.Version != SaveData.CurrentVersion)
            throw new InvalidDataException($"Unsupported save version {data.Version} (expected {SaveData.CurrentVersion}).");

        var profile = new PlayerProfile(data.EquippedRodId, data.Coins)
        {
            EquippedBaitId = data.EquippedBaitId,
        };
        foreach (var r in data.OwnedRods) profile.OwnedRods.Add(r);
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

public sealed class SaveData
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;
    public int Coins { get; set; }
    public string EquippedRodId { get; set; } = "";
    public string? EquippedBaitId { get; set; }
    public List<string> OwnedRods { get; set; } = [];
    public Dictionary<string, int> BaitCounts { get; set; } = [];
    public List<CaughtFish> Inventory { get; set; } = [];
    public Dictionary<string, BestiaryEntryDto> Bestiary { get; set; } = [];
}
