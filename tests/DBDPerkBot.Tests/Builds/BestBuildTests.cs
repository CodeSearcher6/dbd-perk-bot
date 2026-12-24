using DBDPerkBot.Commands;
using DBDPerkBot.Models;
using Xunit;

namespace DBDPerkBot.Tests;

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
