using Discord.WebSocket;

namespace DBDPerkBot.Commands;

public class ResetPerksCommand
{
    private readonly UserSettingsService _users;
    private readonly LocaleService _loc;

    public ResetPerksCommand(UserSettingsService users, LocaleService loc)
    {
        _users = users;
        _loc = loc;
    }

    public async Task Execute(IBotContext ctx, string args)
    {

        var lang = _users.GetLang(ctx.UserId);
        var user = _users.GetSettings(ctx.UserId);

        user.OwnedPerks.Clear();
        user.MissingPerks.Clear();
        user.LastRolledPerks.Clear();

        await _users.SaveAsync(ctx.UserId);

        await ctx.ReplyAsync(
            _loc.T(lang, "ResetPerksDone")
        );
    }
}
