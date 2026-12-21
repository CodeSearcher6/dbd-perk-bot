using Discord.Interactions;

namespace DBDPerkBot.Interactions;

// Команди, які можуть бути частиною "Ada Bot Pro". Вони не реєструються автоматично:
// DiscordBot додає їх, лише якщо BotConfig.FeatureOn(...) (див. Pro:Enabled / Pro:Features).

/// <summary>/guide і /guide-refresh — AI-гайди (платні виклики Claude API).</summary>
[DontAutoRegister]
public class GuideModule : InteractionModuleBase<SocketInteractionContext>
{
    private readonly GuideCommand _guide;

    public GuideModule(GuideCommand guide) => _guide = guide;

    [SlashCommand("guide", "AI guide: how to play as / against a character, tips for beginners")]
    public async Task Guide([Summary("character"), Autocomplete(typeof(CharacterAutocomplete))] string character)
    {
        await DeferAsync();
        await _guide.Execute(new InteractionBotContext(Context.Interaction), character);
    }

    [SlashCommand("guide-refresh", "Regenerate the AI guide for a character (e.g. after a patch)")]
    [DefaultMemberPermissions(GuildPermission.Administrator)]
    public async Task GuideRefresh([Summary("character"), Autocomplete(typeof(CharacterAutocomplete))] string character)
    {
        await DeferAsync();
        await _guide.Execute(new InteractionBotContext(Context.Interaction), character, refresh: true);
    }
}

/// <summary>/news — офіційні новини DBD зі Steam.</summary>
[DontAutoRegister]
public class NewsModule : InteractionModuleBase<SocketInteractionContext>
{
    private readonly NewsCommand _news;

    public NewsModule(NewsCommand news) => _news = news;

    [SlashCommand("news", "Latest Dead by Daylight news and patch notes")]
    public async Task News([Summary("count", "How many news (1-10)"), MinValue(1), MaxValue(10)] int count = 5)
    {
        await DeferAsync();
        await _news.Execute(new InteractionBotContext(Context.Interaction), count.ToString());
    }
}
