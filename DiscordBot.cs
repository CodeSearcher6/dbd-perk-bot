using System.Reflection;
using Discord.Interactions;
using DBDPerkBot.Commands;
using DBDPerkBot.Interactions;

namespace DBDPerkBot;

public class DiscordBot
{
    private readonly DiscordSocketClient _client;
    private readonly InteractionService _interactions;
    private readonly IServiceProvider _services;
    private readonly BotConfig _config;
    private readonly Dictionary<string, Func<IBotContext, string, Task>> _textCommands;
    private readonly CatalogSyncService _catalogSync;
    private readonly IconPackService _iconPacks;
    private int _packWatchStarted;
    private int _autoSyncStarted;

    public DiscordBot(
        BotConfig config,
        IServiceProvider services,
        CatalogSyncService catalogSync,
        IconPackService iconPacks,
        DpsmCommand dpsm,
        ModeCommand mode,
        LangCommand lang,
        ProfileCommand profile,
        CheckIconsCommand checkIcons,
        HelpCommand help,
        DhtcCommand dhtc,
        DhtpCommand dhtp,
        IHaveCommand ihave,
        MissingCommand missing,
        ResetPerksCommand resetPerks,
        StupidUsersCommand stupidUsers,
        IAmNewbieCommand iAmNewbie,
        CharacterPerksCommand characterPerks)
    {
        _config = config;
        _services = services;
        _catalogSync = catalogSync;
        _iconPacks = iconPacks;

        _client = new DiscordSocketClient(new DiscordSocketConfig
        {
            // Лише потрібні intents: Guilds для слеш-команд,
            // повідомлення + MessageContent для старих "!" команд.
            GatewayIntents = GatewayIntents.Guilds
                | GatewayIntents.GuildMessages
                | GatewayIntents.DirectMessages
                | GatewayIntents.MessageContent
        });
        _interactions = new InteractionService(_client.Rest);

        // Старі "!" команди лишаються як запасний варіант на перехідний період.
        _textCommands = new(StringComparer.OrdinalIgnoreCase)
        {
            ["lang"] = lang.Execute,
            ["mode"] = mode.Execute,
            ["dpsm"] = dpsm.Execute,
            ["profile"] = profile.Execute,
            ["checkicons"] = checkIcons.Execute,
            ["help"] = help.Execute,
            ["dhtc"] = dhtc.Execute,
            ["dhtp"] = dhtp.Execute,
            ["ihave"] = ihave.Execute,
            ["missing"] = missing.Execute,
            ["resetperks"] = resetPerks.Execute,
            ["iamnewbie"] = iAmNewbie.Execute,
            ["charperks"] = characterPerks.Execute,
            ["scp"] = characterPerks.Execute,
            ["sex_with_albina"] = stupidUsers.Execute,
            ["gaysex_with_vlad"] = stupidUsers.Execute,
            ["sex_with_ada"] = stupidUsers.Execute,
        };
    }

    public async Task RunAsync()
    {
        _client.Log += LogAsync;
        _interactions.Log += LogAsync;

        await _interactions.AddModulesAsync(Assembly.GetEntryAssembly(), _services);

        _client.Ready += RegisterSlashCommandsAsync;
        _client.Ready += StartAutoSync;
        _client.Ready += StartIconPackWatch;
        _client.InteractionCreated += OnInteractionAsync;
        _interactions.InteractionExecuted += OnInteractionExecutedAsync;
        _client.MessageReceived += OnMessageAsync;

        await _client.LoginAsync(TokenType.Bot, _config.Token);
        await _client.StartAsync();

        Console.WriteLine("✅ Bot started");
    }

    private static Task LogAsync(LogMessage msg)
    {
        Console.WriteLine($"[Discord] {msg.Severity}: {msg.Message} {msg.Exception}");
        return Task.CompletedTask;
    }

