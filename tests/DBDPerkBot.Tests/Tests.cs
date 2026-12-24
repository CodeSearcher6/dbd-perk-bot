using System.IO.Compression;
using DBDPerkBot.Commands;
using DBDPerkBot.Models;
using DBDPerkBot.Services;
using DBDPerkBot.Utils;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace DBDPerkBot.Tests;

public class CommandParserTests
{
    [Theory]
    [InlineData("!dpsm", "dpsm", "")]
    [InlineData("  !IHAVE  Dead Hard ", "ihave", "Dead Hard")]
    [InlineData("!best killer", "best", "killer")]
    public void Parses(string input, string command, string args)
    {
        Assert.True(CommandParser.TryParse(input, out var c, out var a));
        Assert.Equal(command, c);
        Assert.Equal(args, a);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("!")]
    [InlineData("hello !dpsm")]
    public void IgnoresNonCommands(string? input) => Assert.False(CommandParser.TryParse(input, out _, out _));
}

public class NormalizeTests
{
    [Theory]
    [InlineData("T_UI_iconPerks_NoHoldsBarred.png", "noholdsbarred")]
    [InlineData("iconsPerks_bond", "bond")]
    [InlineData("No Holds Barred", "noholdsbarred")]
    public void PerkIconNames(string input, string expected) => Assert.Equal(expected, PerkStore.Normalize(input));

    [Fact]
    public void CharacterKeyIgnoresPunctuation()
        => Assert.Equal(CatalogSyncService.Key("Ashley J. Williams"), CatalogSyncService.Key("Ashley_J._Williams"));
}

public class PerkTaggerTests
{
    [Fact]
    public void ExhaustionPerkIsTagged()
    {
        var tags = PerkTagger.Split(PerkTagger.Tag("survivor", "Sprint Burst",
            "Whenever you start running: You gain {Tunable.X.Haste%}% {Keyword.Haste}. You gain {Keyword.Exhausted} for {Tunable.X.D}s."));
        Assert.Contains(PerkTagger.Exhaustion, tags);
        Assert.Contains("chase", tags);
    }

    [Fact]
    public void NotExhaustedIsNotExhaustion()
    {
        var tags = PerkTagger.Split(PerkTagger.Tag("survivor", "Iron Will",
            "While injured and not {Keyword.Exhausted}, your Grunts of Pain are {Tunable.X.Y%}% quieter."));
        Assert.DoesNotContain(PerkTagger.Exhaustion, tags);
        Assert.Contains("stealth", tags);
    }

    [Fact]
    public void EndgameSurvivorPerkOnlyEndgame()
    {
        var tags = PerkTagger.Split(PerkTagger.Tag("survivor", "No One Left Behind",
            "When all Generators are completed: You heal other Survivors {Tunable.X.Y%}% faster. You see the Auras of others."));
        Assert.Equal(new[] { "endgame" }, tags);
    }

    [Fact]
    public void KillerSlowdownAndHex()
    {
        var tags = PerkTagger.Split(PerkTagger.Tag("killer", "Hex: Ruin",
            "Affected Generators immediately start regressing at {Tunable.X.Y%}% of the normal speed."));
        Assert.Contains("slowdown", tags);
        Assert.Contains("hex", tags);
    }

    [Fact]
    public void FallsBackToGameCategories()
        => Assert.Equal("info", PerkTagger.Tag("survivor", "X", "Something unusual.", new[] { "perception" }));
}

public class BestBuildTests
{
    private static PerkMeta P(string name, string tags) => new() { perk = name, name = "General", tags = tags, image = name };

    [Fact]
    public void NeverPicksTwoExhaustionPerks()
    {
        var pool = new List<PerkMeta>
        {
            P("Sprint Burst", "exhaustion,chase"), P("Lithe", "exhaustion,chase"), P("Dead Hard", "exhaustion,chase,antitunnel"),
            P("Kindred", "info"), P("Botany", "heal"), P("Prove Thyself", "gens"),
        };
        var build = BestBuildCommand.Pick(pool, new OtzStats());
        Assert.Equal(4, build.Count);
        Assert.Single(build, p => p.tags.Contains("exhaustion"));
        Assert.Equal(build.Count, build.Distinct().Count());
    }

