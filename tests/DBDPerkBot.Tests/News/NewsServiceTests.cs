using DBDPerkBot.Commands;
using DBDPerkBot.Services;
using Xunit;

namespace DBDPerkBot.Tests;

public class NewsServiceTests
{
    private static readonly (string, string, long, string) Old = ("1", "Old Event", 1_700_000_000, "[b]Old[/b] event");
    private static readonly (string, string, long, string) Patch = ("2", "Live Balance Update | December 17", 1_800_000_000,
        "[img src=\"https://cdn/x.png\"][/img] Changes to [b]perks[/b]");

    [Fact]
    public async Task ParsesNewestFirstWithCleanSummary()
    {
        using var env = new TestEnv();
        var news = new NewsService(env.Db, new FakeSteam(() => FakeSteam.Json(Old, Patch)));

        var items = await news.GetLatestAsync(5);

        Assert.Equal(new[] { "2", "1" }, items.Select(i => i.Id));
        var patch = items[0];
        Assert.Equal("patch", patch.Kind);
        Assert.Equal("https://cdn/x.png", patch.ImageUrl);
        Assert.Equal("https://store.steampowered.com/news/app/381210/view/2", patch.Url);
        Assert.DoesNotContain("[", patch.Summary);
        Assert.Contains("perks", patch.Summary);
    }

    [Fact]
    public async Task CachesForAWhile()
    {
        using var env = new TestEnv();
        var steam = new FakeSteam(() => FakeSteam.Json(Old));
        var news = new NewsService(env.Db, steam);

        await news.GetLatestAsync(1);
        await news.GetLatestAsync(1);

        Assert.Equal(1, steam.Calls);
    }

    [Fact]
    public async Task AutoPostSkipsOldNewsThenPostsOnlyNew()
    {
        using var env = new TestEnv();

        // перший запуск: лише запам'ятовує, нічого не постить
        var first = new NewsService(env.Db, new FakeSteam(() => FakeSteam.Json(Old)));
        Assert.Empty(await first.TakeUnpublishedAsync());

        // вийшла нова новина — постимо тільки її
        var second = new NewsService(env.Db, new FakeSteam(() => FakeSteam.Json(Old, Patch)));
        Assert.Equal(new[] { "2" }, (await second.TakeUnpublishedAsync()).Select(i => i.Id));

        // нічого нового — нічого не постимо
        var third = new NewsService(env.Db, new FakeSteam(() => FakeSteam.Json(Old, Patch)));
        Assert.Empty(await third.TakeUnpublishedAsync());
    }

    [Fact]
    public async Task CommandShowsListAndClampsCount()
    {
        using var env = new TestEnv();
        var items = Enumerable.Range(1, 15).Select(i => (i.ToString(), $"News {i}", 1_700_000_000L + i, "text")).ToArray();
        var news = new NewsService(env.Db, new FakeSteam(() => FakeSteam.Json(items)));
        var command = new NewsCommand(news, new UserSettingsService(env.Db), new LocaleService());
        var ctx = new FakeCtx();

        await command.Execute(ctx, "50");

        var embed = Assert.Single(ctx.Embeds);
        Assert.Equal(10, embed.Fields.Length);          // не більше 10
        Assert.Contains("News 15", embed.Fields[0].Name); // найновіша перша
    }

    [Fact]
    public async Task CommandSaysUnavailableWhenSteamIsDown()
    {
        using var env = new TestEnv();
        var news = new NewsService(env.Db, new FakeSteam(() => throw new HttpRequestException("down")));
        var command = new NewsCommand(news, new UserSettingsService(env.Db), new LocaleService());
        var ctx = new FakeCtx();

        await command.Execute(ctx, "");

        Assert.Empty(ctx.Embeds);
        Assert.False(string.IsNullOrWhiteSpace(Assert.Single(ctx.Texts)));
    }
}
