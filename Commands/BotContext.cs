namespace DBDPerkBot.Commands;

/// <summary>
/// Спільний інтерфейс відповіді для команд, щоб одна й та сама логіка працювала
/// і для слеш-команд, і для старих текстових "!" команд.
/// </summary>
public interface IBotContext
{
    ulong UserId { get; }
    string UserName { get; }
    string AvatarUrl { get; }

    Task ReplyAsync(string? text = null, Embed? embed = null);
    Task ReplyFileAsync(Stream stream, string fileName, string? text = null, Embed? embed = null,
        MessageComponent? components = null);
    Task ReplyFileAsync(string filePath, string? text = null);
}

/// <summary>Контекст для текстового повідомлення ("!dpsm").</summary>
public sealed class MessageBotContext : IBotContext
{
    private readonly SocketMessage _msg;

    public MessageBotContext(SocketMessage msg) => _msg = msg;

    public ulong UserId => _msg.Author.Id;
    public string UserName => _msg.Author.Username;
    public string AvatarUrl => _msg.Author.GetAvatarUrl() ?? _msg.Author.GetDefaultAvatarUrl();

    public Task ReplyAsync(string? text = null, Embed? embed = null)
        => _msg.Channel.SendMessageAsync(text, embed: embed);

    public Task ReplyFileAsync(Stream stream, string fileName, string? text = null, Embed? embed = null,
        MessageComponent? components = null)
        => _msg.Channel.SendFileAsync(stream, fileName, text, embed: embed, components: components);

    public Task ReplyFileAsync(string filePath, string? text = null)
        => _msg.Channel.SendFileAsync(filePath, text);
}

/// <summary>
/// Контекст для слеш-команди. Взаємодію треба підтвердити за 3 секунди,
/// тому модуль одразу робить DeferAsync, а всі відповіді йдуть як follow-up.
/// </summary>
public sealed class InteractionBotContext : IBotContext
{
    private readonly IDiscordInteraction _interaction;
    private readonly bool _ephemeral;

    /// <param name="ephemeral">Відповіді бачить лише той, хто викликав команду.</param>
    public InteractionBotContext(IDiscordInteraction interaction, bool ephemeral = false)
    {
        _interaction = interaction;
        _ephemeral = ephemeral;
    }

    public ulong UserId => _interaction.User.Id;
    public string UserName => _interaction.User.Username;
    public string AvatarUrl => _interaction.User.GetAvatarUrl() ?? _interaction.User.GetDefaultAvatarUrl();

    public Task ReplyAsync(string? text = null, Embed? embed = null)
        => _interaction.FollowupAsync(text, embed: embed, ephemeral: _ephemeral);

    public Task ReplyFileAsync(Stream stream, string fileName, string? text = null, Embed? embed = null,
        MessageComponent? components = null)
        => _interaction.FollowupWithFileAsync(stream, fileName, text, embed: embed, components: components, ephemeral: _ephemeral);

    public Task ReplyFileAsync(string filePath, string? text = null)
        => _interaction.FollowupWithFileAsync(filePath, text: text, ephemeral: _ephemeral);
}
