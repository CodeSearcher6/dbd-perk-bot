using DBDPerkBot.Services;
using Xunit;

namespace DBDPerkBot.Tests;

public class CollectionTests
{
    [Fact]
    public void MenusSkipBaseSurvivorsAndFitDiscordLimits()
    {
        using var env = new TestEnv();
        var collection = new CollectionService(env.Store());

        var menus = collection.Menus("survivor");
        var all = menus.SelectMany(m => m).ToList();

        Assert.DoesNotContain("Meg Thomas", all);
        Assert.All(menus, m => Assert.InRange(m.Count, 1, CollectionService.MenuSize));
        Assert.True(menus.Count <= 5);
        Assert.Equal(all.Count, all.Distinct().Count());
    }

    [Fact]
    public void ApplyMenuMarksTickedOwnedAndRestMissing()
    {
        var (env, store, users) = KillerOwnershipTests.Setup();
        using var _ = env;
        var collection = new CollectionService(store);
        var u = users.GetSettings(3);

        var menu = collection.Menus("killer")[0];
        Assert.Equal(new[] { "The Hag", "The Spirit" }, menu);

        var (owned, total) = collection.ApplyMenu(u, "killer", 0, new[] { "The Spirit" });

        Assert.Equal((1, 2), (owned, total));
        Assert.Contains("The Spirit", u.OwnedSurvivors);
        Assert.Contains("Rancor", u.OwnedPerks);
        Assert.Contains("The Hag", u.MissingSurvivors);
        Assert.Contains("Hex: The Third Seal", u.MissingPerks);
        Assert.DoesNotContain("Deerstalker", u.MissingPerks);   // загальні перки не чіпаємо

        // передумав: відмітив обох
        collection.ApplyMenu(u, "killer", 0, new[] { "The Spirit", "The Hag" });
        Assert.Contains("The Hag", u.OwnedSurvivors);
        Assert.DoesNotContain("Hex: The Third Seal", u.MissingPerks);
    }

    [Fact]
    public void WrongMenuIndexChangesNothing()
    {
        using var env = new TestEnv();
        var collection = new CollectionService(env.Store());
        var u = new UserSettings();
        Assert.Equal((0, 0), collection.ApplyMenu(u, "survivor", 99, new[] { "Nea Karlsson" }));
        Assert.Empty(u.OwnedSurvivors);
    }
}
