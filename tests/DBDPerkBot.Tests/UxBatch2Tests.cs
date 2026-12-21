using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DBDPerkBot.Commands;
using DBDPerkBot.Services;
using Xunit;

namespace DBDPerkBot.Tests;

/// <summary>Пачка UX 2: приватні відповіді і /perk.</summary>
public class PrivateRepliesTests
{
    private static string ModuleSource()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "DBDPerkBot.csproj")))
            dir = dir.Parent;
        return File.ReadAllText(Path.Combine(dir!.FullName, "Interactions", "SlashCommandsModule.cs"));
    }

    private static string RunnerOf(string source, string command)
    {
        var m = Regex.Match(source, $@"\[SlashCommand\(""{Regex.Escape(command)}"".*?=> (Run|RunPrivate)\(", RegexOptions.Singleline);
        Assert.True(m.Success, command);
        return m.Groups[1].Value;
    }

    [Theory]
    [InlineData("profile")] [InlineData("missing")] [InlineData("ihave")] [InlineData("donthave-perks")]
    [InlineData("donthave-survivor")] [InlineData("lang")] [InlineData("mode")] [InlineData("newbie")]
    [InlineData("resetperks")] [InlineData("help")]
    public void PersonalCommandsArePrivate(string command) => Assert.Equal("RunPrivate", RunnerOf(ModuleSource(), command));

    [Theory]
    [InlineData("build")] [InlineData("best")] [InlineData("meta")] [InlineData("challenge")] [InlineData("perk")]
    [InlineData("survivor-perks")]
    public void SharedCommandsArePublic(string command) => Assert.Equal("Run", RunnerOf(ModuleSource(), command));
}

public class PerkInfoTests
{
    private const string AdrenalineDescription =
        "When all Generators are completed, if you are downed or injured, heal instantly. Then, ignoring {Keyword.Exhausted}:" +
        "<ul><li>You gain {Tunable.S02P03.Haste%}% {Keyword.Haste} for {Tunable.S02P03.HasteDuration}s.</li>" +
        "<li>You gain {Keyword.Exhausted} for {Tunable.S02P03.ExhaustionDuration}s.</li></ul> Causes {Keyword.DeepWound}. Press {Input.ActivatableButton1}.";

    private static Dictionary<string, JsonElement> Tunables(string json)
        => JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;

    [Fact]
    public void FormatsNumbersKeywordsAndLists()
    {
        var text = PerkInfoService.Format(AdrenalineDescription,
            Tunables("""{"exhaustionduration":[60,50,40],"haste%":[50],"hasteduration":[4]}"""));

        Assert.Contains("**50**% **Haste**", text);
        Assert.Contains("**60/50/40**s", text);
        Assert.Contains("• You gain", text);
        Assert.Contains("**Deep Wound**", text);
        Assert.Contains("the Active Ability button", text);
        Assert.DoesNotContain("<", text);
        Assert.DoesNotContain("{", text);
    }

    [Fact]
    public void MissingTunableShowsQuestionMark()
        => Assert.Equal("Lasts ?s.", PerkInfoService.Format("Lasts {Tunable.X.Duration}s.", null));

    private sealed class FakeTricky : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Assert.EndsWith("/perks", request.RequestUri!.AbsolutePath);
            var json = """
                {"Adrenaline":{"name":"Adrenaline","description":"Gain {Tunable.S.Haste%}% {Keyword.Haste}.","tunables":{"haste%":[50]}},
                 "Kindred":{"name":"Kindred","description":"See <b>Auras</b>.","tunables":{}}}
                """;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }

    [Fact]
    public async Task LoadsOnceAndFindsByLooseName()
    {
        using var env = new TestEnv();
        var tricky = new FakeTricky();
        var service = new PerkInfoService(env.Config, tricky);

        Assert.Equal("Gain **50**% **Haste**.", await service.DescriptionAsync("adrenaline"));
        Assert.Equal("See **Auras**.", await service.DescriptionAsync("Kindred"));
        Assert.Null(await service.DescriptionAsync("Unknown Perk"));
        Assert.Equal(1, tricky.Calls);
    }

    [Fact]
    public async Task PerkCommandShowsOwnerAndYourStatus()
    {
        using var env = new TestEnv();
        var store = env.Store();
        var users = new UserSettingsService(env.Db);
        var ctx = new FakeCtx();
        users.GetSettings(ctx.UserId).MissingPerks.Add("Kindred");

        var command = new PerkCommand(store, new PerkInfoService(env.Config, new FakeTricky()), users, new LocaleService());
        await command.Execute(ctx, "kindred");

        var embed = Assert.Single(ctx.Embeds);
        Assert.Equal("Kindred", embed.Title);
        Assert.Equal("See **Auras**.", embed.Description);
        Assert.Contains(embed.Fields, f => f.Value.Contains("✅"));   // загальний перк є в усіх, навіть якщо його помилково позначили
    }

    [Fact]
    public async Task PerkCommandUnknownPerk()
    {
        using var env = new TestEnv();
        var users = new UserSettingsService(env.Db);
        var ctx = new FakeCtx();

        await new PerkCommand(env.Store(), new PerkInfoService(env.Config, new FakeTricky()), users, new LocaleService())
            .Execute(ctx, "zzzzzzzz");

        Assert.Empty(ctx.Embeds);
        Assert.Single(ctx.Texts);
    }
}
