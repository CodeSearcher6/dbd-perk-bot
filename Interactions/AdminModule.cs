using Discord.Interactions;

namespace DBDPerkBot.Interactions;

/// <summary>Команди для адміністраторів сервера.</summary>
[Group("admin", "Bot administration")]
[DefaultMemberPermissions(GuildPermission.Administrator)]
public class AdminModule : InteractionModuleBase<SocketInteractionContext>
{
    private readonly CatalogSyncService _sync;
    private readonly CheckIconsCommand _checkIcons;
    private readonly IconPackService _packs;

    private readonly BotConfig _config;
    private readonly UsageMetricsService _metrics;
    private readonly GuideCommand _guide;

    public AdminModule(CatalogSyncService sync, CheckIconsCommand checkIcons, IconPackService packs, BotConfig config,
        UsageMetricsService metrics, GuideCommand guide)
    {
        _guide = guide;
        _metrics = metrics;
        _sync = sync;
        _checkIcons = checkIcons;
        _packs = packs;
        _config = config;
    }

    [SlashCommand("guide-refresh", "Regenerate the AI guide for a character (e.g. after a patch)")]
    public async Task GuideRefresh([Summary("character"), Autocomplete(typeof(CharacterAutocomplete))] string character)
    {
        await DeferAsync();
        await _guide.Execute(new InteractionBotContext(Context.Interaction), character, refresh: true);
    }

    [SlashCommand("iconpack", "Reload the icon pack from the game folder, or import a .zip")]
    public async Task IconPack(
        [Summary("zip", "Icon pack .zip (e.g. downloaded from NightLight). Leave empty to see the current pack")]
        IAttachment? zip = null,
        [Summary("name", "Pack name, e.g. Faery's Galaxy Pack v2")] string? name = null)
    {
        await DeferAsync();

        if (zip == null)
        {
            // Якщо пак береться з папки гри — перечитати його зараз
            if (!string.IsNullOrWhiteSpace(_config.IconPackFolder))
            {
                try
                {
                    var fresh = await _packs.ImportFolderAsync(_config.IconPackFolder, _config.IconPackName);
                    await FollowupAsync(embed: IconPackFormatter.ToEmbed(fresh, imported: true));
                }
                catch (Exception ex)
                {
                    await FollowupAsync($"❌ Could not read icons from `{_config.IconPackFolder}`: {ex.Message}");
                }
                return;
            }

            var current = _packs.Describe();
            await FollowupAsync(embed: IconPackFormatter.ToEmbed(current, imported: false));
            return;
        }

        if (!zip.Filename.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            await FollowupAsync("❌ Attach a .zip file.");
            return;
        }

        try
        {
            var result = await _packs.ImportFromUrlAsync(zip.Url, string.IsNullOrWhiteSpace(name) ? Path.GetFileNameWithoutExtension(zip.Filename) : name);
            await FollowupAsync(embed: IconPackFormatter.ToEmbed(result, imported: true));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ICONPACK] {ex}");
            await FollowupAsync($"❌ Icon pack import failed: {ex.Message}");
        }
    }

    [SlashCommand("iconpack-reset", "Stop using the icon pack and go back to default icons")]
    public async Task IconPackReset()
    {
        await DeferAsync();
        await FollowupAsync(_packs.Remove() ? "♻️ Icon pack removed, default icons are back." : "No icon pack is active.");
    }

    [SlashCommand("sync", "Import new survivors, killers, perks and icons")]
    public async Task Sync()
    {
        await DeferAsync();
        try
        {
            var report = await _sync.SyncAsync();
            await FollowupAsync(embed: SyncReportFormatter.ToEmbed(report));

            // Заодно перечитати пак іконок з папки гри, якщо NightLight його оновив
            var pack = await _packs.RefreshFromSourceFolderAsync(_config.IconPackFolder, _config.IconPackName);
            if (pack != null)
                await FollowupAsync(embed: IconPackFormatter.ToEmbed(pack, imported: true));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SYNC] {ex}");
            await FollowupAsync($"❌ Sync failed: {ex.Message}");
        }
    }

    [SlashCommand("stats", "Bot usage: active players, popular commands and modes")]
    public async Task Stats(
        [Summary("days", "Period in days"), Choice("7 days", 7), Choice("30 days", 30), Choice("90 days", 90)]
        int days = 7)
    {
        await DeferAsync();
        await FollowupAsync(embed: StatsFormatter.ToEmbed(_metrics.GetStats(days)), allowedMentions: AllowedMentions.None);
    }

    [SlashCommand("checkicons", "List perks without an icon")]
    public async Task CheckIcons()
    {
        await DeferAsync();
        await _checkIcons.Execute(new InteractionBotContext(Context.Interaction), "");
    }
}

