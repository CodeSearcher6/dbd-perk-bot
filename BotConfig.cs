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

    public BotConfig(IConfiguration config)
    {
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
    }

    private static string? FirstNonEmpty(params string?[] values)
        => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    private static ulong ParseId(string? value)
        => ulong.TryParse(value, out var id) ? id : 0;
}
