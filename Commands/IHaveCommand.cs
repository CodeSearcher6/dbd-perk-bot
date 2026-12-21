using Discord.WebSocket;

namespace DBDPerkBot.Commands;

public class IHaveCommand
{
    private readonly UserSettingsService _users;
    private readonly PerkStore _store;
    private readonly LocaleService _loc;

    public IHaveCommand(UserSettingsService users, PerkStore store, LocaleService loc)
    {
        _users = users;
        _store = store;
        _loc = loc;
    }

    public async Task Execute(IBotContext ctx, string args)
    {


        var lang = _users.GetLang(ctx.UserId);

        if (string.IsNullOrWhiteSpace(args))
        {
            await ctx.ReplyAsync(_loc.T(lang, "IHave_Usage"));
            return;
        }

        string query = args.Trim().ToLowerInvariant();
        var user = _users.GetSettings(ctx.UserId);

        // ---------- TRY CHARACTER FIRST (вижилі й вбивці) ----------
        var names = _store.SurvivorNames.Concat(_store.KillerNames).ToList();
        var survivor = names.FirstOrDefault(c => c.Equals(query, StringComparison.OrdinalIgnoreCase))
            ?? names.FirstOrDefault(c => c.ToLower().Contains(query));

        if (survivor != null)
        {
            if (DbDConstants.BaseSurvivors.Contains(survivor))
            {
                await ctx.ReplyAsync(_loc.T(lang, "CantModifyBaseSurvivor"));
                return;
            }

            var perks = _store.SurvivorPerks.Concat(_store.KillerPerks)
                .Where(p => p.name == survivor)
                .Select(p => p.perk)
                .ToList();

            foreach (var p in perks)
            {
                if (!DbDConstants.BasePerks.Contains(p))
                {
                    user.OwnedPerks.Add(p);
                    user.MissingPerks.Remove(p);
                }
            }

            user.OwnedSurvivors.Add(survivor);
            user.MissingSurvivors.Remove(survivor);

            await _users.SaveAsync(ctx.UserId);

            await ctx.ReplyAsync(
                _loc.T(lang, "SurvivorAdded", survivor, perks.Count)
            );
            return;
        }

        // ---------- IF NOT A SURVIVOR → TRY PERK ----------
        var allPerks = _store.SurvivorPerks.Concat(_store.KillerPerks).ToList();
        var perk = allPerks.FirstOrDefault(p => p.perk.Equals(query, StringComparison.OrdinalIgnoreCase))
            ?? allPerks.FirstOrDefault(p => p.perk.ToLower().Contains(query));

        if (perk == null)
        {
            await ctx.ReplyAsync(_loc.T(lang, "Perk_NotFound"));
            return;
        }

        if (DbDConstants.BasePerks.Contains(perk.perk))
        {
            await ctx.ReplyAsync(_loc.T(lang, "CantModifyBasePerk"));
            return;
        }

        user.OwnedPerks.Add(perk.perk);
        user.MissingPerks.Remove(perk.perk);
        await _users.SaveAsync(ctx.UserId);

        await ctx.ReplyAsync(_loc.T(lang, "PerkAdded", perk.perk));
    }
}