using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hookt.Core.Content;

public static class ContentLoader
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    public static GameDatabase LoadFromJson(
        string fishJson,
        string rodsJson,
        string baitsJson,
        string mutationsJson,
        string regionsJson)
    {
        var fish = DeserializeList<FishDef>(fishJson, "fish");
        var rods = DeserializeList<RodDef>(rodsJson, "rods");
        var baits = DeserializeList<BaitDef>(baitsJson, "baits");
        var mutations = DeserializeList<MutationDef>(mutationsJson, "mutations");
        var regions = DeserializeList<RegionDef>(regionsJson, "regions");

        return new GameDatabase(
            IndexById(fish, f => f.Id, "fish"),
            IndexById(rods, r => r.Id, "rods"),
            IndexById(baits, b => b.Id, "baits"),
            IndexById(mutations, m => m.Id, "mutations"),
            IndexById(regions, r => r.Id, "regions"));
    }

    public static GameDatabase LoadFromDirectory(string dir) => LoadFromJson(
        File.ReadAllText(Path.Combine(dir, "fish.json")),
        File.ReadAllText(Path.Combine(dir, "rods.json")),
        File.ReadAllText(Path.Combine(dir, "baits.json")),
        File.ReadAllText(Path.Combine(dir, "mutations.json")),
        File.ReadAllText(Path.Combine(dir, "regions.json")));

    private static List<T> DeserializeList<T>(string json, string kind) =>
        JsonSerializer.Deserialize<List<T>>(json, JsonOptions)
        ?? throw new InvalidDataException($"Failed to parse {kind} JSON.");

    private static Dictionary<string, T> IndexById<T>(IEnumerable<T> items, Func<T, string> getId, string kind)
    {
        var dict = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            string id = getId(item);
            if (string.IsNullOrWhiteSpace(id))
                throw new InvalidDataException($"Empty id in {kind}.");
            if (!dict.TryAdd(id, item))
                throw new InvalidDataException($"Duplicate id '{id}' in {kind}.");
        }
        return dict;
    }
}

public static class ContentValidator
{
    public static List<string> Validate(GameDatabase db)
    {
        var errors = new List<string>();

        foreach (var f in db.Fish.Values)
        {
            if (string.IsNullOrWhiteSpace(f.Name)) errors.Add($"Fish '{f.Id}' has empty name.");
            if (f.BaseValue <= 0) errors.Add($"Fish '{f.Id}' BaseValue must be > 0.");
            if (f.WeightKg.Min <= 0 || f.WeightKg.Max < f.WeightKg.Min)
                errors.Add($"Fish '{f.Id}' has invalid WeightKg range.");
            if (f.Behavior.Speed <= 0) errors.Add($"Fish '{f.Id}' Behavior.Speed must be > 0.");
        }

        foreach (var r in db.Rods.Values)
        {
            if (string.IsNullOrWhiteSpace(r.Name)) errors.Add($"Rod '{r.Id}' has empty name.");
            if (r.Price < 0) errors.Add($"Rod '{r.Id}' Price must be >= 0.");
            if (r.EnchantSlots < 0) errors.Add($"Rod '{r.Id}' EnchantSlots must be >= 0.");
        }

        foreach (var b in db.Baits.Values)
        {
            if (string.IsNullOrWhiteSpace(b.Name)) errors.Add($"Bait '{b.Id}' has empty name.");
            if (b.Price < 0) errors.Add($"Bait '{b.Id}' Price must be >= 0.");
            if (b.Stack <= 0) errors.Add($"Bait '{b.Id}' Stack must be > 0.");
        }

        foreach (var m in db.Mutations.Values)
        {
            if (m.Weight <= 0) errors.Add($"Mutation '{m.Id}' Weight must be > 0.");
            if (m.ValueMultiplier <= 0) errors.Add($"Mutation '{m.Id}' ValueMultiplier must be > 0.");
        }

        foreach (var reg in db.Regions.Values)
        {
            if (reg.Zones.Length == 0) errors.Add($"Region '{reg.Id}' has no zones.");
            foreach (var z in reg.Zones)
            {
                if (z.Entries.Length == 0) errors.Add($"Region '{reg.Id}' zone '{z.Id}' has no entries.");
                foreach (var e in z.Entries)
                {
                    if (!db.Fish.ContainsKey(e.Fish))
                        errors.Add($"Region '{reg.Id}' zone '{z.Id}' references unknown fish '{e.Fish}'.");
                    if (e.Weight <= 0)
                        errors.Add($"Region '{reg.Id}' zone '{z.Id}' fish '{e.Fish}' weight must be > 0.");
                }
            }
            if (reg.RarityWeights.Values.All(w => w <= 0))
                errors.Add($"Region '{reg.Id}' has no positive rarity weights.");
        }

        return errors;
    }
}