public static class StatsFormatter
{
    public static Embed ToEmbed(UsageStats s)
    {
        static string Lines<T>(List<(T, int)> items, Func<T, string> label) =>
            items.Count == 0 ? "—" : string.Join("\n", items.Select((x, i) => $"`{i + 1}.` {label(x.Item1)} — **{x.Item2}**"));

        // активність по днях: ▁▂▃▅▇
        const string bars = "▁▂▃▄▅▆▇█";
        int max = s.PerDay.Count == 0 ? 0 : s.PerDay.Max(d => d.Count);
        var spark = max == 0 ? "—" : string.Concat(s.PerDay.Select(d => bars[(int)Math.Round((double)d.Count / max * (bars.Length - 1))]));

        return new EmbedBuilder()
            .WithColor(BotStyle.Embed)
            .WithTitle($"📊 Bot usage — last {s.Days} days")
            .AddField("Commands", $"**{s.TotalCommands}**", inline: true)
            .AddField("Players", $"**{s.UniqueUsers}** (new: {s.NewUsers})", inline: true)
            .AddField("Errors", $"**{s.Failures}**", inline: true)
            .AddField("Activity by day", $"`{spark}`")
            .AddField("Top commands", Lines(s.TopCommands, c => c.StartsWith("!") ? $"`{c}`" : $"`/{c}`"), inline: true)
            .AddField("Most active players", Lines(s.TopUsers, id => $"<@{id}>"), inline: true)
            .AddField("Popular choices", Lines(s.TopDetails, d => d))
            .WithFooter("Only Discord IDs, commands and chosen options are stored — no message text.")
            .Build();
    }
}

public static class IconPackFormatter
{
    public static Embed ToEmbed(IconPackResult? r, bool imported)
    {
        var eb = new EmbedBuilder().WithColor(BotStyle.Embed);

        if (r == null)
            return eb.WithTitle("🖼️ No icon pack")
                .WithDescription("Default icons are used. Set `IconPack:SourceFolder` to the game's Perks icon folder " +
                                 "(where NightLight installs packs), or attach a .zip to `/admin iconpack`.")
                .Build();

        var missing = r.NotInPack.Count == 0
            ? "—"
            : string.Join(", ", r.NotInPack.Take(15)) + (r.NotInPack.Count > 15 ? $" … (+{r.NotInPack.Count - 15})" : "");

        return eb.WithTitle(imported ? $"🖼️ Icon pack imported: {r.Info.Name}" : $"🖼️ Current icon pack: {r.Info.Name}")
            .AddField("Coverage", $"{BotStyle.ProgressBar(r.PerksCovered, r.PerksTotal)} **{r.PerksCovered}** of {r.PerksTotal} perks")
            .AddField("Default icon used for", missing)
            .WithFooter($"{r.Info.Files} files · imported {r.Info.ImportedAtUtc:yyyy-MM-dd HH:mm} UTC" +
                        (r.Info.SourceFolder != null ? " · from game folder" : ""))
            .Build();
    }

    public static string ToText(IconPackResult r) =>
        $"Icon pack '{r.Info.Name}': {r.Info.Files} files, covers {r.PerksCovered} of {r.PerksTotal} perks.\n" +
        $"Default icon used for ({r.NotInPack.Count}): {string.Join(", ", r.NotInPack)}";
}

public static class SyncReportFormatter
{
    public static Embed ToEmbed(CatalogSyncReport r)
    {
        static string List(List<string> items, int max = 15) =>
            items.Count == 0 ? "—" : string.Join(", ", items.Take(max)) + (items.Count > max ? $" … (+{items.Count - max})" : "");

        var eb = new EmbedBuilder()
            .WithColor(BotStyle.Embed)
            .WithTitle(r.HasChanges ? "🍑 Catalog updated" : "🍑 Catalog is up to date")
            .AddField($"🧍 New survivors ({r.NewSurvivors.Count})", List(r.NewSurvivors))
            .AddField($"🔪 New killers ({r.NewKillers.Count})", List(r.NewKillers))
            .AddField($"✨ New perks ({r.NewPerks.Count})", List(r.NewPerks, 10))
            .AddField("🖼️ Icons", $"downloaded: **{r.IconsDownloaded}**, still missing: **{r.IconsMissing.Count}**" +
                (r.IconsMissing.Count > 0 ? $"\n{List(r.IconsMissing, 10)}" : ""))
            .WithFooter($"Survivor perks: {r.TotalSurvivorPerks} · Killer perks: {r.TotalKillerPerks}");

        return eb.Build();
    }

    public static string ToText(CatalogSyncReport r) =>
        $"New survivors ({r.NewSurvivors.Count}): {string.Join(", ", r.NewSurvivors)}\n" +
        $"New killers ({r.NewKillers.Count}): {string.Join(", ", r.NewKillers)}\n" +
        $"New perks ({r.NewPerks.Count}): {string.Join(", ", r.NewPerks)}\n" +
        $"Icons downloaded: {r.IconsDownloaded}, still missing ({r.IconsMissing.Count}): {string.Join(", ", r.IconsMissing)}\n" +
        $"Totals: {r.TotalSurvivorPerks} survivor perks, {r.TotalKillerPerks} killer perks";
}
