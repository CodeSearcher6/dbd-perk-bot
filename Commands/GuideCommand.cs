namespace DBDPerkBot.Commands;

/// <summary>/guide &lt;персонаж&gt; — AI-гайд: як грати за персонажа, проти нього, поради новачкам.</summary>
public class GuideCommand
{
    private readonly GuideService _guides;
    private readonly UserSettingsService _users;
    private readonly LocaleService _loc;

    public GuideCommand(GuideService guides, UserSettingsService users, LocaleService loc)
    {
        _guides = guides;
        _users = users;
        _loc = loc;
    }

    public Task Execute(IBotContext ctx, string args) => Execute(ctx, args, refresh: false);

    public async Task Execute(IBotContext ctx, string args, bool refresh)
    {
        var lang = _users.GetLang(ctx.UserId);
        var name = args.Trim();
        if (name.Length == 0)
        {
            await ctx.ReplyAsync(_loc.T(lang, "GuideUsage"));
            return;
        }

        GuideService.Guide? guide;
        try
        {
            guide = await _guides.GetAsync(name, lang, refresh);
        }
        catch (InvalidOperationException)
        {
            await ctx.ReplyAsync(_loc.T(lang, "GuideNotConfigured"));
            return;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[GUIDE] {name}: {ex.Message}");
            await ctx.ReplyAsync(_loc.T(lang, "GuideFailed"));
            return;
        }

        if (guide == null)
        {
            await ctx.ReplyAsync(_loc.T(lang, "GuideNotFound", name));
            return;
        }

        var text = guide.Text.Length > 4000 ? guide.Text[..4000] + "…" : guide.Text;
        var embed = new EmbedBuilder()
            .WithColor(BotStyle.Embed)
            .WithTitle(_loc.T(lang, guide.Role == "killer" ? "GuideTitleKiller" : "GuideTitleSurvivor", guide.Character))
            .WithDescription(text)
            .WithFooter(_loc.T(lang, "GuideFooter", guide.CreatedUtc.ToString("yyyy-MM-dd")))
            .Build();

        await ctx.ReplyAsync(embed: embed);
    }
}
