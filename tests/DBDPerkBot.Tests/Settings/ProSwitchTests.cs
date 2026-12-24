using Microsoft.Extensions.Configuration;
using Xunit;

namespace DBDPerkBot.Tests;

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
