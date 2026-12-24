namespace DBDPerkBot.Commands;

public class HelpCommand
{
    private readonly LocaleService _loc;
    private readonly UserSettingsService _users;
    private readonly BotConfig _config;

    public HelpCommand(LocaleService loc, UserSettingsService users, BotConfig config)
    {
        _config = config;
        _loc = loc;
        _users = users;
    }

    public async Task Execute(IBotContext ctx, string args)
    {
        var lang = _users.GetLang(ctx.UserId);
        // Вимкнені Pro-фічі не показуємо
        string Lines(params string[] keys) => string.Join("\n", keys
            .Where(k => !(k == "HelpGuide" && !_config.FeatureOn("guide")) && !(k == "HelpNews" && !_config.FeatureOn("news")))
            .Select(k => _loc.T(lang, k)));

        var embed = new EmbedBuilder()
            .WithTitle(_loc.T(lang, "HelpTitle"))
            .WithDescription(_loc.T(lang, "HelpDesc"))
            .WithColor(BotStyle.Embed)
            .AddField(_loc.T(lang, "HelpSecBuilds"),
                Lines("HelpDpsm", "HelpBest", "HelpPerk", "HelpMyBuilds", "HelpGuide", "HelpMeta", "HelpChallenge", "HelpMode", "HelpCharacterPerks", "HelpNews"))
            .AddField(_loc.T(lang, "HelpSecCollection"),
                Lines("HelpCollection", "HelpIHave", "HelpDhtc", "HelpDhtp", "HelpMissing", "HelpIAmNewbie", "HelpReset"))
            .AddField(_loc.T(lang, "HelpSecSettings"),
                Lines("HelpProfile", "HelpLang", "HelpHelp"));

        await ctx.ReplyAsync(embed: embed.Build());
    }
}
