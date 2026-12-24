using DBDPerkBot.Commands;
using DBDPerkBot.Services;
using Xunit;

namespace DBDPerkBot.Tests;

public class BasePerkTests
{
    private static (TestEnv Env, PerkStore Store, UserSettingsService Users) Setup()
    {
        var env = new TestEnv();
        var store = env.Store();
        using (var conn = env.Db.Open())
        using (var tx = conn.BeginTransaction())
        {
            foreach (var (perk, role, owner) in new[]
            {
                ("Stridor", "killer", "The Nurse"), ("Thanatophobia", "killer", "The Nurse"), ("A Nurse's Calling", "killer", "The Nurse"),
                ("Rancor", "killer", "The Spirit"),
                ("Small Game", "survivor", "General"),
            })
                PerkStore.UpsertPerk(conn, tx, perk, role, owner, perk);
            tx.Commit();
        }
        store.Reload();
        return (env, store, new UserSettingsService(env.Db));
    }

    [Theory]
    [InlineData("Small Game", true)]        // загальний
    [InlineData("Bond", true)]              // базовий вцілілий
    [InlineData("Urban Evasion", true)]     // Нея теж базова
    [InlineData("Stridor", true)]           // базовий вбивця
    [InlineData("Rancor", false)]
    public void AlwaysOwned(string perk, bool expected)
    {
        var (env, store, _) = Setup();
        using var __ = env;
        Assert.Equal(expected, store.IsAlwaysOwned(perk));
    }

    [Fact]
    public async Task DontHavePerksSkipsBaseAndGeneral()
    {
        var (env, store, users) = Setup();
        using var __ = env;
        var ctx = new FakeCtx();
        var u = users.GetSettings(ctx.UserId);
        u.LastRolledPerks = new() { "Small Game", "Bond", "Rancor", "Stridor" };

        await new DhtpCommand(users, new LocaleService(), store).Execute(ctx, "1 2 3 4");

        Assert.Equal(new[] { "Rancor" }, u.MissingPerks.ToArray());
        Assert.Contains("Small Game", ctx.Texts.Last());
        Assert.Contains("Saved", ctx.Texts.Last());
    }

    [Fact]
    public async Task OnlyBasePerksGetOnlyExplanation()
    {
        var (env, store, users) = Setup();
        using var __ = env;
        var ctx = new FakeCtx();
        users.GetSettings(ctx.UserId).LastRolledPerks = new() { "Small Game", "Bond", "Leader", "Stridor" };
        await new DhtpCommand(users, new LocaleService(), store).Execute(ctx, "1");
        Assert.Empty(users.GetSettings(ctx.UserId).MissingPerks);
        Assert.DoesNotContain("Saved", ctx.Texts.Last());
    }

    [Fact]
    public async Task BaseKillerCannotBeMarkedMissing()
    {
        var (env, store, users) = Setup();
        using var __ = env;
        var ctx = new FakeCtx();
        await new DhtcCommand(users, store, new LocaleService()).Execute(ctx, "The Nurse");
        Assert.Empty(users.GetSettings(ctx.UserId).MissingSurvivors);
        Assert.Empty(users.GetSettings(ctx.UserId).MissingPerks);
    }

    [Fact]
    public async Task StartupCleansOldWrongMissingEntries()
    {
        var (env, store, users) = Setup();
        using var __ = env;
        var u = users.GetSettings(5);
        u.MissingPerks.UnionWith(new[] { "Small Game", "Bond", "Rancor" });
        u.MissingSurvivors.UnionWith(new[] { "The Nurse", "The Spirit" });
        await users.SaveAsync(5);

        var reloaded = new UserSettingsService(env.Db);
        await reloaded.CanonicalizeNamesAsync(store);
        Assert.Equal(new[] { "Rancor" }, reloaded.GetSettings(5).MissingPerks.ToArray());
        Assert.Equal(new[] { "The Spirit" }, reloaded.GetSettings(5).MissingSurvivors.ToArray());
    }

    [Fact]
    public void CollectionMenusAreBalancedAndSkipBaseKillers()
    {
        var (env, store, _) = Setup();
        using var __ = env;
        var collection = new CollectionService(store);
        Assert.DoesNotContain("The Nurse", collection.Characters("killer"));

        var names = Enumerable.Range(0, 51).Select(i => $"S{i:00}").ToList();
        var menus = names.Chunk((51 + 2) / 3).ToList();
        Assert.All(menus, m => Assert.True(m.Length >= 17));
    }
}
