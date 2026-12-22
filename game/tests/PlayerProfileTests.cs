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
        Assert.Equal("rod_cedar", loaded.EquippedRodId);
        Assert.Equal("bait_worm", loaded.EquippedBaitId);
        Assert.Equal(15, loaded.BaitCounts["bait_worm"]);
        Assert.Single(loaded.Inventory);
        Assert.True(loaded.Inventory[0].Locked);
        Assert.Equal(3.1, loaded.Bestiary["fish_moonscale"].RecordWeightKg);
        Assert.Contains("mut_luminous", loaded.Bestiary["fish_moonscale"].MutationsFound);
    }
}
