namespace DBDPerkBot.Commands;

/// <summary>
/// /best — найкращий білд з ТВОЇХ перків і пояснення, чому він працює.
/// Без AI: дивимось, наскільки часто перк трапляється в білдах Отздарви,
/// які задачі він закриває (погоня, інфо, лікування...) і які перки Отздарва ставить разом.
/// </summary>
public class BestBuildCommand
{
    private static readonly string[] SurvivorCore = { "chase", "info", "heal", "gens", "antitunnel" };
    private static readonly string[] KillerCore = { "slowdown", "info", "chase" };

    private readonly PerkStore _store;
    private readonly ImageComposer _image;
    private readonly UserSettingsService _users;
    private readonly LocaleService _loc;

    public BestBuildCommand(PerkStore store, ImageComposer image, UserSettingsService users, LocaleService loc)
    {
        _store = store;
        _image = image;
        _users = users;
        _loc = loc;
    }

    public async Task Execute(IBotContext ctx, string args)
    {
        var lang = _users.GetLang(ctx.UserId);
        var role = args.Contains("killer", StringComparison.OrdinalIgnoreCase) ? "killer" : "survivor";
        var user = _users.GetSettings(ctx.UserId);

        var all = (role == "killer" ? _store.KillerPerks : _store.SurvivorPerks)
            .GroupBy(p => p.perk).Select(g => g.First()).ToList();
        var (pool, personal) = OwnedPool(all, user, role);

        if (pool.Count < 4)
        {
            await ctx.ReplyAsync(_loc.T(lang, "BestNotEnough", pool.Count));
            return;
        }

        var stats = await OtzStats.LoadAsync(_store, role);
        var build = Pick(pool, stats);

        // щоб /donthave-perks працював і для цього білда
        user.LastRolledPerks = build.Select(p => p.perk).ToList();
        await _users.SaveAsync(ctx.UserId);

        var embed = Explain(build, all, pool, stats, role, lang, personal, ctx.UserName);
        var stream = await _image.ComposeCharacterPerksAsync(
            role == "killer" ? "Your Best Build · Killer" : "Your Best Build · Survivor",
            build.Select(p => new Perk { Name = p.perk, IconPath = p.image }).ToList());
        stream.Position = 0;
        // /best завжди однаковий, тож лише кнопки "Не маю N" — після них можна викликати /best ще раз
        await ctx.ReplyFileAsync(stream, "best.png", embed: embed,
            components: BuildButtons.Create(ctx.UserId, null, build.Count, lang, _loc));
    }

    /// <summary>
    /// Що є в гравця: позначені перки + перки позначених персонажів + загальні, мінус "не маю".
    /// Якщо гравець нічого не позначав — увесь пул (personal = false).
    /// </summary>
    private static (List<PerkMeta> Pool, bool Personal) OwnedPool(List<PerkMeta> all, UserSettings u, string role)
    {
        bool personal = u.OwnedPerks.Count > 0 || (role == "survivor" && u.OwnedSurvivors.Count > 0);
        var pool = all.Where(p => !u.MissingPerks.Contains(p.perk));
        if (personal)
            pool = pool.Where(p => p.IsGeneral || u.OwnedPerks.Contains(p.perk) || u.OwnedSurvivors.Contains(p.name));

        var list = pool.ToList();
        // для вбивці позначені лише перки вижилих — тоді беремо весь пул вбивці
        if (role == "killer" && personal && list.Count(p => !p.IsGeneral) == 0)
            return (all.Where(p => !u.MissingPerks.Contains(p.perk)).ToList(), false);
        return (list, personal);
    }

    /// <summary>Жадібно набираємо 4 перки: популярність + нові задачі + синергія з уже вибраними.</summary>
    internal static List<PerkMeta> Pick(List<PerkMeta> pool, OtzStats stats)
    {
        var chosen = new List<PerkMeta>();
        var covered = new HashSet<string>();

        while (chosen.Count < 4)
        {
            var best = pool
                .Where(p => !chosen.Contains(p))
                .Where(p => !(Tags(p).Contains(PerkTagger.Exhaustion) && covered.Contains(PerkTagger.Exhaustion)))
                .Select(p => (Perk: p, Score:
                    1
                    + 15 * stats.Frequency(p.perk)
                    + 2.5 * Math.Min(2, Tags(p).Count(t => t != PerkTagger.Exhaustion && !covered.Contains(t)))
                    + 2 * chosen.Sum(c => Math.Min(stats.Together(c.perk, p.perk), 3))))
                .OrderByDescending(x => x.Score)
                .ThenBy(x => x.Perk.perk, StringComparer.Ordinal)
                .FirstOrDefault();

            if (best.Perk == null)
                break;
            chosen.Add(best.Perk);
            covered.UnionWith(Tags(best.Perk));
        }
        return chosen;
    }

