using DBDPerkBot.Services;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace DBDPerkBot.Tests;

public class CooldownTests
{
    private static IConfiguration Config(string? seconds) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Cooldown:Seconds"] = seconds }).Build();

    [Fact]
    public void BlocksUntilIntervalPasses()
    {
        var now = new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);
        var cooldown = new CooldownService(Config("5"), () => now);

        Assert.True(cooldown.TryUse(1, out _));
        Assert.False(cooldown.TryUse(1, out var wait));
        Assert.Equal(TimeSpan.FromSeconds(5), wait);

        Assert.True(cooldown.TryUse(2, out _));          // інший гравець не чекає

        now = now.AddSeconds(3);
        Assert.False(cooldown.TryUse(1, out wait));
        Assert.Equal(TimeSpan.FromSeconds(2), wait);

        now = now.AddSeconds(2);
        Assert.True(cooldown.TryUse(1, out _));
    }

    [Fact]
    public void ZeroDisables()
    {
        var cooldown = new CooldownService(Config("0"));
        Assert.True(cooldown.TryUse(1, out _));
        Assert.True(cooldown.TryUse(1, out _));
    }

    [Fact]
    public void DefaultIsFiveSeconds()
    {
        var now = DateTime.UtcNow;
        var cooldown = new CooldownService(Config(null), () => now);
        cooldown.TryUse(1, out _);
        cooldown.TryUse(1, out var wait);
        Assert.Equal(TimeSpan.FromSeconds(5), wait);
    }

    [Fact]
    public void ParallelClicksOnlyOneWins()
    {
        var now = DateTime.UtcNow;
        var cooldown = new CooldownService(Config("5"), () => now);
        var wins = 0;
        Parallel.For(0, 100, i => { if (cooldown.TryUse(1, out _)) Interlocked.Increment(ref wins); });
        Assert.Equal(1, wins);
    }

    [Theory]
    [InlineData("build")] [InlineData("best")] [InlineData("meta")] [InlineData("challenge")] [InlineData("perk")]
    [InlineData("survivor-perks")]
    public void HeavyCommandsHaveCooldown(string command)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "DBDPerkBot.csproj")))
            dir = dir.Parent;
        var source = File.ReadAllText(Path.Combine(dir!.FullName, "Interactions", "SlashCommandsModule.cs"));
        Assert.Contains($"[Cooldown]\n    [SlashCommand(\"{command}\"", source.Replace("\r\n", "\n"));
    }
}
