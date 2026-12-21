using DBDPerkBot.Commands;
using DBDPerkBot.Services;
using Xunit;

namespace DBDPerkBot.Tests;

/// <summary>Вбивці в /ihave, /donthave-survivor, /survivor-perks, /build role:Killer і /best role:Killer.</summary>
public class KillerCommandTests
{
    [Fact]
    public async Task IHaveKillerPerkByName()
    {
        var (env, store, users) = KillerOwnershipTests.Setup();
        using var _ = env;
        var ctx = new FakeCtx();

        await new IHaveCommand(users, store, new LocaleService()).Execute(ctx, "Hex: Devour Hope");

        var u = users.GetSettings(ctx.UserId);
        Assert.Equal(new[] { "Hex: Devour Hope" }, u.OwnedPerks);
        Assert.Empty(u.OwnedSurvivors);   // перк, а не персонаж
    }

    [Fact]
    public async Task IHaveAfterDontHaveRestoresKiller()
    {
        var (env, store, users) = KillerOwnershipTests.Setup();
        using var _ = env;
        var ctx = new FakeCtx();
        var loc = new LocaleService();

        await new DhtcCommand(users, store, loc).Execute(ctx, "hag");
        await new IHaveCommand(users, store, loc).Execute(ctx, "hag");

        var u = users.GetSettings(ctx.UserId);
        Assert.Contains("The Hag", u.OwnedSurvivors);
        Assert.DoesNotContain("The Hag", u.MissingSurvivors);
        Assert.Contains("Hex: The Third Seal", u.OwnedPerks);
        Assert.DoesNotContain("Hex: The Third Seal", u.MissingPerks);
    }

    [Fact]
    public async Task KillerChangesSurviveRestart()
    {
        var (env, store, users) = KillerOwnershipTests.Setup();
        using var _ = env;
        var ctx = new FakeCtx();
        await new IHaveCommand(users, store, new LocaleService()).Execute(ctx, "The Spirit");

        var reloaded = new UserSettingsService(env.Db).GetSettings(ctx.UserId);
        Assert.Contains("The Spirit", reloaded.OwnedSurvivors);
        Assert.Contains("Spirit Fury", reloaded.OwnedPerks);
    }

    [Fact]
    public async Task DontHaveUnknownCharacter()
    {
        var (env, store, users) = KillerOwnershipTests.Setup();
        using var _ = env;
        var ctx = new FakeCtx();

        await new DhtcCommand(users, store, new LocaleService()).Execute(ctx, "Nobody Here");

        Assert.Single(ctx.Texts);
        Assert.Empty(users.GetSettings(ctx.UserId).MissingPerks);
    }

    [Fact]
    public async Task SurvivorPerksShowsKiller()
    {
        var (env, store, users) = KillerOwnershipTests.Setup();
        using var _ = env;
        var ctx = new FakeCtx();

        await new CharacterPerksCommand(store, new ImageComposer(store), users, new LocaleService()).Execute(ctx, "spirit");

        Assert.Single(ctx.Files);
        Assert.Contains("Rancor", string.Join(" ", ctx.Texts));
    }

    [Fact]
    public void KillerBuildFallsBackWhenTooFewOwned()
    {
        var (env, store, users) = KillerOwnershipTests.Setup();
        using var _ = env;
        var u = users.GetSettings(5);
        u.OwnedPerks.Add("Hex: Ruin");      // лише 1 свій + 3 загальні... мінус 2 відсутні = мало
        u.MissingPerks.Add("Deerstalker");
        u.MissingPerks.Add("Distressing");

        var generator = new BuildGenerator(store, new RandomService(), users);
        var build = generator.GenerateKiller(null, 5).Select(p => p.Name).ToList();

        Assert.Equal(4, build.Distinct().Count());       // все одно повний білд
        Assert.DoesNotContain("Deerstalker", build);
        Assert.DoesNotContain("Distressing", build);
    }

    [Fact]
    public void KillerBuildIncludesChosenKillersOwnPerk()
    {
        var (env, store, users) = KillerOwnershipTests.Setup();
        using var _ = env;
        var generator = new BuildGenerator(store, new RandomService(), users);

        for (int i = 0; i < 20; i++)
        {
            var build = generator.GenerateKiller("The Spirit", 9).Select(p => p.Name).ToList();
            Assert.Contains(build, p => p is "Spirit Fury" or "Rancor" or "Hex: Haunted Ground");
        }
    }

    [Fact]
    public async Task KillerBuildCommandRemembersPerksForDontHavePerks()
    {
        var (env, store, users) = KillerOwnershipTests.Setup();
        using var _ = env;
        var ctx = new FakeCtx();
        var loc = new LocaleService();
        var generator = new BuildGenerator(store, new RandomService(), users);

        await new DpsmCommand(generator, new ImageComposer(store), users, loc, store).Execute(ctx, "killer The Hag");

        Assert.Single(ctx.Files);
        var rolled = users.GetSettings(ctx.UserId).LastRolledPerks;
        Assert.Equal(4, rolled.Count);

        // /donthave-perks 1 позначає перший перк з цього білда
        await new DhtpCommand(users, loc, store).Execute(ctx, "1");
        Assert.Contains(rolled[0], users.GetSettings(ctx.UserId).MissingPerks);
    }

    [Fact]
    public async Task UnknownKillerBuild()
    {
        var (env, store, users) = KillerOwnershipTests.Setup();
        using var _ = env;
        var ctx = new FakeCtx();
        var generator = new BuildGenerator(store, new RandomService(), users);

        await new DpsmCommand(generator, new ImageComposer(store), users, new LocaleService(), store).Execute(ctx, "killer Nobody");

        Assert.Empty(ctx.Files);
        Assert.Single(ctx.Texts);
    }

    [Fact]
    public async Task BestKillerUsesOwnedKillerPerks()
    {
        var (env, store, users) = KillerOwnershipTests.Setup();
        using var _ = env;
        var ctx = new FakeCtx();
        var u = users.GetSettings(ctx.UserId);
        foreach (var p in new[] { "Hex: Ruin", "Hex: The Third Seal" })
            u.OwnedPerks.Add(p);
        u.MissingPerks.Add("Bitter Murmur");

        await new BestBuildCommand(store, new ImageComposer(store), users, new LocaleService()).Execute(ctx, "killer");

        Assert.Single(ctx.Files);
        var build = users.GetSettings(ctx.UserId).LastRolledPerks;
        Assert.Equal(4, build.Count);
        Assert.DoesNotContain("Bitter Murmur", build);
        Assert.All(build, p => Assert.Contains(p, new[] { "Hex: Ruin", "Hex: The Third Seal", "Deerstalker", "Distressing" }));
    }
}
