using DBDPerkBot.Commands;
using Discord;
using Xunit;

namespace DBDPerkBot.Tests;

internal sealed class FakeCtx : IBotContext
{
    public List<string?> Texts { get; } = new();
    public List<Embed> Embeds { get; } = new();
    public ulong UserId => 7;
    public string UserName => "tester";
    public string AvatarUrl => "";

    public Task ReplyAsync(string? text = null, Embed? embed = null)
    {
        Texts.Add(text);
        if (embed != null) Embeds.Add(embed);
        return Task.CompletedTask;
    }

    public List<string> Files { get; } = new();

    public List<MessageComponent?> Components { get; } = new();

    public Task ReplyFileAsync(Stream stream, string fileName, string? text = null, Embed? embed = null,
        MessageComponent? components = null)
    {
        Assert.True(stream.Length > 0);
        Files.Add(fileName);
        Components.Add(components);
        return ReplyAsync(text, embed);
    }
    public Task ReplyFileAsync(string filePath, string? text = null) => ReplyAsync(text);
}
