using Xunit;

namespace DBDPerkBot.Tests;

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
