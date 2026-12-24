namespace DBDPerkBot.Commands;

/// <summary>/perk &lt;назва&gt; — іконка, опис, чий перк, його ролі й популярність у білдах Отздарви.</summary>
public class PerkCommand
{
    private readonly PerkStore _store;
    private readonly PerkInfoService _info;
    private readonly UserSettingsService _users;
    private readonly LocaleService _loc;

    public PerkCommand(PerkStore store, PerkInfoService info, UserSettingsService users, LocaleService loc)
    {
        _store = store;
        _info = info;
        _users = users;
        _loc = loc;
    }

    public async Task Execute(IBotContext ctx, string args)
    {
        var lang = _users.GetLang(ctx.UserId);
        if (string.IsNullOrWhiteSpace(args))
        {
            await ctx.ReplyAsync(_loc.T(lang, "PerkUsage"));
            return;
        }

        var perk = _store.FindPerk(args.Trim());
        if (perk == null)
        {
            await ctx.ReplyAsync(_loc.T(lang, "Perk_NotFound"));
            return;
        }

        string? description = null;
        try { description = await _info.DescriptionAsync(perk.perk); }
        catch (Exception ex) { Console.WriteLine($"[PERK] description unavailable: {ex.Message}"); }

        var stats = await OtzStats.LoadAsync(_store, perk.role);
        var share = (int)Math.Round(stats.Frequency(perk.perk) * 100);
        var tags = PerkTagger.Split(perk.tags).Where(t => t != PerkTagger.Exhaustion).Select(t => _loc.T(lang, "Tag_" + t)).ToList();
        var user = _users.GetSettings(ctx.UserId);
        var status = perk.IsGeneral || _store.IsAlwaysOwned(perk.perk) || user.OwnedPerks.Contains(perk.perk) ? "PerkStatusOwned"
            : user.MissingPerks.Contains(perk.perk) ? "PerkStatusMissing" : "PerkStatusUnknown";

        var embed = new EmbedBuilder()
            .WithColor(BotStyle.Embed)
            .WithTitle(perk.perk)
            .WithDescription(description ?? _loc.T(lang, "PerkNoDescription"))
            .AddField(_loc.T(lang, "PerkOwner"), perk.IsGeneral
                ? _loc.T(lang, "BestGeneral")
                : $"{perk.name} ({_loc.T(lang, perk.role == "killer" ? "PerkRoleKiller" : "PerkRoleSurvivor")})", inline: true)
            .AddField(_loc.T(lang, "PerkYou"), _loc.T(lang, status), inline: true);
        if (tags.Count > 0)
            embed.AddField(_loc.T(lang, "PerkRoles"), string.Join(", ", tags), inline: true);
        if (share > 0)
            embed.AddField(_loc.T(lang, "PerkOtz"), _loc.T(lang, "BestOtzShare", share), inline: true);

        var iconPath = _store.ResolveIcon(perk.image);
        if (iconPath != null && File.Exists(iconPath))
        {
            embed.WithThumbnailUrl("attachment://perk.png");
            await using var stream = new MemoryStream(await File.ReadAllBytesAsync(iconPath));
            await ctx.ReplyFileAsync(stream, "perk.png", embed: embed.Build());
        }
        else
        {
            await ctx.ReplyAsync(embed: embed.Build());
        }
    }
}
