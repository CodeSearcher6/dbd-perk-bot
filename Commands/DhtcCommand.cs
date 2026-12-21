using DBDPerkBot.Commands;
using Discord.WebSocket;
using DBDPerkBot;

namespace DBDPerkBot.Commands;

public class DhtcCommand
{
    private readonly UserSettingsService _users;
    private readonly PerkStore _store;
    private readonly LocaleService _loc;


    public DhtcCommand(UserSettingsService users, PerkStore store, LocaleService loc)
    {
        _users = users;
        _loc = loc;
        _store = store;
    }
    public async Task Execute(IBotContext ctx, string args)
    {

        var lang = _users.GetLang(ctx.UserId);

        if (string.IsNullOrWhiteSpace(args))
        {
            await ctx.ReplyAsync(_loc.T(lang, "Dhtc_Usage"));
            return;
        }

        // Регістр і точне написання не важливі
        var query = args.Trim();
        var names = _store.SurvivorNames.Concat(_store.KillerNames).ToList();
        string name = names.FirstOrDefault(n => n.Equals(query, StringComparison.OrdinalIgnoreCase))
            ?? names.FirstOrDefault(n => n.Contains(query, StringComparison.OrdinalIgnoreCase))
            ?? query;
        var user = _users.GetSettings(ctx.UserId);

        // базовий сурв — не можна
        if (DbDConstants.BaseSurvivors.Contains(name))
        {
            await ctx.ReplyAsync(_loc.T(lang, "Dhtc_constSurv"));
            return;
        }

        var perks = _store.SurvivorPerks.Concat(_store.KillerPerks)
            .Where(p => !p.IsGeneral && p.name == name)
            .Select(p => p.perk)
            .ToList();

        if (perks.Count == 0)
        {
            await ctx.ReplyAsync(_loc.T(lang, "Dhtc_NotFound"));
            return;
        }

        foreach (var perk in perks)
        {
            if (DbDConstants.BasePerks.Contains(perk)) continue;
            user.MissingPerks.Add(perk);
            user.OwnedPerks.Remove(perk);
        }

        user.MissingSurvivors.Add(name);
        user.OwnedSurvivors.Remove(name);

        await _users.SaveAsync(ctx.UserId);

        var msgText = _loc.T(lang, "Dhtc_Success")
        .Replace("{name}", name)
        .Replace("{perks.Count}", perks.Count.ToString());

        await ctx.ReplyAsync(msgText);
    }
}
