using Discord.Interactions;

namespace DBDPerkBot.Interactions;

/// <summary>/collection — меню з галочками, щоб швидко відмітити всіх своїх персонажів.</summary>
public class CollectionModule : InteractionModuleBase<SocketInteractionContext>
{
    private const int MaxMenus = 5; // ліміт рядків у повідомленні Discord

    private readonly CollectionService _collection;
    private readonly UserSettingsService _users;
    private readonly LocaleService _loc;

    public CollectionModule(CollectionService collection, UserSettingsService users, LocaleService loc)
    {
        _collection = collection;
        _users = users;
        _loc = loc;
    }

    [SlashCommand("collection", "Tick all the survivors or killers you own")]
    public async Task Collection([Summary("role"), Choice("Survivor", "survivor"), Choice("Killer", "killer")] string role = "survivor")
    {
        var lang = _users.GetLang(Context.User.Id);
        var u = _users.GetSettings(Context.User.Id);
        var menus = _collection.Menus(role);

        var components = new ComponentBuilder();
        for (int i = 0; i < Math.Min(menus.Count, MaxMenus); i++)
        {
            var names = menus[i];
            var menu = new SelectMenuBuilder()
                .WithCustomId($"col:{role}:{i}")
                .WithPlaceholder($"{names[0]} … {names[^1]}")
                .WithMinValues(0)
                .WithMaxValues(names.Count);
            foreach (var name in names)
                menu.AddOption(name, name, isDefault: u.OwnedSurvivors.Contains(name));
            components.WithSelectMenu(menu, row: i);
        }

        // ephemeral: меню бачить і змінює лише той, хто його відкрив
        await RespondAsync(_loc.T(lang, role == "killer" ? "CollectionIntroKiller" : "CollectionIntroSurvivor"),
            components: components.Build(), ephemeral: true);
    }

    [ComponentInteraction("col:*:*")]
    public async Task Select(string role, string menu, string[] selected)
    {
        var lang = _users.GetLang(Context.User.Id);
        var u = _users.GetSettings(Context.User.Id);
        var (owned, total) = _collection.ApplyMenu(u, role, int.TryParse(menu, out var i) ? i : -1, selected);
        await _users.SaveAsync(Context.User.Id);

        await RespondAsync(_loc.T(lang, "CollectionSaved", owned, total), ephemeral: true);
    }
}

/// <summary>Кнопки під білдом: "🔄 Ще раз" і "Не маю N".</summary>
public class BuildButtonsModule : InteractionModuleBase<SocketInteractionContext>
{
    private readonly DpsmCommand _dpsm;
    private readonly DhtpCommand _dhtp;
    private readonly UserSettingsService _users;
    private readonly LocaleService _loc;
    private readonly SavedBuildsService _saved;

    public BuildButtonsModule(DpsmCommand dpsm, DhtpCommand dhtp, UserSettingsService users, LocaleService loc,
        SavedBuildsService saved)
    {
        _saved = saved;
        _dpsm = dpsm;
        _dhtp = dhtp;
        _users = users;
        _loc = loc;
    }

    // "Ще раз" може натиснути будь-хто — отримає власний новий білд з тими ж параметрами
    [Cooldown]
    [ComponentInteraction("ba:*:*")]
    public async Task Again(string owner, string args)
    {
        await DeferAsync();
        await _dpsm.Execute(new InteractionBotContext(Context.Interaction), BuildButtons.DecodeArgs(args));
    }

    // "💾 Зберегти" — лише автор: зберігає його останній білд (той, під яким кнопка)
    [ComponentInteraction("bs:*")]
    public async Task Save(string owner)
    {
        var lang = _users.GetLang(Context.User.Id);
        if (Context.User.Id.ToString() != owner)
        {
            await RespondAsync(_loc.T(lang, "NotYourBuild"), ephemeral: true);
            return;
        }

        var result = _saved.Save(Context.User.Id, _users.GetSettings(Context.User.Id).LastRolledPerks);
        await RespondAsync(_loc.T(lang, "Save" + result, SavedBuildsService.MaxPerUser), ephemeral: true);
    }

    // "Не маю N" — лише автор білда: номер стосується саме його останнього білда
    [ComponentInteraction("bm:*:*")]
    public async Task Missing(string owner, string position)
    {
        if (Context.User.Id.ToString() != owner)
        {
            await RespondAsync(_loc.T(_users.GetLang(Context.User.Id), "NotYourBuild"), ephemeral: true);
            return;
        }

        await DeferAsync(ephemeral: true);
        await _dhtp.Execute(new InteractionBotContext(Context.Interaction, ephemeral: true), position);
    }
}
