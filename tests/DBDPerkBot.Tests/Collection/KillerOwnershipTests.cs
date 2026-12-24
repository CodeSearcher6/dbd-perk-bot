using DBDPerkBot.Commands;
using DBDPerkBot.Services;
using Xunit;

namespace DBDPerkBot.Tests;

public class KillerOwnershipTests
{
    internal static (TestEnv Env, PerkStore Store, UserSettingsService Users) Setup()
    {
        var env = new TestEnv();
        var store = env.Store();
        using (var conn = env.Db.Open())
        using (var tx = conn.BeginTransaction())
        {
            foreach (var (perk, killer) in new[]
            {
                ("Spirit Fury", "The Spirit"), ("Rancor", "The Spirit"), ("Hex: Haunted Ground", "The Spirit"),
                ("Hex: Ruin", "The Hag"), ("Hex: The Third Seal", "The Hag"), ("Hex: Devour Hope", "The Hag"),
                ("Bitter Murmur", "General"), ("Deerstalker", "General"), ("Distressing", "General"),
            })
                PerkStore.UpsertPerk(conn, tx, perk, "killer", killer, perk);
            tx.Commit();
        }
        store.Reload();
        return (env, store, new UserSettingsService(env.Db));
    }

    [Fact]
    public async Task IHaveAndDontHaveWorkForKillers()
    {
        var (env, store, users) = Setup();
        using var _ = env;
        var loc = new LocaleService();
        var ctx = new FakeCtx();

        await new IHaveCommand(users, store, loc).Execute(ctx, "spirit");
        var u = users.GetSettings(ctx.UserId);
        Assert.Contains("The Spirit", u.OwnedSurvivors);
        Assert.Contains("Rancor", u.OwnedPerks);

        await new IHaveCommand(users, store, loc).Execute(ctx, "hex: ruin");
        Assert.Contains("Hex: Ruin", u.OwnedPerks);

        await new DhtcCommand(users, store, loc).Execute(ctx, "The Spirit");
        Assert.Contains("Rancor", u.MissingPerks);
        Assert.DoesNotContain("Rancor", u.OwnedPerks);
        Assert.Contains("The Spirit", u.MissingSurvivors);
    }

    [Fact]
    public void KillerBuildSkipsMissingAndUsesOwned()
    {
        var (env, store, users) = Setup();
        using var _ = env;
        var u = users.GetSettings(5);
        u.OwnedPerks.Add("Hex: Ruin");
        u.OwnedPerks.Add("Hex: The Third Seal");
        u.MissingPerks.Add("Bitter Murmur");

        var generator = new BuildGenerator(store, new RandomService(), users);
        for (int i = 0; i < 20; i++)
        {
            var build = generator.GenerateKiller(null, 5).Select(p => p.Name).ToList();
            Assert.Equal(4, build.Distinct().Count());
            Assert.DoesNotContain("Bitter Murmur", build);
            // лише позначений перк + загальні
            Assert.All(build, p => Assert.Contains(p, new[] { "Hex: Ruin", "Hex: The Third Seal", "Deerstalker", "Distressing" }));
        }
    }
}
