using DBDPerkBot.Commands;
using DBDPerkBot.Services;
using DBDPerkBot.Utils;
using Discord;
using Xunit;

namespace DBDPerkBot.Tests;

public class SavedBuildsTests
{
    private static readonly string[] Build1 = { "Kindred", "Bond", "Prove Thyself", "Leader" };
    private static readonly string[] Build2 = { "Dead Hard", "Kindred", "Bond", "Leader" };

    [Fact]
    public void SaveListGetDelete()
    {
        using var env = new TestEnv();
        var saved = new SavedBuildsService(env.Db, env.Store());

        Assert.Equal(SavedBuildsService.SaveResult.Saved, saved.Save(1, Build1));
        Assert.Equal(SavedBuildsService.SaveResult.Saved, saved.Save(1, Build2));
        Assert.Equal(SavedBuildsService.SaveResult.Saved, saved.Save(2, Build1));   // інший гравець

        var list = saved.List(1);
        Assert.Equal(2, list.Count);
        Assert.Equal(Build1, list[0].Perks);
        Assert.Equal("survivor", list[0].Role);

        Assert.True(saved.Delete(1, 1));
        Assert.Equal(Build2, saved.Get(1, 1)!.Perks);   // нумерація зсувається
        Assert.False(saved.Delete(1, 5));
        Assert.Single(saved.List(2));                    // чужі не чіпаємо
    }

    [Fact]
    public void SameBuildInAnyOrderIsNotSavedTwice()
    {
        using var env = new TestEnv();
        var saved = new SavedBuildsService(env.Db, env.Store());
        saved.Save(1, Build1);
        Assert.Equal(SavedBuildsService.SaveResult.AlreadySaved, saved.Save(1, Build1.Reverse().ToList()));
        Assert.Equal(SavedBuildsService.SaveResult.Empty, saved.Save(1, Array.Empty<string>()));
    }

    [Fact]
    public void LimitPerUser()
    {
        using var env = new TestEnv();
        var saved = new SavedBuildsService(env.Db, env.Store());
        for (int i = 0; i < SavedBuildsService.MaxPerUser; i++)
            Assert.Equal(SavedBuildsService.SaveResult.Saved, saved.Save(1, new[] { $"Perk {i}", "Bond", "Leader", "Kindred" }));
        Assert.Equal(SavedBuildsService.SaveResult.LimitReached, saved.Save(1, Build2));
    }

    [Fact]
    public void KillerBuildGetsKillerRole()
    {
        var (env, store, _) = KillerOwnershipTests.Setup();
        using var __ = env;
        var saved = new SavedBuildsService(env.Db, store);
        saved.Save(1, new[] { "Rancor", "Hex: The Third Seal", "Deerstalker", "Distressing" });
        Assert.Equal("killer", saved.List(1)[0].Role);
    }

    [Fact]
    public async Task MyBuildsCommandListShowDelete()
    {
        using var env = new TestEnv();
        var store = env.Store();
        var users = new UserSettingsService(env.Db);
        var saved = new SavedBuildsService(env.Db, store);
        var command = new MyBuildsCommand(saved, store, new ImageComposer(store), users, new LocaleService());
        var ctx = new FakeCtx();

        await command.Execute(ctx, "");
        Assert.Contains("0/20", ctx.Embeds.Last().Title);

        saved.Save(ctx.UserId, Build1);
        await command.Execute(ctx, "list 0");
        Assert.Contains("Kindred, Bond", ctx.Embeds.Last().Description);

        await command.Execute(ctx, "show 1");
        Assert.Single(ctx.Files);
        Assert.Equal(Build1, users.GetSettings(ctx.UserId).LastRolledPerks);   // далі працює /donthave-perks
        var buttons = ctx.Components.Last()!.Components.OfType<ActionRowComponent>().SelectMany(r => r.Components)
            .OfType<ButtonComponent>().ToList();
        Assert.DoesNotContain(buttons, b => b.CustomId.StartsWith("bs:"));      // вже збережений

        await command.Execute(ctx, "show 7");
        await command.Execute(ctx, "delete 1");
        Assert.Empty(saved.List(ctx.UserId));
    }

    [Fact]
    public void BuildButtonsHaveSave()
    {
        var c = BuildButtons.Create(42, "", 4, "ua", new LocaleService());
        var ids = c.Components.OfType<ActionRowComponent>().SelectMany(r => r.Components).OfType<ButtonComponent>().Select(b => b.CustomId);
        Assert.Contains("bs:42", ids);
        Assert.True(c.Components.Count <= 5);
    }
}