    private async Task RegisterSlashCommandsAsync()
    {
        // Команди для конкретного сервера з'являються одразу, глобальні — до години.
        if (_config.GuildId != 0)
        {
            await _interactions.RegisterCommandsToGuildAsync(_config.GuildId);
            Console.WriteLine($"[Slash] Registered {_interactions.SlashCommands.Count} commands to guild {_config.GuildId}");
        }
        else
        {
            await _interactions.RegisterCommandsGloballyAsync();
            Console.WriteLine($"[Slash] Registered {_interactions.SlashCommands.Count} commands globally");
        }
    }

    /// <summary>
    /// Раз на Catalog:AutoSyncHours (за замовчуванням 24 год) перевіряє нових персонажів
    /// і пише звіт у лог-канал, якщо щось додалося. 0 — вимкнено.
    /// </summary>
    private Task StartAutoSync()
    {
        if (_config.AutoSyncHours <= 0 || Interlocked.Exchange(ref _autoSyncStarted, 1) == 1)
            return Task.CompletedTask;

        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromMinutes(1));
            while (true)
            {
                try
                {
                    var report = await _catalogSync.SyncAsync();
                    Console.WriteLine($"[SYNC] Auto sync done:\n{SyncReportFormatter.ToText(report)}");

                    if (report.HasChanges && _config.LogChannelId != 0 &&
                        await _client.GetChannelAsync(_config.LogChannelId) is IMessageChannel channel)
                        await channel.SendMessageAsync(embed: SyncReportFormatter.ToEmbed(report));
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[SYNC] Auto sync failed: {ex.Message}");
                }

                await Task.Delay(TimeSpan.FromHours(_config.AutoSyncHours));
            }
        });

        return Task.CompletedTask;
    }

    /// <summary>
    /// Якщо задано IconPack:SourceFolder (папка гри, куди NightLight кладе іконки),
    /// кожні 15 хвилин перевіряє, чи пак змінився, і перечитує його.
    /// </summary>
    private Task StartIconPackWatch()
    {
        if (string.IsNullOrWhiteSpace(_config.IconPackFolder) || Interlocked.Exchange(ref _packWatchStarted, 1) == 1)
            return Task.CompletedTask;

        _ = Task.Run(async () =>
        {
            while (true)
            {
                try
                {
                    var result = await _iconPacks.RefreshFromSourceFolderAsync(_config.IconPackFolder, _config.IconPackName);
                    if (result != null)
                    {
                        Console.WriteLine($"[ICONPACK] {IconPackFormatter.ToText(result)}");
                        if (_config.LogChannelId != 0 &&
                            await _client.GetChannelAsync(_config.LogChannelId) is IMessageChannel channel)
                            await channel.SendMessageAsync(embed: IconPackFormatter.ToEmbed(result, imported: true));
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[ICONPACK] Refresh failed: {ex.Message}");
                }

                await Task.Delay(TimeSpan.FromMinutes(15));
            }
        });

        return Task.CompletedTask;
    }

    private async Task OnInteractionAsync(SocketInteraction interaction)
    {
        var ctx = new SocketInteractionContext(_client, interaction);
        await _interactions.ExecuteCommandAsync(ctx, _services);
    }

    private static async Task OnInteractionExecutedAsync(ICommandInfo command, IInteractionContext ctx, IResult result)
    {
        if (result.IsSuccess)
            return;

        Console.WriteLine($"[COMMAND ERROR] /{command?.Name}: {result.Error} {result.ErrorReason}");

        if (result.Error == InteractionCommandError.UnknownCommand)
            return;

        try
        {
            if (ctx.Interaction.HasResponded)
                await ctx.Interaction.FollowupAsync("❌ Something went wrong. Try again later.", ephemeral: true);
            else
                await ctx.Interaction.RespondAsync("❌ Something went wrong. Try again later.", ephemeral: true);
        }
        catch
        {
            // взаємодія могла вже протермінуватися
        }
    }

    private async Task OnMessageAsync(SocketMessage msg)
    {
        if (msg.Author.IsBot) return;
        if (!CommandParser.TryParse(msg.Content, out var command, out var args)) return;
        if (!_textCommands.TryGetValue(command, out var handler)) return;

        try
        {
            await handler(new MessageBotContext(msg), args);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[COMMAND ERROR] !{command}: {ex}");
        }
    }
}