    [Fact]
    public void PrefersCoveringDifferentRoles()
    {
        var pool = new List<PerkMeta>
        {
            P("Heal A", "heal"), P("Heal B", "heal"), P("Heal C", "heal"),
            P("Info", "info"), P("Gens", "gens"), P("Chase", "chase"),
        };
        var build = BestBuildCommand.Pick(pool, new OtzStats()).Select(p => p.perk).ToList();
        Assert.Contains("Info", build);
        Assert.Contains("Gens", build);
        Assert.Contains("Chase", build);
    }
}

public class ChallengeTests
{
    [Fact]
    public void WeekKeyIsIso() => Assert.Equal("2027-W01", ChallengeService.WeekKey(new DateTime(2027, 1, 4, 0, 0, 0, DateTimeKind.Utc)));

    [Fact]
    public void WeekEndsNextMondayUtc()
    {
        var end = ChallengeService.WeekEndsUtc(new DateTime(2026, 12, 23, 15, 0, 0, DateTimeKind.Utc));
        Assert.Equal(DateTimeKind.Utc, end.Kind);
        Assert.Equal(new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Utc), end);
        Assert.Equal(1798416000, new DateTimeOffset(end).ToUnixTimeSeconds());
    }

    [Fact]
    public void SameWeekSameBuildAndDoneOnce()
    {
        using var env = new TestEnv();
        var service = new ChallengeService(env.Store(), env.Db);

        var a = service.ForWeek("2026-W52");
        var b = service.ForWeek("2026-W52");
        Assert.Equal(a.Survivor.Select(p => p.Name), b.Survivor.Select(p => p.Name));
        Assert.Equal(4, a.Survivor.Count);
        Assert.Equal(4, a.Survivor.Select(p => p.Name).Distinct().Count());

        Assert.True(service.MarkDone(1, "2026-W52", "survivor"));
        Assert.False(service.MarkDone(1, "2026-W52", "survivor"));
        Assert.True(service.MarkDone(1, "2026-W52", "killer"));
        Assert.Equal(1, service.CountDone("2026-W52", "survivor"));
        Assert.Equal((1UL, 2), service.Leaderboard().Single());
    }
}

public class DatabaseTests
{
    [Fact]
    public void MigratesToLatestVersion()
    {
        using var env = new TestEnv();
        using var conn = env.Db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        Assert.Equal(8L, (long)cmd.ExecuteScalar()!);
    }

    [Fact]
    public void StateRoundTrip()
    {
        using var env = new TestEnv();
        Assert.Null(env.Db.GetState("x"));
        env.Db.SetState("x", "1");
        env.Db.SetState("x", "2");
        Assert.Equal("2", env.Db.GetState("x"));
    }

    [Fact]
    public async Task UserSettingsSurviveRestart()
    {
        using var env = new TestEnv();
        var users = new UserSettingsService(env.Db);
        var u = users.GetSettings(42);
        u.OwnedPerks.Add("Kindred");
        u.MissingPerks.Add("Dead Hard");
        u.OwnedSurvivors.Add("Meg Thomas");
        u.LastRolledPerks = new() { "Kindred", "Bond" };
        users.SetLang(42, "ua");
        await users.SaveAsync(42);

        var reloaded = new UserSettingsService(env.Db).GetSettings(42);
        Assert.Contains("Kindred", reloaded.OwnedPerks);
        Assert.Contains("Dead Hard", reloaded.MissingPerks);
        Assert.Contains("Meg Thomas", reloaded.OwnedSurvivors);
        Assert.Equal(new[] { "Kindred", "Bond" }, reloaded.LastRolledPerks);
        Assert.Equal("ua", reloaded.Language);
    }

