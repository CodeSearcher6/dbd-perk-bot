using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using DBDPerkBot;
using DBDPerkBot.Commands;
using DBDPerkBot.Services;


var builder = Host.CreateDefaultBuilder(args)
    .ConfigureAppConfiguration(cfg =>
    {
        var baseDir = AppContext.BaseDirectory;
        cfg.AddJsonFile(Path.Combine(baseDir, "appsettings.json"), optional: false, reloadOnChange: true);
        // Локальні секрети (токен). Файл у .gitignore, приклад: appsettings.Local.example.json
        cfg.AddJsonFile(Path.Combine(baseDir, "appsettings.Local.json"), optional: true, reloadOnChange: true);
        cfg.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);
        cfg.AddEnvironmentVariables();
    })
    .ConfigureServices((context, services) =>
    {
        services.AddSingleton<BotConfig>();
        services.AddSingleton<BotDatabase>();
        services.AddSingleton<DiscordBot>();

        services.AddSingleton<PerkStore>();
        services.AddSingleton<CatalogSyncService>();
        services.AddSingleton<IconPackService>();
        services.AddSingleton<UsageMetricsService>();
        services.AddSingleton<MetaCommand>();
        services.AddSingleton<NewsService>();
        services.AddSingleton<NewsCommand>();
        services.AddSingleton<ChallengeService>();
        services.AddSingleton<ChallengeCommand>();
        services.AddSingleton<BestBuildCommand>();
        services.AddSingleton<CollectionService>();
        services.AddSingleton<PerkInfoService>();
        services.AddSingleton<PerkCommand>();
        services.AddSingleton<CooldownService>();
        services.AddSingleton<SavedBuildsService>();
        services.AddSingleton<MyBuildsCommand>();
        services.AddSingleton<GuideService>();
        services.AddSingleton<GuideCommand>();
        services.AddSingleton<RandomService>();
        services.AddSingleton<BuildGenerator>();
        services.AddSingleton<ImageComposer>();

        services.AddSingleton<DpsmCommand>();
        services.AddSingleton<ModeCommand>();
        services.AddSingleton<LangCommand>();
        services.AddSingleton<ProfileCommand>();
        services.AddSingleton<CheckIconsCommand>();
        services.AddSingleton<HelpCommand>();
        services.AddSingleton<DhtcCommand>();
        services.AddSingleton<IHaveCommand>();
        services.AddSingleton<MissingCommand>();
        services.AddSingleton<DhtpCommand>();
        services.AddSingleton<ResetPerksCommand>();
        services.AddSingleton<StupidUsersCommand>();
        services.AddSingleton<IAmNewbieCommand>();
        services.AddSingleton<CharacterPerksCommand>();

        services.AddSingleton<UserSettingsService>();
        services.AddSingleton<LocaleService>();


    });

IHost app = builder.Build();

// Привести старі імена у списках користувачів до каталогу
await app.Services.GetRequiredService<UserSettingsService>()
    .CanonicalizeNamesAsync(app.Services.GetRequiredService<PerkStore>());

// Консольний режим: `dotnet run -- sync` оновлює каталог і виходить, без Discord
if (args.Contains("sync", StringComparer.OrdinalIgnoreCase))
{
    var report = await app.Services.GetRequiredService<CatalogSyncService>().SyncAsync();
    Console.WriteLine(DBDPerkBot.Interactions.SyncReportFormatter.ToText(report));
    return;
}

// `dotnet run -- iconpack <zip або папка> [назва]` — імпорт паку іконок; `iconpack reset` — повернути стандартні
var packIdx = Array.FindIndex(args, a => a.Equals("iconpack", StringComparison.OrdinalIgnoreCase));
if (packIdx >= 0)
{
    var packs = app.Services.GetRequiredService<IconPackService>();
    var target = args.ElementAtOrDefault(packIdx + 1);

    if (target is null)
        Console.WriteLine("Usage: iconpack <zip-or-folder> [name] | iconpack reset");
    else if (target.Equals("reset", StringComparison.OrdinalIgnoreCase))
        Console.WriteLine(packs.Remove() ? "Icon pack removed." : "No icon pack is active.");
    else
    {
        var name = args.ElementAtOrDefault(packIdx + 2) ?? Path.GetFileNameWithoutExtension(target.TrimEnd('/', '\\'));
        var result = Directory.Exists(target)
            ? await packs.ImportFolderAsync(target, name)
            : await packs.ImportZipAsync(target, name);
        Console.WriteLine(DBDPerkBot.Interactions.IconPackFormatter.ToText(result));
    }
    return;
}

var bot = app.Services.GetRequiredService<DiscordBot>();
await bot.RunAsync();

await Task.Delay(-1);
