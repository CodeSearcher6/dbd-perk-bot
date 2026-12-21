using DBDPerkBot.Commands;
using DBDPerkBot.Services;
using DBDPerkBot.Utils;
using Discord;
using Discord.Interactions;
using Discord.WebSocket;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DBDPerkBot.Tests;

/// <summary>Пачка UX 1: кнопки під білдом, меню колекції, мова з Discord.</summary>
public class BuildButtonsTests
{
    [Theory]
    [InlineData("")]
    [InlineData("killer The Spirit")]
    [InlineData("killer The Ghost Face")]
    public void ArgsRoundTrip(string args)
    {
        var encoded = BuildButtons.EncodeArgs(args);
        Assert.DoesNotContain(" ", encoded);
        Assert.Equal(args, BuildButtons.DecodeArgs(encoded));
    }

    [Fact]
    public void ButtonsForBuild()
    {
        var c = BuildButtons.Create(123456789012345678, "killer The Spirit", 4, "ua", new LocaleService());
        var buttons = c.Components.OfType<ActionRowComponent>().SelectMany(r => r.Components).OfType<ButtonComponent>().ToList();

        Assert.Equal(6, buttons.Count);
        Assert.Equal("ba:123456789012345678:killer_The_Spirit", buttons[0].CustomId);
        Assert.Equal("bm:123456789012345678:4", buttons[4].CustomId);
        Assert.Equal("bs:123456789012345678", buttons[5].CustomId);   // окремим рядком
        Assert.All(buttons, b => Assert.True(b.CustomId.Length <= 100));
        Assert.Equal("🔄 Ще раз", buttons[0].Label);
    }

    [Fact]
    public void BestHasOnlyMissingButtons()
    {
        var c = BuildButtons.Create(1, null, 4, "en", new LocaleService());
        Assert.All(c.Components.OfType<ActionRowComponent>().SelectMany(r => r.Components).OfType<ButtonComponent>(), b => Assert.Matches("^(bm|bs):", b.CustomId));
    }

    [Fact]
    public async Task KillerBuildReplyHasButtonsForItsOwner()
    {
        var (env, store, users) = KillerOwnershipTests.Setup();
        using var _ = env;
        var ctx = new FakeCtx();
        var generator = new BuildGenerator(store, new RandomService(), users);

        await new DpsmCommand(generator, new ImageComposer(store), users, new LocaleService(), store).Execute(ctx, "killer The Spirit");

        var ids = ctx.Components.Single()!.Components.OfType<ActionRowComponent>().SelectMany(r => r.Components).OfType<ButtonComponent>().Select(b => b.CustomId).ToList();
        Assert.Contains($"ba:{ctx.UserId}:killer_The_Spirit", ids);
        Assert.Contains($"bm:{ctx.UserId}:1", ids);
    }

    [Fact]
    public async Task ButtonAndMenuHandlersAreRegistered()
    {
        using var env = new TestEnv();
        var services = new ServiceCollection()
            .AddSingleton(env.Config).AddSingleton(env.Db)
            .AddSingleton<PerkStore>().AddSingleton<UserSettingsService>().AddSingleton<LocaleService>()
            .AddSingleton<CollectionService>().AddSingleton<RandomService>().AddSingleton<BuildGenerator>()
            .AddSingleton<ImageComposer>().AddSingleton<DpsmCommand>().AddSingleton<DhtpCommand>()
            .AddSingleton<SavedBuildsService>().AddSingleton<CooldownService>()
            .BuildServiceProvider();
        using var client = new DiscordSocketClient();
        var interactions = new InteractionService(client.Rest);
        await interactions.AddModuleAsync<DBDPerkBot.Interactions.BuildButtonsModule>(services);
        await interactions.AddModuleAsync<DBDPerkBot.Interactions.CollectionModule>(services);

        var names = interactions.ComponentCommands.Select(c => c.Name).ToList();
        Assert.Contains("ba:*:*", names);
        Assert.Contains("bm:*:*", names);
        Assert.Contains("bs:*", names);
        Assert.Contains("col:*:*", names);
        Assert.Contains("collection", interactions.SlashCommands.Select(c => c.Name));
    }
}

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

public class AutoLanguageTests
{
    [Theory]
    [InlineData("uk", "ua")]
    [InlineData("fr", "fr")]
    [InlineData("en-US", "en")]
    [InlineData("de", "en")]
    public void NewUserGetsDiscordLanguage(string locale, string expected)
    {
        using var env = new TestEnv();
        var users = new UserSettingsService(env.Db);
        Assert.True(users.TryInitLanguageFromLocale(1, locale));
        Assert.Equal(expected, users.GetLang(1));
    }

    [Fact]
    public void ExistingChoiceIsKept()
    {
        using var env = new TestEnv();
        var users = new UserSettingsService(env.Db);
        users.SetLang(1, "fr");

        Assert.False(users.TryInitLanguageFromLocale(1, "uk"));
        Assert.Equal("fr", users.GetLang(1));
    }

    [Fact]
    public async Task SurvivesRestart()
    {
        using var env = new TestEnv();
        var users = new UserSettingsService(env.Db);
        users.TryInitLanguageFromLocale(1, "uk");
        await users.SaveAsync(1);
        Assert.Equal("ua", new UserSettingsService(env.Db).GetLang(1));
    }
}
