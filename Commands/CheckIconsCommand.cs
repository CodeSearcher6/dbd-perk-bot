namespace DBDPerkBot.Commands;

public class CheckIconsCommand
{
    private readonly PerkStore _store;

    public CheckIconsCommand(PerkStore store) => _store = store;

    public async Task Execute(IBotContext ctx, string args)
    {
        var missing = _store.SurvivorPerks.Concat(_store.KillerPerks)
            .Where(p => _store.ResolveIcon(p.image) == null)
            .Select(p => $"{p.perk} ({p.image})")
            .ToList();

        if (missing.Count == 0)
        {
            await ctx.ReplyAsync("✅ All perk icons found.");
            return;
        }

        var text = $"⚠️ Missing {missing.Count} icons (try `/admin sync`):\n```\n{string.Join("\n", missing.Take(40))}\n```";
        if (missing.Count > 40)
            text += $"…and {missing.Count - 40} more";

        await ctx.ReplyAsync(text);
    }
}
