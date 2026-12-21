namespace DBDPerkBot.Commands;

public class ProfileCommand
{
    private readonly UserSettingsService _users;
    private readonly LocaleService _loc;
    private readonly PerkStore _store;

    public ProfileCommand(UserSettingsService users, LocaleService loc, PerkStore store)
    {
        _users = users;
        _loc = loc;
        _store = store;
    }

    public async Task Execute(IBotContext ctx, string args)
    {
        var id = ctx.UserId;
        var lang = _users.GetLang(id);
        var u = _users.GetSettings(id);

        var langDisplay = lang switch
        {
            "ua" => "Українська",
            "fr" => "Français",
            _ => "English"
        };

        // Усі персонажі та перки з бази (без "Base Survivor Perk" — це загальні перки)
        var allSurvivors = _store.SurvivorPerks
            .Select(p => p.name)
            .Where(n => !string.IsNullOrWhiteSpace(n) && !n.Contains("Base Survivor", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var allPerks = _store.SurvivorPerks
            .Select(p => p.perk)
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Доступне = все, що не позначене як відсутнє
        int survivorsAvailable = allSurvivors.Count(s => !u.MissingSurvivors.Contains(s));
        int perksAvailable = allPerks.Count(p => !u.MissingPerks.Contains(p));

        string Progress(int value, int total) =>
            $"{BotStyle.ProgressBar(value, total)} **{(total == 0 ? 0 : value * 100 / total)}%**\n" +
            _loc.T(lang, "ProfileAvailable", value, total);

        var missingSurvivors = u.MissingSurvivors.OrderBy(x => x).Select(x => x.Replace('_', ' ')).ToList();
        string missingText = missingSurvivors.Count == 0
            ? _loc.T(lang, "ProfileNone")
            : string.Join(", ", missingSurvivors.Take(12)) +
              (missingSurvivors.Count > 12 ? " " + _loc.T(lang, "ProfileAndMore", missingSurvivors.Count - 12) : "");

        string lastBuild = u.LastRolledPerks.Count == 0
            ? _loc.T(lang, "ProfileNone")
            : string.Join("\n", u.LastRolledPerks.Select((p, i) => $"`{i + 1}` {p}"));

        bool isFresh = u.MissingPerks.Count == 0 && u.MissingSurvivors.Count == 0 && u.OwnedSurvivors.Count == 0;

        var embed = new EmbedBuilder()
            .WithColor(BotStyle.Embed)
            .WithAuthor(_loc.T(lang, "ProfileTitle", ctx.UserName), ctx.AvatarUrl)
            .WithThumbnailUrl(ctx.AvatarUrl)
            .AddField(_loc.T(lang, "ProfileSurvivors"), Progress(survivorsAvailable, allSurvivors.Count), inline: true)
            .AddField(_loc.T(lang, "ProfilePerks"), Progress(perksAvailable, allPerks.Count), inline: true)
            .AddField(_loc.T(lang, "ProfileSettings"),
                _loc.T(lang, "ProfileSettingsValue", langDisplay, _users.GetMode(id)), inline: true)
            .AddField(_loc.T(lang, "ProfileMissingSurvivorsList"), missingText)
            .AddField(_loc.T(lang, "ProfileLastBuild"), lastBuild)
            .WithFooter(_loc.T(lang, isFresh ? "ProfileTipNew" : "ProfileTip"));

        await ctx.ReplyAsync(embed: embed.Build());
    }
}
