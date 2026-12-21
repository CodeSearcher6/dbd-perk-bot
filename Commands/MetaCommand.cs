namespace DBDPerkBot.Commands;

/// <summary>
/// /meta — комʼюніті-мета: найчастіші перки в білдах Отздарви, приклади білдів
/// і що популярне саме на нашому сервері (з метрик).
/// </summary>
public class MetaCommand
{
    private const int ServerDays = 30;

    private readonly PerkStore _store;
    private readonly ImageComposer _image;
    private readonly UserSettingsService _users;
    private readonly LocaleService _loc;
    private readonly UsageMetricsService _metrics;

    public MetaCommand(PerkStore store, ImageComposer image, UserSettingsService users, LocaleService loc, UsageMetricsService metrics)
    {
        _store = store;
        _image = image;
        _users = users;
        _loc = loc;
        _metrics = metrics;
    }

    public async Task Execute(IBotContext ctx, string args)
    {
        var lang = _users.GetLang(ctx.UserId);
        var parts = args.Trim();
        bool killerRole = parts.StartsWith("killer", StringComparison.OrdinalIgnoreCase);
        var killerQuery = killerRole ? parts["killer".Length..].Trim() : "";

        List<OtzParser.OtzBuild> builds;
        try
        {
            builds = await OtzParser.LoadEverythingAsync();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[META] {ex.Message}");
            await ctx.ReplyAsync(_loc.T(lang, "MetaUnavailable"));
            return;
        }

        if (killerRole && killerQuery.Length > 0)
            await KillerBuilds(ctx, lang, builds, killerQuery);
        else
            await Overview(ctx, lang, builds, killerRole ? "killer" : "survivor");
    }

    private async Task Overview(IBotContext ctx, string lang, List<OtzParser.OtzBuild> builds, string role)
    {
        var roleBuilds = builds.Where(b => b.Role == role).ToList();
        if (roleBuilds.Count == 0)
        {
            await ctx.ReplyAsync(_loc.T(lang, "MetaUnavailable"));
            return;
        }

        // Частота перків у білдах — простий показник комʼюніті-мети
        var top = roleBuilds
            .SelectMany(b => b.Perks.Distinct())
            .GroupBy(p => _store.FindPerk(p)?.perk ?? p)
            .Select(g => (Perk: g.Key, Count: g.Count()))
            .OrderByDescending(x => x.Count)
            .ThenBy(x => x.Perk)
            .ToList();

        var metaPerks = top.Take(4).Select(x => ToPerk(x.Perk)).ToList();

        var embed = new EmbedBuilder()
            .WithColor(BotStyle.Embed)
            .WithTitle(_loc.T(lang, role == "killer" ? "MetaTitleKiller" : "MetaTitleSurvivor"))
            .WithDescription(_loc.T(lang, "MetaDesc", roleBuilds.Count))
            .AddField(_loc.T(lang, "MetaTopPerks"),
                string.Join("\n", top.Take(8).Select((x, i) => $"`{i + 1}.` {x.Perk} — {x.Count * 100 / roleBuilds.Count}%")))
            .WithImageUrl("attachment://meta.png")
            .WithFooter(_loc.T(lang, "MetaFooter"));

        if (role == "survivor")
        {
            // По одному білду з кожного розділу Отздарви
            var samples = roleBuilds.GroupBy(b => b.Section).Select(g => g.First()).Take(3);
            embed.AddField(_loc.T(lang, "MetaOtzBuilds"),
                string.Join("\n", samples.Select(b => $"**{b.Section} · {b.BuildName}**: {string.Join(", ", b.Perks)}")));

            embed.AddField(_loc.T(lang, "MetaServer"), ServerBlock(lang,
                ("survivor-perks", "survivor"), ("ihave", "name")));
        }
        else
        {
            embed.AddField(_loc.T(lang, "MetaServer"), ServerBlock(lang, ("build", "killer"), ("meta", "killer")));
        }

        var stream = await _image.ComposeCharacterPerksAsync(role == "killer" ? "Community Meta · Killer" : "Community Meta · Survivor", metaPerks);
        stream.Position = 0;
        await ctx.ReplyFileAsync(stream, "meta.png", embed: embed.Build());
    }

    private async Task KillerBuilds(IBotContext ctx, string lang, List<OtzParser.OtzBuild> builds, string query)
    {
        var killerBuilds = builds
            .Where(b => b.Role == "killer" && b.Section.Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (killerBuilds.Count == 0)
        {
            await ctx.ReplyAsync(_loc.T(lang, "KillerNotFound"));
            return;
        }

        var killer = killerBuilds[0].Section;
        var first = killerBuilds[0];

        var embed = new EmbedBuilder()
            .WithColor(BotStyle.Embed)
            .WithTitle(_loc.T(lang, "MetaKillerBuilds", killer))
            .WithDescription(string.Join("\n\n", killerBuilds.Select(b => $"**{b.BuildName}**\n{string.Join(" · ", b.Perks)}")))
            .WithImageUrl("attachment://meta.png")
            .WithFooter(_loc.T(lang, "MetaFooter"));

        var stream = await _image.ComposeCharacterPerksAsync($"{killer} · {first.BuildName}", first.Perks.Select(ToPerk).ToList());
        stream.Position = 0;
        await ctx.ReplyFileAsync(stream, "meta.png", embed: embed.Build());
    }

    /// <summary>Що найчастіше вибирають на нашому сервері за 30 днів.</summary>
    private string ServerBlock(string lang, params (string Command, string Option)[] sources)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (command, option) in sources)
            foreach (var (value, count) in _metrics.TopOptionValues(command, option, ServerDays, 10))
                counts[value] = counts.GetValueOrDefault(value) + count;

        if (counts.Count == 0)
            return _loc.T(lang, "MetaServerEmpty");

        return string.Join("\n", counts.OrderByDescending(x => x.Value).Take(5)
            .Select((x, i) => $"`{i + 1}.` {x.Key} — {x.Value}"));
    }

    private Perk ToPerk(string name)
    {
        var meta = _store.FindPerk(name);
        // перка може ще не бути в каталозі (новий) — тоді шукаємо іконку за назвою
        return new Perk { Name = meta?.perk ?? name, IconPath = meta?.image ?? name };
    }
}
