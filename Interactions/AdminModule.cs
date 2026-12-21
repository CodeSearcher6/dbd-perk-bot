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

    public AdminModule(CatalogSyncService sync, CheckIconsCommand checkIcons, IconPackService packs)
    {
        _sync = sync;
        _checkIcons = checkIcons;
        _packs = packs;
    }

    [SlashCommand("iconpack", "Use a perk icon pack (.zip). A new version replaces the old one")]
    public async Task IconPack(
        [Summary("zip", "Icon pack .zip (e.g. downloaded from NightLight). Leave empty to see the current pack")]
        IAttachment? zip = null,
        [Summary("name", "Pack name, e.g. Faery's Galaxy Pack v2")] string? name = null)
    {
        await DeferAsync();

        if (zip == null)
        {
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
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SYNC] {ex}");
            await FollowupAsync($"❌ Sync failed: {ex.Message}");
        }
    }

    [SlashCommand("checkicons", "List perks without an icon")]
    public async Task CheckIcons()
    {
        await DeferAsync();
        await _checkIcons.Execute(new InteractionBotContext(Context.Interaction), "");
    }
}

public static class IconPackFormatter
{
    public static Embed ToEmbed(IconPackResult? r, bool imported)
    {
        var eb = new EmbedBuilder().WithColor(BotStyle.Embed);

        if (r == null)
            return eb.WithTitle("🖼️ No icon pack")
                .WithDescription("Default icons are used. Attach a .zip to `/admin iconpack` to use a pack.")
                .Build();

        var missing = r.NotInPack.Count == 0
            ? "—"
            : string.Join(", ", r.NotInPack.Take(15)) + (r.NotInPack.Count > 15 ? $" … (+{r.NotInPack.Count - 15})" : "");

        return eb.WithTitle(imported ? $"🖼️ Icon pack imported: {r.Info.Name}" : $"🖼️ Current icon pack: {r.Info.Name}")
            .AddField("Coverage", $"{BotStyle.ProgressBar(r.PerksCovered, r.PerksTotal)} **{r.PerksCovered}** of {r.PerksTotal} perks")
            .AddField("Default icon used for", missing)
            .WithFooter($"{r.Info.Files} files · imported {r.Info.ImportedAtUtc:yyyy-MM-dd HH:mm} UTC")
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