    [Fact]
    public void CatalogSeededWithTags()
    {
        using var env = new TestEnv();
        var store = env.Store();
        Assert.NotEmpty(store.SurvivorPerks);
        Assert.NotNull(store.FindPerk("Deja Vu"));
        Assert.Equal(store.FindPerk("Déjà Vu")?.perk, store.FindPerk("deja vu")?.perk);
    }
}

public class MetricsTests
{
    [Fact]
    public void CountsOptionValues()
    {
        using var env = new TestEnv();
        var metrics = new UsageMetricsService(env.Db, env.Config);
        metrics.Record(1, null, "survivor-perks", "survivor=Meg Thomas", "slash", true);
        metrics.Record(2, null, "survivor-perks", "survivor=Meg Thomas", "slash", true);
        metrics.Record(2, null, "build", "role=killer, killer=The Spirit", "slash", true);

        Assert.Equal(("Meg Thomas", 2), metrics.TopOptionValues("survivor-perks", "survivor", 30).Single());
        Assert.Equal(("The Spirit", 1), metrics.TopOptionValues("build", "killer", 30).Single());

        var stats = metrics.GetStats(7);
        Assert.Equal(3, stats.TotalCommands);
        Assert.Equal(2, stats.UniqueUsers);
    }

    [Fact]
    public void CanBeTurnedOff()
    {
        using var env = new TestEnv(new() { ["Metrics:Enabled"] = "false" });
        var metrics = new UsageMetricsService(env.Db, env.Config);
        metrics.Record(1, null, "build", null, "slash", true);
        Assert.Equal(0, metrics.GetStats(7).TotalCommands);
    }
}

public class IconPackTests
{
    [Fact]
    public async Task ZipImportIgnoresPathTraversal()
    {
        using var env = new TestEnv();
        var zipPath = Path.Combine(env.Dir, "pack.zip");
        using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            foreach (var name in new[] { "Perks/iconPerks_kindred.png", "../evil.png", "readme.txt" })
                using (var s = zip.CreateEntry(name).Open())
                    s.Write(new byte[] { 1, 2, 3 });
        }

        var store = env.Store();
        var result = await new IconPackService(store).ImportZipAsync(zipPath, "Test");

        Assert.Equal(1, result.Info.Files);
        Assert.False(File.Exists(Path.Combine(env.Dir, "evil.png")));
        Assert.True(store.HasPackIcon("iconPerks_kindred.png"));
    }
}

public class NewsTests
{
    [Fact]
    public void StripsBbCodeAndImages()
    {
        var text = NewsService.Summarize("[img src=\"https://x/y.png\"][/img][b]Patch[/b] notes [url=https://a]here[/url]", 200);
        Assert.DoesNotContain("[", text);
        Assert.Contains("Patch notes", text);
    }

    [Fact]
    public void Classifies()
    {
        Assert.Equal("patch", NewsService.Classify("Live Balance Update | December 17", new()));
        Assert.Equal("news", NewsService.Classify("Hello", new()));
    }
}

public class ProSwitchTests
{
    private static BotConfig Config(params (string, string)[] values)
        => new(new ConfigurationBuilder().AddInMemoryCollection(
            values.Select(v => new KeyValuePair<string, string?>(v.Item1, v.Item2))
                .Append(new("Discord:Token", "t"))).Build());

    [Fact]
    public void ProFeaturesOffByDefault()
    {
        var config = Config(("Pro:Features:0", "guide"), ("Pro:Features:1", "news"));
        Assert.False(config.FeatureOn("guide"));
        Assert.False(config.FeatureOn("news"));
        Assert.True(config.FeatureOn("meta"));
    }

    [Fact]
    public void ProEnabledTurnsEverythingOn()
        => Assert.True(Config(("Pro:Enabled", "true"), ("Pro:Features:0", "guide")).FeatureOn("guide"));
}
