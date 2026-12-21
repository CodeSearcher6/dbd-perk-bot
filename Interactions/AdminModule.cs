using Discord.Interactions;

namespace DBDPerkBot.Interactions;

/// <summary>Команди для адміністраторів сервера.</summary>
[Group("admin", "Bot administration")]
[DefaultMemberPermissions(GuildPermission.Administrator)]
public class AdminModule : InteractionModuleBase<SocketInteractionContext>
{
    private readonly CatalogSyncService _sync;
    private readonly CheckIconsCommand _checkIcons;

    public AdminModule(CatalogSyncService sync, CheckIconsCommand checkIcons)
    {
        _sync = sync;
        _checkIcons = checkIcons;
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
