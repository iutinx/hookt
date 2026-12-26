using Hookt.Core.Economy;
using Xunit;

namespace Hookt.Core.Tests;

public class GearAndEventTests
{
    [Fact]
    public void BuyEquipBobbersAndLanterns_PersistsAcrossSave()
    {
        var profile = new PlayerProfile("rod_driftwood", startingCoins: 500);
        Assert.Equal(GearCatalog.StarterBobberId, profile.EquippedBobberId);
        Assert.Equal(GearCatalog.StarterLanternId, profile.EquippedLanternId);

        var seaGlass = GearCatalog.FindBobber("bobber_sea_glass");
        var tallow = GearCatalog.FindLantern("lantern_tallow");

        Assert.True(profile.BuyBobber(seaGlass));
        Assert.False(profile.BuyBobber(seaGlass)); // already owned
        Assert.True(profile.EquipBobber(seaGlass.Id));

        Assert.True(profile.BuyLantern(tallow));
        Assert.True(profile.EquipLantern(tallow.Id));
        Assert.Equal(500 - seaGlass.Price - tallow.Price, profile.Coins);

        var reloaded = PlayerProfile.FromJson(profile.ToJson());
        Assert.Equal("bobber_sea_glass", reloaded.EquippedBobberId);
        Assert.Equal("lantern_tallow", reloaded.EquippedLanternId);
        Assert.Contains("bobber_sea_glass", reloaded.OwnedBobbers);
        Assert.Contains("lantern_tallow", reloaded.OwnedLanterns);
    }

    [Fact]
    public void WorldEventCatalog_ContainsAuroraAndValidModifiers()
    {
        var aurora = WorldEventCatalog.Find("evt_aurora");
        Assert.NotNull(aurora);
        Assert.True(aurora!.BonusMutationChance > 0.1);
        Assert.NotEmpty(aurora.Modifiers);
    }
}
