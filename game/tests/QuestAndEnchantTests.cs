using Hookt.Core.Content;
using Hookt.Core.Economy;
using Hookt.Core.Fishing;
using Hookt.Core.Rng;
using Hookt.Core.Stats;
using Xunit;

namespace Hookt.Core.Tests;

public class QuestAndEnchantTests
{
    private readonly GameDatabase _db = ContentLoader.LoadFromDirectory(ContentValidationTests.DataDir);

    [Fact]
    public void QuestsProgressAndClaimRewards()
    {
        var profile = new PlayerProfile("rod_driftwood", startingCoins: 0);
        var ash = _db.Fish["fish_ashgill"];

        for (int i = 0; i < 3; i++)
            profile.AddCatch(new CatchResult(ash, 1.0, null, 15), zoneName: "COVE");

        var firstQuest = QuestCatalog.Find("q_first_catch")!;
        Assert.True(profile.IsQuestReadyToClaim(firstQuest));
        Assert.True(profile.HasAnyClaimableQuest());

        var (claimed, coins, xp, levels) = profile.ClaimQuest("q_first_catch");
        Assert.True(claimed);
        Assert.Equal(firstQuest.RewardCoins, coins);
        Assert.Equal(firstQuest.RewardXp, xp);
        Assert.Equal(1, levels); // 100 XP crosses Lv 1 -> 2
        Assert.Equal(2, profile.Level);
        Assert.Equal(firstQuest.RewardBaitCount, profile.BaitCounts["bait_worm"]);
        Assert.False(profile.IsQuestReadyToClaim(firstQuest));
    }

    [Fact]
    public void EnchantAndAppraiseUpdateProfileAndRoundTrip()
    {
        var rng = new SeededRandom(12345);
        var profile = new PlayerProfile("rod_driftwood", startingCoins: 300);

        var e1 = profile.EnchantRod("rod_driftwood", rng);
        Assert.NotNull(e1);
        Assert.Equal(180, profile.Coins);

        // Re-enchanting rolls a different enchant.
        var e2 = profile.EnchantRod("rod_driftwood", rng);
        Assert.NotNull(e2);
        Assert.NotEqual(e1!.Id, e2!.Id);

        // Appraising updates fish in inventory and charges fee.
        var caught = profile.AddCatch(new CatchResult(_db.Fish["fish_moonscale"], 1.2, null, 40));
        var appraised = profile.AppraiseFish(caught.InstanceId, _db, new StatContext(TimeOfDay.Night, Weather.Clear), rng);
        Assert.NotNull(appraised);
        Assert.Equal(25, profile.Coins); // 300 - 120 - 120 - 35 = 25

        // JSON round-trip preserves enchants and quest states.
        var reloaded = PlayerProfile.FromJson(profile.ToJson());
        Assert.Equal(e2.Id, reloaded.GetRodEnchant("rod_driftwood")?.Id);
        Assert.Equal(profile.GetQuestProgress("q_first_catch").Current, reloaded.GetQuestProgress("q_first_catch").Current);
    }
}
