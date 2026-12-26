using Hookt.Core.Content;
using Hookt.Core.Economy;
using Hookt.Core.Fishing;
using Xunit;

namespace Hookt.Core.Tests;

public class PlayerProfileTests
{
    private readonly GameDatabase _db = ContentLoader.LoadFromDirectory(ContentValidationTests.DataDir);

    [Fact]
    public void CatchUpdatesInventoryAndBestiary()
    {
        var profile = new PlayerProfile("rod_driftwood");
        var fish = _db.Fish["fish_ashgill"];
        var mut = _db.Mutations["mut_mossy"];

        profile.AddCatch(new CatchResult(fish, 1.0, null, 12));
        profile.AddCatch(new CatchResult(fish, 1.8, mut, 24));

        Assert.Equal(2, profile.Inventory.Count);
        var entry = profile.Bestiary[fish.Id];
        Assert.Equal(2, entry.CaughtCount);
        Assert.Equal(1.8, entry.RecordWeightKg);
        Assert.Contains(mut.Id, entry.MutationsFound);
    }

    [Fact]
    public void LockedFishSurvivesSellAllUnlocked()
    {
        var profile = new PlayerProfile("rod_driftwood");
        var fish = _db.Fish["fish_ashgill"];

        var a = profile.AddCatch(new CatchResult(fish, 1.0, null, 10));
        var b = profile.AddCatch(new CatchResult(fish, 1.5, null, 25));
        profile.ToggleLock(b.InstanceId);

        int earned = profile.SellAllUnlocked();
        Assert.Equal(10, earned);
        Assert.Equal(10, profile.Coins);
        Assert.Single(profile.Inventory);
        Assert.Equal(b.InstanceId, profile.Inventory[0].InstanceId);
    }

    [Fact]
    public void BuyEquipRodsAndConsumeBait()
    {
        var profile = new PlayerProfile("rod_driftwood", startingCoins: 200);
        var cedar = _db.Rods["rod_cedar"]; // 180
        var worm = _db.Baits["bait_worm"]; // 15 for stack 15

        Assert.True(profile.BuyRod(cedar));
        Assert.False(profile.BuyRod(cedar)); // already owned
        Assert.True(profile.EquipRod(cedar.Id));
        Assert.Equal(cedar.Id, profile.EquippedRodId);
        Assert.Equal(20, profile.Coins);

        Assert.True(profile.BuyBait(worm));
        Assert.True(profile.EquipBait(worm.Id));
        for (int i = 0; i < worm.Stack; i++)
            Assert.True(profile.ConsumeEquippedBait());

        Assert.Null(profile.EquippedBaitId);
        Assert.False(profile.ConsumeEquippedBait());
    }

    [Fact]
    public void SaveJson_RoundTripsFullProfile()
    {
        var profile = new PlayerProfile("rod_driftwood", startingCoins: 500);
        profile.BuyRod(_db.Rods["rod_cedar"]);
        profile.EquipRod("rod_cedar");
        profile.BuyBait(_db.Baits["bait_worm"]);
        profile.EquipBait("bait_worm");
        var c = profile.AddCatch(new CatchResult(_db.Fish["fish_moonscale"], 3.1, _db.Mutations["mut_luminous"], 95));
        profile.ToggleLock(c.InstanceId);

        string json = profile.ToJson();
        var loaded = PlayerProfile.FromJson(json);

        Assert.Equal(profile.Coins, loaded.Coins);
        Assert.Equal(profile.Level, loaded.Level);
        Assert.Equal(profile.Xp, loaded.Xp);
        Assert.Equal("rod_cedar", loaded.EquippedRodId);
        Assert.Equal("bait_worm", loaded.EquippedBaitId);
        Assert.Equal(15, loaded.BaitCounts["bait_worm"]);
        Assert.Single(loaded.Inventory);
        Assert.True(loaded.Inventory[0].Locked);
        Assert.Equal(3.1, loaded.Bestiary["fish_moonscale"].RecordWeightKg);
        Assert.Contains("mut_luminous", loaded.Bestiary["fish_moonscale"].MutationsFound);
    }

    [Fact]
    public void XpAndLevelUp_HandlesMultiLevelAndLegacySaves()
    {
        var profile = new PlayerProfile("rod_driftwood");
        Assert.Equal(1, profile.Level);
        Assert.Equal(0, profile.Xp);
        Assert.Equal(100, profile.XpToNextLevel);

        // Award enough XP to cross Lv 1 -> 2 (100) and Lv 2 -> 3 (150) with 35 left over.
        var (xpGained, levelsGained) = profile.AddXp(285);
        Assert.Equal(285, xpGained);
        Assert.Equal(2, levelsGained);
        Assert.Equal(3, profile.Level);
        Assert.Equal(35, profile.Xp);

        // Verify rare/mutated fish awards more XP than common fish.
        int commonXp = PlayerProfile.CalculateCatchXp(new CatchResult(_db.Fish["fish_ashgill"], 0.8, null, 10));
        int rareMutXp = PlayerProfile.CalculateCatchXp(new CatchResult(_db.Fish["fish_moonscale"], 3.0, _db.Mutations["mut_luminous"], 90));
        Assert.True(rareMutXp > commonXp * 2);

        // Verify round-trip preserves Level & Xp.
        var reloaded = PlayerProfile.FromJson(profile.ToJson());
        Assert.Equal(3, reloaded.Level);
        Assert.Equal(35, reloaded.Xp);

        // Legacy JSON missing Level/Xp defaults safely to Level 1, Xp 0.
        var legacy = PlayerProfile.FromJson("{\"Version\":1,\"Coins\":42,\"EquippedRodId\":\"rod_driftwood\"}");
        Assert.Equal(1, legacy.Level);
        Assert.Equal(0, legacy.Xp);
    }
}
