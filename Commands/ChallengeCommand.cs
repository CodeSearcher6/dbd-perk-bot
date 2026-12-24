namespace DBDPerkBot.Commands;

/// <summary>
/// /challenge — білд тижня. Аргументи (для "!challenge" теж):
///   [survivor|killer]        показати білд
///   done [survivor|killer]   відмітити, що зіграв з ним матч
///   top                      таблиця лідерів
/// </summary>
public class ChallengeCommand
{
    private readonly ChallengeService _challenges;
    private readonly ImageComposer _image;
    private readonly UserSettingsService _users;
    private readonly LocaleService _loc;

    public ChallengeCommand(ChallengeService challenges, ImageComposer image, UserSettingsService users, LocaleService loc)
    {
        _challenges = challenges;
        _image = image;
        _users = users;
        _loc = loc;
    }

    public async Task Execute(IBotContext ctx, string args)
    {
        var lang = _users.GetLang(ctx.UserId);
        var words = args.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var role = words.Contains("killer") ? "killer" : "survivor";
        var challenge = _challenges.Current();

        if (words.Contains("top"))
        {
            await ctx.ReplyAsync(embed: LeaderboardEmbed(lang));
            return;
        }

        if (words.Contains("done"))
        {
            var added = _challenges.MarkDone(ctx.UserId, challenge.Week, role);
            var total = _challenges.CountDone(challenge.Week, role);
            await ctx.ReplyAsync(_loc.T(lang, added ? "ChallengeDone" : "ChallengeAlreadyDone", total));
            return;
        }

        var (stream, embed) = await RenderAsync(challenge, role, lang);
        await ctx.ReplyFileAsync(stream, "challenge.png", embed: embed);
    }

    /// <summary>Картинка + embed білда тижня. Використовується і для автопосту.</summary>
    public async Task<(Stream Stream, Embed Embed)> RenderAsync(WeeklyChallenge challenge, string role, string lang)
    {
        var perks = challenge.For(role);
        var title = role == "killer" ? "Build of the Week · Killer" : "Build of the Week · Survivor";
        var stream = await _image.ComposeCharacterPerksAsync(title, perks);
        stream.Position = 0;

        var ends = ChallengeService.WeekEndsUtc(DateTime.UtcNow);
        var embed = new EmbedBuilder()
            .WithColor(BotStyle.Embed)
            .WithTitle(_loc.T(lang, role == "killer" ? "ChallengeTitleKiller" : "ChallengeTitleSurvivor"))
            .WithDescription(string.Join("\n", perks.Select((p, i) => $"`{i + 1}.` **{p.Name}**")))
            .AddField(_loc.T(lang, "ChallengeTwistTitle"), _loc.T(lang, $"ChallengeTwist{challenge.Twist}"))
            .AddField(_loc.T(lang, "ChallengeHowTitle"), _loc.T(lang, "ChallengeHow", role == "killer" ? " role:Killer" : ""))
            .AddField(_loc.T(lang, "ChallengeProgressTitle"),
                _loc.T(lang, "ChallengeProgress", _challenges.CountDone(challenge.Week, role), $"<t:{new DateTimeOffset(ends).ToUnixTimeSeconds()}:R>"))
            .WithImageUrl("attachment://challenge.png")
            .WithFooter(challenge.Week)
            .Build();

        return (stream, embed);
    }

    private Embed LeaderboardEmbed(string lang)
    {
        var top = _challenges.Leaderboard();
        var medals = new[] { "🥇", "🥈", "🥉" };
        var text = top.Count == 0
            ? _loc.T(lang, "ChallengeTopEmpty")
            : string.Join("\n", top.Select((x, i) => $"{(i < 3 ? medals[i] : $"`{i + 1}.`")} <@{x.UserId}> — {x.Count}"));

        return new EmbedBuilder()
            .WithColor(BotStyle.Embed)
            .WithTitle(_loc.T(lang, "ChallengeTopTitle"))
            .WithDescription(text)
            .Build();
    }
}
