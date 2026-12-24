namespace DBDPerkBot.Commands;

/// <summary>
/// /mybuilds — збережені білди. Аргументи (для "!mybuilds" теж):
///   (порожньо)   список
///   show N       показати картинку білда N (і зробити його "останнім" для /donthave-perks)
///   delete N     видалити білд N
/// </summary>
public class MyBuildsCommand
{
    private readonly SavedBuildsService _saved;
    private readonly PerkStore _store;
    private readonly ImageComposer _image;
    private readonly UserSettingsService _users;
    private readonly LocaleService _loc;

    public MyBuildsCommand(SavedBuildsService saved, PerkStore store, ImageComposer image, UserSettingsService users, LocaleService loc)
    {
        _saved = saved;
        _store = store;
        _image = image;
        _users = users;
        _loc = loc;
    }

    public async Task Execute(IBotContext ctx, string args)
    {
        var lang = _users.GetLang(ctx.UserId);
        var words = args.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var action = words.FirstOrDefault()?.ToLowerInvariant() ?? "list";
        int number = words.Length > 1 && int.TryParse(words[1], out var n) ? n : 0;

        if (action == "delete")
        {
            await ctx.ReplyAsync(_loc.T(lang, _saved.Delete(ctx.UserId, number) ? "MyBuildsDeleted" : "MyBuildsNotFound", number));
            return;
        }

        if (action == "show")
        {
            var build = _saved.Get(ctx.UserId, number);
            if (build == null)
            {
                await ctx.ReplyAsync(_loc.T(lang, "MyBuildsNotFound", number));
                return;
            }

            var perks = build.Perks.Select(name => new Perk
            {
                Name = name,
                IconPath = _store.FindPerk(name)?.image ?? name,
            }).ToList();

            var user = _users.GetSettings(ctx.UserId);
            user.LastRolledPerks = build.Perks.ToList();
            await _users.SaveAsync(ctx.UserId);

            var stream = await _image.ComposeCharacterPerksAsync($"Saved Build #{number}", perks);
            stream.Position = 0;
            await ctx.ReplyFileAsync(stream, "saved-build.png", string.Join(", ", build.Perks),
                components: BuildButtons.Create(ctx.UserId, null, perks.Count, lang, _loc, save: false));
            return;
        }

        var list = _saved.List(ctx.UserId);
        var text = list.Count == 0
            ? _loc.T(lang, "MyBuildsEmpty")
            : string.Join("\n", list.Select((b, i) =>
                $"`{i + 1}.` {(b.Role == "killer" ? "🔪" : "🏃")} {string.Join(", ", b.Perks)}"));

        await ctx.ReplyAsync(embed: new EmbedBuilder()
            .WithColor(BotStyle.Embed)
            .WithTitle(_loc.T(lang, "MyBuildsTitle", list.Count, SavedBuildsService.MaxPerUser))
            .WithDescription(text)
            .WithFooter(_loc.T(lang, "MyBuildsFooter"))
            .Build());
    }
}
