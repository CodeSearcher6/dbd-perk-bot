using Microsoft.Extensions.Configuration;

namespace DBDPerkBot;

public class BotConfig
{
    public string Token { get; }
    public string Language { get; }
    public string Mode { get; }
    public ulong LogChannelId { get; }

    /// <summary>Якщо задано, слеш-команди реєструються лише на цьому сервері (одразу).</summary>
    public ulong GuildId { get; }

    /// <summary>Як часто автоматично перевіряти нових персонажів (години, 0 = вимкнено).</summary>
    public double AutoSyncHours { get; }

    /// <summary>Папка, куди NightLight кладе іконки паку (напр. папка гри). Порожньо — вимкнено.</summary>
    public string? IconPackFolder { get; }
    public string IconPackName { get; }

    /// <summary>Канал, куди бот сам постить нові офіційні новини DBD. 0 — вимкнено.</summary>
    public ulong NewsChannelId { get; }

    /// <summary>Канал для автопосту білда тижня (щопонеділка). 0 — вимкнено.</summary>
    public ulong ChallengeChannelId { get; }

    /// <summary>
    /// Фічі "Ada Bot Pro": код є, але команди не реєструються, поки Pro:Enabled = false.
    /// Список — Pro:Features (напр. ["guide"]).
    /// </summary>
    public bool ProEnabled { get; }
    public IReadOnlySet<string> ProFeatures { get; }

    /// <summary>Чи увімкнена фіча: звичайні завжди, Pro — лише якщо Pro:Enabled.</summary>
    public bool FeatureOn(string feature) => ProEnabled || !ProFeatures.Contains(feature);

    public BotConfig(IConfiguration config)
    {
        ProEnabled = bool.TryParse(config["Pro:Enabled"], out var pro) && pro;
        ProFeatures = config.GetSection("Pro:Features").GetChildren()
            .Select(c => c.Value).OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Токен не зберігається в репозиторії. Джерела (пріоритет зверху вниз):
        //   змінна оточення DISCORD_TOKEN або Discord__Token, appsettings.Local.json
        Token = FirstNonEmpty(Environment.GetEnvironmentVariable("DISCORD_TOKEN"), config["Discord:Token"])
            ?? throw new Exception(
                "Discord token is missing. Set the DISCORD_TOKEN environment variable " +
                "or put Discord:Token into appsettings.Local.json.");

        Language = config["Bot:Language"] ?? "en";
        Mode = config["Bot:Mode"] ?? "random";
        LogChannelId = ParseId(config["Discord:LogChannelId"]);
        GuildId = ParseId(config["Discord:GuildId"]);
        AutoSyncHours = double.TryParse(config["Catalog:AutoSyncHours"], System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var h) ? h : 24;
        IconPackFolder = FirstNonEmpty(config["IconPack:SourceFolder"]);
        IconPackName = FirstNonEmpty(config["IconPack:Name"]) ?? "NightLight pack";
        NewsChannelId = ParseId(config["News:ChannelId"]);
        ChallengeChannelId = ParseId(config["Challenge:ChannelId"]);
    }

    private static string? FirstNonEmpty(params string?[] values)
        => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    private static ulong ParseId(string? value)
        => ulong.TryParse(value, out var id) ? id : 0;
}