    private Embed Explain(List<PerkMeta> build, List<PerkMeta> all, List<PerkMeta> pool, OtzStats stats,
        string role, string lang, bool personal, string userName)
    {
        string TagName(string t) => _loc.T(lang, "Tag_" + t);

        var lines = build.Select((p, i) =>
        {
            var tags = Tags(p).Where(t => t != PerkTagger.Exhaustion).Select(TagName).ToList();
            var freq = (int)Math.Round(stats.Frequency(p.perk) * 100);
            var parts = new List<string>();
            if (tags.Count > 0) parts.Add(string.Join(", ", tags));
            if (freq > 0) parts.Add(_loc.T(lang, "BestOtzShare", freq));
            return $"`{i + 1}.` **{p.perk}**" + (parts.Count > 0 ? " — " + string.Join(" · ", parts) : "");
        });

        // Чому це працює
        var why = new List<string>();
        var covered = build.SelectMany(Tags).Where(t => t != PerkTagger.Exhaustion).Distinct().ToList();
        if (covered.Count > 0)
            why.Add(_loc.T(lang, "BestCovers", string.Join(", ", covered.Select(TagName))));

        var pairs = build.SelectMany((a, i) => build.Skip(i + 1).Select(b => (a, b, n: stats.Together(a.perk, b.perk))))
            .Where(x => x.n > 0).OrderByDescending(x => x.n).Take(2);
        foreach (var (a, b, n) in pairs)
            why.Add(_loc.T(lang, "BestPair", a.perk, b.perk, n));

        if (build.Any(p => Tags(p).Contains(PerkTagger.Exhaustion)))
            why.Add(_loc.T(lang, "BestOneExhaustion"));

        // Чого бракує + що докупити
        var missing = new List<string>();
        foreach (var tag in role == "killer" ? KillerCore : SurvivorCore)
        {
            if (covered.Contains(tag)) continue;
            var suggestion = all
                .Where(p => !pool.Contains(p) && Tags(p).Contains(tag))
                .OrderByDescending(p => stats.Frequency(p.perk)).ThenBy(p => p.perk, StringComparer.Ordinal)
                .FirstOrDefault();
            missing.Add(suggestion == null
                ? $"• {TagName(tag)}"
                : _loc.T(lang, "BestTry", TagName(tag), suggestion.perk, suggestion.IsGeneral ? _loc.T(lang, "BestGeneral") : suggestion.name));
        }

        var eb = new EmbedBuilder()
            .WithColor(BotStyle.Embed)
            .WithTitle(_loc.T(lang, "BestTitle", userName))
            .WithDescription(string.Join("\n", lines))
            .WithImageUrl("attachment://best.png")
            .WithFooter(_loc.T(lang, personal ? "BestFooter" : "BestNoOwned"));

        if (why.Count > 0)
            eb.AddField(_loc.T(lang, "BestWhy"), string.Join("\n", why.Select(w => "• " + w)));
        if (missing.Count > 0)
            eb.AddField(_loc.T(lang, "BestMissing"), string.Join("\n", missing.Take(3)));

        return eb.Build();
    }

    private static string[] Tags(PerkMeta p) => PerkTagger.Split(p.tags);
}

/// <summary>Статистика білдів Отздарви: як часто перк трапляється і які перки стоять разом.</summary>
public class OtzStats
{
    private readonly Dictionary<string, int> _count = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string, string), int> _pairs = new();
    private int _builds;

    public static async Task<OtzStats> LoadAsync(PerkStore store, string role)
    {
        var stats = new OtzStats();
        try
        {
            var builds = (await OtzParser.LoadEverythingAsync()).Where(b => b.Role == role);
            foreach (var b in builds)
            {
                // назви з сайту приводимо до написання в каталозі
                var perks = b.Perks.Select(n => store.FindPerk(n)?.perk).OfType<string>().Distinct().ToList();
                if (perks.Count == 0) continue;
                stats._builds++;
                foreach (var p in perks)
                    stats._count[p] = stats._count.GetValueOrDefault(p) + 1;
                foreach (var a in perks)
                    foreach (var c in perks)
                        if (string.CompareOrdinal(a, c) < 0)
                            stats._pairs[(a, c)] = stats._pairs.GetValueOrDefault((a, c)) + 1;
            }
        }
        catch (Exception ex)
        {
            // без Отздарви /best все одно працює — лише за ролями перків
            Console.WriteLine($"[BEST] Otz builds unavailable: {ex.Message}");
        }
        return stats;
    }

    public double Frequency(string perk)
        => _builds == 0 ? 0 : (double)_count.GetValueOrDefault(perk) / _builds;

    public int Together(string a, string b)
        => string.CompareOrdinal(a, b) < 0 ? _pairs.GetValueOrDefault((a, b)) : _pairs.GetValueOrDefault((b, a));
}
