namespace DBDPerkBot.Commands;

public class HelpCommand
{
    private readonly LocaleService _loc;
    private readonly UserSettingsService _users;

    public HelpCommand(LocaleService loc, UserSettingsService users)
    {
        _loc = loc;
        _users = users;
    }

    public async Task Execute(IBotContext ctx, string args)
    {
        var lang = _users.GetLang(ctx.UserId);
        string Lines(params string[] keys) => string.Join("\n", keys.Select(k => _loc.T(lang, k)));

        var embed = new EmbedBuilder()
            .WithTitle(_loc.T(lang, "HelpTitle"))
            .WithDescription(_loc.T(lang, "HelpDesc"))
            .WithColor(BotStyle.Embed)
            .AddField(_loc.T(lang, "HelpSecBuilds"),
                Lines("HelpDpsm", "HelpBest", "HelpGuide", "HelpMeta", "HelpChallenge", "HelpMode", "HelpCharacterPerks", "HelpNews"))
            .AddField(_loc.T(lang, "HelpSecCollection"),
                Lines("HelpIHave", "HelpDhtc", "HelpDhtp", "HelpMissing", "HelpIAmNewbie", "HelpReset"))
            .AddField(_loc.T(lang, "HelpSecSettings"),
                Lines("HelpProfile", "HelpLang", "HelpHelp"));

        await ctx.ReplyAsync(embed: embed.Build());
    }
}
