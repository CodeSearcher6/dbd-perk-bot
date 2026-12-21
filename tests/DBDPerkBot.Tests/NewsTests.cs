using Microsoft.Extensions.Configuration;
using System.Net;
using System.Text;
using System.Text.Json;
using DBDPerkBot.Commands;
using DBDPerkBot.Services;
using Discord;
using Xunit;

namespace DBDPerkBot.Tests;

/// <summary>Підставляє відповідь Steam News API замість справжнього запиту.</summary>
internal sealed class FakeSteam : HttpMessageHandler
{
    private readonly Func<string> _body;
    public int Calls { get; private set; }
    public FakeSteam(Func<string> body) => _body = body;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Calls++;
        Assert.Contains("appid=381210", request.RequestUri!.Query);
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(_body(), Encoding.UTF8, "application/json"),
        });
    }

    public static string Json(params (string Gid, string Title, long Date, string Contents)[] items)
        => JsonSerializer.Serialize(new
        {
            appnews = new
            {
                appid = 381210,
                newsitems = items.Select(i => new { gid = i.Gid, title = i.Title, date = i.Date, contents = i.Contents, tags = new[] { "patchnotes" } }),
            },
        });
}

internal sealed class FakeCtx : IBotContext
{
    public List<string?> Texts { get; } = new();
    public List<Embed> Embeds { get; } = new();
    public ulong UserId => 7;
    public string UserName => "tester";
    public string AvatarUrl => "";

    public Task ReplyAsync(string? text = null, Embed? embed = null)
    {
        Texts.Add(text);
        if (embed != null) Embeds.Add(embed);
        return Task.CompletedTask;
    }

    public List<string> Files { get; } = new();

    public List<MessageComponent?> Components { get; } = new();

    public Task ReplyFileAsync(Stream stream, string fileName, string? text = null, Embed? embed = null,
        MessageComponent? components = null)
    {
        Assert.True(stream.Length > 0);
        Files.Add(fileName);
        Components.Add(components);
        return ReplyAsync(text, embed);
    }
    public Task ReplyFileAsync(string filePath, string? text = null) => ReplyAsync(text);
}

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

public class DefaultSettingsTests
{
    [Fact]
    public void NewsIsFreeAndGuideIsPro()
    {
        // справжній appsettings.json з репозиторію
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "DBDPerkBot.csproj")))
            dir = dir.Parent;
        Assert.NotNull(dir);

        var config = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(dir!.FullName, "appsettings.json"))
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Discord:Token"] = "t" })
            .Build();
        var bot = new BotConfig(config);

        Assert.True(bot.FeatureOn("news"));
        Assert.False(bot.FeatureOn("guide"));
    }
}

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
                ("A Nurse's Calling", "The Nurse"), ("Stridor", "The Nurse"), ("Thanatophobia", "The Nurse"),
                ("Brutal Strength", "The Trapper"), ("Agitation", "The Trapper"), ("Unnerving Presence", "The Trapper"),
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

        await new IHaveCommand(users, store, loc).Execute(ctx, "nurse");
        var u = users.GetSettings(ctx.UserId);
        Assert.Contains("The Nurse", u.OwnedSurvivors);
        Assert.Contains("Stridor", u.OwnedPerks);

        await new IHaveCommand(users, store, loc).Execute(ctx, "brutal strength");
        Assert.Contains("Brutal Strength", u.OwnedPerks);

        await new DhtcCommand(users, store, loc).Execute(ctx, "The Nurse");
        Assert.Contains("Stridor", u.MissingPerks);
        Assert.DoesNotContain("Stridor", u.OwnedPerks);
        Assert.Contains("The Nurse", u.MissingSurvivors);
    }

    [Fact]
    public void KillerBuildSkipsMissingAndUsesOwned()
    {
        var (env, store, users) = Setup();
        using var _ = env;
        var u = users.GetSettings(5);
        u.OwnedPerks.Add("Brutal Strength");
        u.OwnedPerks.Add("Agitation");
        u.MissingPerks.Add("Bitter Murmur");

        var generator = new BuildGenerator(store, new RandomService(), users);
        for (int i = 0; i < 20; i++)
        {
            var build = generator.GenerateKiller(null, 5).Select(p => p.Name).ToList();
            Assert.Equal(4, build.Distinct().Count());
            Assert.DoesNotContain("Bitter Murmur", build);
            // лише позначений перк + загальні
            Assert.All(build, p => Assert.Contains(p, new[] { "Brutal Strength", "Agitation", "Deerstalker", "Distressing" }));
        }
    }
}
