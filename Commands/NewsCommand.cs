namespace DBDPerkBot.Commands;

public class NewsCommand
{
    private readonly NewsService _news;
    private readonly UserSettingsService _users;
    private readonly LocaleService _loc;

    public NewsCommand(NewsService news, UserSettingsService users, LocaleService loc)
    {
        _news = news;
        _users = users;
        _loc = loc;
    }

    public async Task Execute(IBotContext ctx, string args)
    {
        var lang = _users.GetLang(ctx.UserId);
        int count = int.TryParse(args, out var c) ? Math.Clamp(c, 1, 10) : 5;

        List<NewsItem> items;
        try
        {
            items = await _news.GetLatestAsync(count);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[NEWS] {ex.Message}");
            await ctx.ReplyAsync(_loc.T(lang, "NewsUnavailable"));
            return;
        }

        if (items.Count == 0)
        {
            await ctx.ReplyAsync(_loc.T(lang, "NewsUnavailable"));
            return;
        }

        await ctx.ReplyAsync(embed: NewsFormatter.ListEmbed(items, _loc.T(lang, "NewsTitle"), _loc.T(lang, "NewsFooter")));
    }
}

public static class NewsFormatter
{
    public static string Icon(string kind) => kind switch
    {
        "patch" => "🛠️",
        "chapter" => "🆕",
        "event" => "🎉",
        _ => "📰",
    };

    public static Embed ListEmbed(List<NewsItem> items, string title, string footer)
    {
        var eb = new EmbedBuilder()
            .WithColor(BotStyle.Embed)
            .WithTitle(title)
            .WithFooter(footer);

        foreach (var n in items)
        {
            var name = $"{Icon(n.Kind)} {n.Title}";
            if (name.Length > 250) name = name[..250];
            eb.AddField(name, $"<t:{n.Date.ToUnixTimeSeconds()}:D> · [Steam]({n.Url})\n{n.Summary}");
        }

        if (items.FirstOrDefault(i => i.ImageUrl != null) is { } withImage)
            eb.WithThumbnailUrl(withImage.ImageUrl);

        return eb.Build();
    }

    /// <summary>Окремий пост про одну новину (для автопосту в канал).</summary>
    public static Embed SingleEmbed(NewsItem n)
    {
        var eb = new EmbedBuilder()
            .WithColor(BotStyle.Embed)
            .WithTitle($"{Icon(n.Kind)} {n.Title}")
            .WithUrl(n.Url)
            .WithDescription(n.Summary)
            .WithTimestamp(n.Date)
            .WithFooter("Dead by Daylight · Steam");

        if (n.ImageUrl != null)
            eb.WithImageUrl(n.ImageUrl);

        return eb.Build();
    }
}
