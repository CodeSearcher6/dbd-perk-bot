using DBDPerkBot.Services;
using Xunit;

namespace DBDPerkBot.Tests;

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
