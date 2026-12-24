using Xunit;

namespace DBDPerkBot.Tests;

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
