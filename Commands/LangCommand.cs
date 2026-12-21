using Discord.WebSocket;

namespace DBDPerkBot.Commands;

public class LangCommand
{
    private readonly UserSettingsService _users;
    private readonly LocaleService _loc;

    private readonly string[] _supported = { "en", "ua", "fr" };

    public LangCommand(UserSettingsService users, LocaleService loc)
    {
        _users = users;
        _loc = loc;
    }

    public async Task Execute(IBotContext ctx, string args)
    {

        var userId = ctx.UserId;

        // ✅ Користувач просто хоче побачити поточну мову
        if (string.IsNullOrWhiteSpace(args))
        {
            var lang = _users.GetLang(userId);
            var langDisplay = lang switch
            {
                "ua" => "Українська",
                "fr" => "Français",
                _ => "English"
            };

            await ctx.ReplyAsync(
                _loc.T(lang, "CurrentLang", langDisplay)
            );

            return;
        }

        // ✅ Користувач хоче змінити мову
        var newLang = args.Trim().ToLowerInvariant(); 

        if (!_supported.Contains(newLang))
        {
            var cur = _users.GetLang(userId);
            await ctx.ReplyAsync(_loc.T(cur, "InvalidLang"));
            return;
        }

        _users.SetLang(userId, newLang);

        var newDisplay = newLang switch
        {
            "ua" => "Українська",
            "fr" => "Français",
            _ => "English"
        };

        await ctx.ReplyAsync(
            _loc.T(newLang, "LangChanged", newDisplay)
        );
    }
}
