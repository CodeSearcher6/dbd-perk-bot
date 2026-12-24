using Microsoft.Extensions.Configuration;
using Xunit;

namespace DBDPerkBot.Tests;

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
