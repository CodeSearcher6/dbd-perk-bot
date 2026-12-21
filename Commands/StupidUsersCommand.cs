using Discord.WebSocket;

namespace DBDPerkBot.Commands;

public class StupidUsersCommand
{
    private readonly LocaleService _loc;
    private readonly UserSettingsService _users;

    public StupidUsersCommand(LocaleService loc, UserSettingsService users)
    {
        _loc = loc;
        _users = users;
    }

    public async Task Execute(IBotContext ctx, string args)
    {
        var lang = _users.GetLang(ctx.UserId);
        var angryText = _loc.T(lang, "ReplyAngry"); 

        // Шлях до файлу
        var filePath = Path.Combine(AppContext.BaseDirectory, "assets", "DoorBellAda.jpg");

        if (!File.Exists(filePath))
        {
            await ctx.ReplyAsync(
                _loc.T(lang, "ReplyAngryMissingImage") // локаль для fallback
            );
            return;
        }

        await ctx.ReplyFileAsync(filePath, angryText);
    }
}
