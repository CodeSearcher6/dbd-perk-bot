using System.Text.RegularExpressions;
using Xunit;

namespace DBDPerkBot.Tests;

public class PrivateRepliesTests
{
    private static string ModuleSource()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "DBDPerkBot.csproj")))
            dir = dir.Parent;
        return File.ReadAllText(Path.Combine(dir!.FullName, "Interactions", "SlashCommandsModule.cs"));
    }

    private static string RunnerOf(string source, string command)
    {
        var m = Regex.Match(source, $@"\[SlashCommand\(""{Regex.Escape(command)}"".*?=> (Run|RunPrivate)\(", RegexOptions.Singleline);
        Assert.True(m.Success, command);
        return m.Groups[1].Value;
    }

    [Theory]
    [InlineData("profile")] [InlineData("missing")] [InlineData("ihave")] [InlineData("donthave-perks")]
    [InlineData("donthave-survivor")] [InlineData("lang")] [InlineData("mode")] [InlineData("newbie")]
    [InlineData("resetperks")] [InlineData("help")]
    public void PersonalCommandsArePrivate(string command) => Assert.Equal("RunPrivate", RunnerOf(ModuleSource(), command));

    [Theory]
    [InlineData("build")] [InlineData("best")] [InlineData("meta")] [InlineData("challenge")] [InlineData("perk")]
    [InlineData("survivor-perks")]
    public void SharedCommandsArePublic(string command) => Assert.Equal("Run", RunnerOf(ModuleSource(), command));
}
