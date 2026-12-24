using Discord.WebSocket;
using System.Collections.Concurrent;


namespace DBDPerkBot;

public class DpsmCommand
{
    private readonly BuildGenerator _generator;
    private readonly ImageComposer _image;
    private readonly UserSettingsService _users;
    private readonly LocaleService _loc;
    private readonly PerkStore _store;
    private static readonly SemaphoreSlim _buildGate = new(3, 3);
    private static readonly ConcurrentDictionary<ulong, SemaphoreSlim> _userLocks = new();


    public DpsmCommand(BuildGenerator generator, ImageComposer image, UserSettingsService users, LocaleService loc, PerkStore store)
    {
        _store = store;
        _generator = generator;
        _image = image;
        _users = users;
        _loc = loc;
    }

    public async Task Execute(IBotContext ctx, string args)
    {
        // "/build role:killer [killer]" або "!dpsm killer The Nurse"
        if (args.StartsWith("killer", StringComparison.OrdinalIgnoreCase))
        {
            await ExecuteKiller(ctx, args["killer".Length..].Trim());
            return;
        }

        var userId = ctx.UserId;
        var userLock = _userLocks.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
        var lang = _users.GetLang(userId);

        await userLock.WaitAsync();
        await _buildGate.WaitAsync();
        try
        {

            var mode = _users.GetMode(userId);

            await ctx.ReplyAsync(_loc.T(lang, "Generating"));

            var perks = await _generator.Generate(mode, userId);

            var user = _users.GetSettings(userId);
            user.LastRolledPerks = perks.Select(p => p.Name).ToList();
            await _users.SaveAsync(userId);

            var stream = await _image.ComposeAsync(perks, mode);
            stream.Position = 0;

            string text = string.Join(", ", perks.Select(p => p.Name));

            await ctx.ReplyFileAsync(
                stream,
                "build.png",
                $"{_loc.T(lang, "BuildReady")}\n{text}",
                components: BuildButtons.Create(userId, "", perks.Count, lang, _loc)
            );
        }
        finally
        {
            _buildGate.Release();
            userLock.Release();

            if (userLock.CurrentCount == 1)
                _userLocks.TryRemove(userId, out _);
        }
    }

    private async Task ExecuteKiller(IBotContext ctx, string killerQuery)
    {
        var lang = _users.GetLang(ctx.UserId);

        string? killer = null;
        if (!string.IsNullOrWhiteSpace(killerQuery))
        {
            var names = _store.KillerNames.ToList();
            killer = names.FirstOrDefault(n => n.Equals(killerQuery, StringComparison.OrdinalIgnoreCase))
                ?? names.FirstOrDefault(n => n.Contains(killerQuery, StringComparison.OrdinalIgnoreCase));

            if (killer == null)
            {
                await ctx.ReplyAsync(_loc.T(lang, "KillerNotFound"));
                return;
            }
        }

        if (_store.KillerPerks.Count == 0)
        {
            await ctx.ReplyAsync(_loc.T(lang, "KillerNoData"));
            return;
        }

        await _buildGate.WaitAsync();
        try
        {
            var perks = _generator.GenerateKiller(killer, ctx.UserId);

            // щоб /donthave-perks працював і для білдів вбивці
            var user = _users.GetSettings(ctx.UserId);
            user.LastRolledPerks = perks.Select(p => p.Name).ToList();
            await _users.SaveAsync(ctx.UserId);
            var title = killer != null ? $"{killer} Build" : "Random Killer Build";

            var stream = await _image.ComposeCharacterPerksAsync(title, perks);
            stream.Position = 0;

            await ctx.ReplyFileAsync(stream, "killer-build.png",
                $"{_loc.T(lang, "BuildReady")}\n{string.Join(", ", perks.Select(p => p.Name))}",
                components: BuildButtons.Create(ctx.UserId, $"killer {killer}".Trim(), perks.Count, lang, _loc));
        }
        finally
        {
            _buildGate.Release();
        }
    }
}
