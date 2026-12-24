using DBDPerkBot.Utils;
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
