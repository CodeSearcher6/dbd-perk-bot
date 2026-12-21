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
    private readonly UsageMetricsService _metrics;
    private readonly UserSettingsService _users;
    private readonly NewsService _news;
    private int _newsWatchStarted;
    private int _challengeWatchStarted;
    private const int MaxAnnouncedCharacters = 6;
    private readonly ChallengeCommand _challengeCommand;
    private readonly ChallengeService _challenges;
    private readonly PerkStore _store;
    private readonly ImageComposer _image;
    private readonly LocaleService _loc;
    private readonly BotDatabase _db;
    private readonly CooldownService _cooldown;
    private int _packWatchStarted;
    private int _autoSyncStarted;

    public DiscordBot(
        BotConfig config,
        IServiceProvider services,
        CatalogSyncService catalogSync,
        IconPackService iconPacks,
        UsageMetricsService metrics,
        UserSettingsService users,
        NewsService news,
        NewsCommand newsCommand,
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
        CharacterPerksCommand characterPerks,
        MetaCommand meta,
        ChallengeCommand challenge,
        BestBuildCommand best,
        PerkCommand perk,
        GuideCommand guide,
        ChallengeService challenges,
        PerkStore store,
        ImageComposer image,
        LocaleService loc,
        BotDatabase db,
        CooldownService cooldown,
        MyBuildsCommand myBuilds)
    {
        _cooldown = cooldown;
        _db = db;
        _challengeCommand = challenge;
        _challenges = challenges;
        _store = store;
        _image = image;
        _loc = loc;
        _config = config;
        _services = services;
        _catalogSync = catalogSync;
        _iconPacks = iconPacks;
        _metrics = metrics;
        _users = users;
        _news = news;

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
            ["meta"] = meta.Execute,
            ["challenge"] = challenge.Execute,
            ["best"] = best.Execute,
            ["perk"] = perk.Execute,
            ["mybuilds"] = myBuilds.Execute,
            ["guide"] = guide.Execute,
            ["news"] = newsCommand.Execute,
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

        // Pro-фічі (Pro:Features) без Pro:Enabled не працюють і як "!" команди
        foreach (var feature in new[] { "guide", "news" })
            if (!_config.FeatureOn(feature))
            {
                _textCommands.Remove(feature);
                Console.WriteLine($"[PRO] /{feature} is a Pro feature and is turned off (Pro:Enabled = false)");
            }

        _client.Ready += RegisterSlashCommandsAsync;
        _client.Ready += StartAutoSync;
        _client.Ready += StartIconPackWatch;
        _client.Ready += StartNewsWatch;
        _client.Ready += StartChallengeWatch;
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

    /// <summary>
    /// Модулі, які реєструємо в Discord. Модулі з [DontAutoRegister] (GuideModule, NewsModule) —
    /// лише якщо їхня фіча увімкнена (див. Pro:Enabled / Pro:Features).
    /// </summary>
    private ModuleInfo[] EnabledModules()
    {
        var gated = new Dictionary<string, string> { [nameof(GuideModule)] = "guide", [nameof(NewsModule)] = "news" };
        return _interactions.Modules
            .Where(m => m.Parent == null)
            .Where(m => !gated.TryGetValue(m.Name, out var feature) || _config.FeatureOn(feature))
            .ToArray();
    }

    private async Task RegisterSlashCommandsAsync()
    {
        // Команди для конкретного сервера з'являються одразу, глобальні — до години.
        if (_config.GuildId != 0)
        {
            await _interactions.AddModulesToGuildAsync(_config.GuildId, true, EnabledModules());
            Console.WriteLine($"[Slash] Registered {EnabledModules().Sum(m => m.SlashCommands.Count)} commands to guild {_config.GuildId}");
        }
        else
        {
            await _interactions.AddModulesGloballyAsync(true, EnabledModules());
            Console.WriteLine($"[Slash] Registered {EnabledModules().Sum(m => m.SlashCommands.Count)} commands globally");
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

                    await AnnounceNewCharactersAsync(report);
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

    /// <summary>Кожні 30 хвилин постить нові офіційні новини DBD у News:ChannelId.</summary>
    private Task StartNewsWatch()
    {
        if (_config.NewsChannelId == 0 || !_config.FeatureOn("news") || Interlocked.Exchange(ref _newsWatchStarted, 1) == 1)
            return Task.CompletedTask;

        _ = Task.Run(async () =>
        {
            while (true)
            {
                try
                {
                    var fresh = await _news.TakeUnpublishedAsync();
                    if (fresh.Count > 0 && await _client.GetChannelAsync(_config.NewsChannelId) is IMessageChannel channel)
                    {
                        foreach (var item in fresh)
                            await channel.SendMessageAsync(embed: NewsFormatter.SingleEmbed(item));
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[NEWS] Auto post failed: {ex.Message}");
                }

                await Task.Delay(TimeSpan.FromMinutes(30));
            }
        });

        return Task.CompletedTask;
    }

    /// <summary>Раз на тиждень (у понеділок) постить новий білд тижня в Challenge:ChannelId.</summary>
    private Task StartChallengeWatch()
    {
        if (_config.ChallengeChannelId == 0 || Interlocked.Exchange(ref _challengeWatchStarted, 1) == 1)
            return Task.CompletedTask;

        _ = Task.Run(async () =>
        {
            while (true)
            {
                try
                {
                    var challenge = _challenges.Current();
                    if (_db.GetState("challenge_posted") != challenge.Week &&
                        await _client.GetChannelAsync(_config.ChallengeChannelId) is IMessageChannel channel)
                    {
                        foreach (var role in new[] { "survivor", "killer" })
                        {
                            var (stream, embed) = await _challengeCommand.RenderAsync(challenge, role, _config.Language);
                            await using (stream)
                                await channel.SendFileAsync(stream, "challenge.png", embed: embed);
                        }
                        _db.SetState("challenge_posted", challenge.Week);
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[CHALLENGE] Auto post failed: {ex.Message}");
                }

                await Task.Delay(TimeSpan.FromHours(1));
            }
        });

        return Task.CompletedTask;
    }

    /// <summary>
    /// Після автосинку: якщо вийшли нові персонажі (нова глава), постить їх перки
    /// в канал новин, а якщо його нема — в лог-канал.
    /// </summary>
    private async Task AnnounceNewCharactersAsync(CatalogSyncReport report)
    {
        var channelId = _config.NewsChannelId != 0 ? _config.NewsChannelId : _config.LogChannelId;
        if (channelId == 0 || report.NewSurvivors.Count + report.NewKillers.Count == 0)
            return;
        // Багато "нових" одразу = перший синк старої бази, а не нова глава. Не спамимо канал.
        if (report.NewSurvivors.Count + report.NewKillers.Count > MaxAnnouncedCharacters)
        {
            Console.WriteLine($"[SYNC] {report.NewSurvivors.Count + report.NewKillers.Count} new characters at once, skipping announcements");
            return;
        }
        if (await _client.GetChannelAsync(channelId) is not IMessageChannel channel)
            return;

        var lang = _config.Language;
        foreach (var (name, killer) in report.NewSurvivors.Select(n => (n, false)).Concat(report.NewKillers.Select(n => (n, true))))
        {
            var perks = (killer ? _store.KillerPerks : _store.SurvivorPerks)
                .Where(p => p.name.Equals(name, StringComparison.OrdinalIgnoreCase))
                .Select(p => new Perk { Name = p.perk, IconPath = p.image })
                .ToList();
            if (perks.Count == 0)
                continue;

            var embed = new EmbedBuilder()
                .WithColor(BotStyle.Embed)
                .WithTitle(_loc.T(lang, killer ? "NewKillerTitle" : "NewSurvivorTitle", name))
                .WithDescription(_loc.T(lang, "NewCharacterDesc", string.Join(", ", perks.Select(p => $"**{p.Name}**"))))
                .WithImageUrl("attachment://new.png")
                .Build();

            await using var stream = await _image.ComposeCharacterPerksAsync(name, perks);
            stream.Position = 0;
            await channel.SendFileAsync(stream, "new.png", embed: embed);
        }
    }

    private async Task OnInteractionAsync(SocketInteraction interaction)
    {
        // новачкам мова одразу як у їхньому Discord
        _users.TryInitLanguageFromLocale(interaction.User.Id, interaction.UserLocale);

        var ctx = new SocketInteractionContext(_client, interaction);
        await _interactions.ExecuteCommandAsync(ctx, _services);
    }

    private async Task OnInteractionExecutedAsync(ICommandInfo command, IInteractionContext ctx, IResult result)
    {
        if (command is SlashCommandInfo slash)
            RecordSlash(slash, ctx, result.IsSuccess);

        if (result.IsSuccess)
            return;

        Console.WriteLine($"[COMMAND ERROR] /{command?.Name}: {result.Error} {result.ErrorReason}");

        if (result.Error == InteractionCommandError.UnknownCommand)
            return;

        // кулдаун: показуємо користувачу текст з атрибута, а не "щось пішло не так"
        if (result.Error == InteractionCommandError.UnmetPrecondition)
        {
            try
            {
                if (ctx.Interaction.HasResponded)
                    await ctx.Interaction.FollowupAsync(result.ErrorReason, ephemeral: true);
                else
                    await ctx.Interaction.RespondAsync(result.ErrorReason, ephemeral: true);
            }
            catch { }
            return;
        }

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

    /// <summary>Записує слеш-команду в метрики: назву і вибрані опції (без вкладень).</summary>
    private void RecordSlash(SlashCommandInfo info, IInteractionContext ctx, bool success)
    {
        var name = string.IsNullOrEmpty(info.Module.SlashGroupName) ? info.Name : $"{info.Module.SlashGroupName} {info.Name}";

        var options = new List<string>();
        if (ctx.Interaction is SocketSlashCommand cmd)
        {
            IEnumerable<SocketSlashCommandDataOption> opts = cmd.Data.Options;
            // для груп (/admin sync) опції вкладені в підкоманду
            while (opts.Count() == 1 && opts.First().Type is ApplicationCommandOptionType.SubCommand or ApplicationCommandOptionType.SubCommandGroup)
                opts = opts.First().Options;

            foreach (var o in opts)
                if (o.Type != ApplicationCommandOptionType.Attachment && o.Value != null)
                    options.Add($"{o.Name}={o.Value}");
        }

        if (info.Name == "build")
            options.Add($"mode={_users.GetMode(ctx.User.Id)}");

        _metrics.Record(ctx.User.Id, ctx.Guild?.Id, name, options.Count > 0 ? string.Join(", ", options) : null, "slash", success);
    }

    private Task OnMessageAsync(SocketMessage msg)
    {
        if (msg.Author.IsBot) return Task.CompletedTask;
        if (!CommandParser.TryParse(msg.Content, out var command, out var args)) return Task.CompletedTask;
        if (!_textCommands.TryGetValue(command, out var handler)) return Task.CompletedTask;

        // Команди ходять у мережу й малюють картинки — не блокуємо gateway Discord, поки вони працюють
        _ = Task.Run(() => RunTextCommandAsync(msg, command, args, handler));
        return Task.CompletedTask;
    }

    private static readonly HashSet<string> HeavyTextCommands = new(StringComparer.OrdinalIgnoreCase)
        { "dpsm", "best", "meta", "challenge", "perk", "charperks", "scp", "mybuilds" };

    private async Task RunTextCommandAsync(SocketMessage msg, string command, string args, Func<IBotContext, string, Task> handler)
    {
        if (HeavyTextCommands.Contains(command) && !_cooldown.TryUse(msg.Author.Id, out var wait))
        {
            await msg.Channel.SendMessageAsync(_loc.T(_users.GetLang(msg.Author.Id), "Cooldown", Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds))));
            return;
        }

        bool ok = true;
        try
        {
            await handler(new MessageBotContext(msg), args);
        }
        catch (Exception ex)
        {
            ok = false;
            Console.WriteLine($"[COMMAND ERROR] !{command}: {ex}");
        }

        var guildId = (msg.Channel as SocketGuildChannel)?.Guild.Id;
        _metrics.Record(msg.Author.Id, guildId, "!" + command, null, "text", ok);
    }
}
