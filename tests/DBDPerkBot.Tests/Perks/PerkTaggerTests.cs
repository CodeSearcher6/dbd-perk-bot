using DBDPerkBot.Services;
using Xunit;

namespace DBDPerkBot.Tests;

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
