using Discord.WebSocket;

namespace DBDPerkBot.Commands;

public class MissingCommand
{
    private readonly UserSettingsService _users;
    private readonly LocaleService _loc;

    public MissingCommand(UserSettingsService users, LocaleService loc)
    {
        _users = users;
        _loc = loc;
    }

    public async Task Execute(IBotContext ctx, string args)
    {

        var id = ctx.UserId;
        var lang = _users.GetLang(id);
        var u = _users.GetSettings(id);

        if (u.MissingPerks.Count == 0)
        {
            await ctx.ReplyAsync(_loc.T(lang, "MissingNone"));
            return;
        }

        var text = string.Join(", ", u.MissingPerks.OrderBy(x => x));

        await ctx.ReplyAsync(_loc.T(lang, "MissingList", text));
    }
}
