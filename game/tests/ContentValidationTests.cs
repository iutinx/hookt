using Hookt.Core.Content;
using Xunit;

namespace Hookt.Core.Tests;

public class ContentValidationTests
{
    public static string DataDir =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../godot/hookt/data"));

    [Fact]
    public void ProjectDataDirectory_LoadsAndValidatesCleanly()
    {
        Assert.True(Directory.Exists(DataDir), $"Expected data dir at {DataDir}");
        var db = ContentLoader.LoadFromDirectory(DataDir);
        var errors = ContentValidator.Validate(db);

        Assert.Empty(errors);
        Assert.NotEmpty(db.Fish);
        Assert.NotEmpty(db.Rods);
        Assert.NotEmpty(db.Baits);
        Assert.NotEmpty(db.Mutations);
        Assert.NotEmpty(db.Regions);
    }

    [Fact]
    public void Validator_CatchesBrokenRegionFishReference()
    {
        var db = ContentLoader.LoadFromDirectory(DataDir);
        var badRegion = db.Regions["region_starter"] with
        {
            Zones = [new ZoneDef("bad", 0, [new ZoneEntry("fish_does_not_exist", 10)])],
        };
        var badDb = new GameDatabase(
            db.Fish, db.Rods, db.Baits, db.Mutations,
            new Dictionary<string, RegionDef> { [badRegion.Id] = badRegion });

        var errors = ContentValidator.Validate(badDb);
        Assert.Contains(errors, e => e.Contains("fish_does_not_exist"));
    }
}
