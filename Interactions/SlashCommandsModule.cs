using Discord.Interactions;

namespace DBDPerkBot.Interactions;

/// <summary>
/// Слеш-команди бота. Кожна команда лише відкладає відповідь (Defer) і викликає
/// ту саму логіку, що й стара текстова "!" команда.
/// </summary>
public class SlashCommandsModule : InteractionModuleBase<SocketInteractionContext>
{
    private readonly DpsmCommand _dpsm;
    private readonly ModeCommand _mode;
    private readonly LangCommand _lang;
    private readonly ProfileCommand _profile;
    private readonly HelpCommand _help;
    private readonly DhtcCommand _dhtc;
    private readonly DhtpCommand _dhtp;
    private readonly IHaveCommand _ihave;
    private readonly MissingCommand _missing;
    private readonly ResetPerksCommand _resetPerks;
    private readonly IAmNewbieCommand _newbie;
    private readonly CharacterPerksCommand _charPerks;
    private readonly MetaCommand _meta;
    private readonly ChallengeCommand _challenge;
    private readonly BestBuildCommand _best;
    private readonly PerkCommand _perk;
    private readonly MyBuildsCommand _myBuilds;

    public SlashCommandsModule(
        DpsmCommand dpsm, ModeCommand mode, LangCommand lang, ProfileCommand profile,
        HelpCommand help, DhtcCommand dhtc, DhtpCommand dhtp,
        IHaveCommand ihave, MissingCommand missing, ResetPerksCommand resetPerks,
        IAmNewbieCommand newbie, CharacterPerksCommand charPerks,
        MetaCommand meta, ChallengeCommand challenge, BestBuildCommand best,
        PerkCommand perk, MyBuildsCommand myBuilds)
    {
        _myBuilds = myBuilds;
        _perk = perk;
        _best = best;
        _meta = meta;
        _challenge = challenge;
        _dpsm = dpsm;
        _mode = mode;
        _lang = lang;
        _profile = profile;
        _help = help;
        _dhtc = dhtc;
        _dhtp = dhtp;
        _ihave = ihave;
        _missing = missing;
        _resetPerks = resetPerks;
        _newbie = newbie;
        _charPerks = charPerks;
    }

    private async Task Run(Func<IBotContext, Task> command)
    {
        await DeferAsync();
        await command(new InteractionBotContext(Context.Interaction));
    }

    /// <summary>Особисті команди (профіль, колекція, налаштування): відповідь бачить лише автор.</summary>
    private async Task RunPrivate(Func<IBotContext, Task> command)
    {
        await DeferAsync(ephemeral: true);
        await command(new InteractionBotContext(Context.Interaction, ephemeral: true));
    }

    [Cooldown]
    [SlashCommand("build", "Generate a survivor or killer build")]
    public Task Build(
        [Summary("role"), Choice("Survivor", "survivor"), Choice("Killer", "killer")] string role = "survivor",
        [Summary("killer", "Build around this killer (killer builds only)"), Autocomplete(typeof(KillerAutocomplete))]
        string killer = "")
        => Run(c => _dpsm.Execute(c, role == "killer" ? $"killer {killer}".Trim() : ""));

    [Cooldown]
    [SlashCommand("best", "Best build from the perks you own, with why it works")]
    public Task Best([Summary("role"), Choice("Survivor", "survivor"), Choice("Killer", "killer")] string role = "survivor")
        => Run(c => _best.Execute(c, role));

    [Cooldown]
    [SlashCommand("perk", "Perk info: icon, description, owner and how popular it is")]
    public Task Perk([Summary("name"), Autocomplete(typeof(PerkAutocomplete))] string name)
        => Run(c => _perk.Execute(c, name));

    [SlashCommand("lang", "Show or change the bot language")]
    public Task Lang(
        [Summary("language"), Choice("Українська", "ua"), Choice("English", "en"), Choice("Français", "fr")]
        string language = "")
        => RunPrivate(c => _lang.Execute(c, language));

    [SlashCommand("mode", "Show or change the build mode")]
    public Task Mode(
        [Summary("mode"),
         Choice("random", "random"), Choice("meta", "meta"), Choice("troll", "troll"),
         Choice("streamer", "streamer"), Choice("solo (Otzdarva)", "solo"),
         Choice("for teams (Otzdarva)", "forteams"), Choice("advanced (Otzdarva)", "advanced")]
        string mode = "")
        => RunPrivate(c => _mode.Execute(c, mode));

    [SlashCommand("profile", "Show your profile")]
    public Task Profile() => RunPrivate(c => _profile.Execute(c, ""));

    [SlashCommand("missing", "List the perks you don't have")]
    public Task Missing() => RunPrivate(c => _missing.Execute(c, ""));

    [SlashCommand("ihave", "Add a survivor, killer or perk you own")]
    public Task IHave(
        [Summary("name", "Survivor or perk"), Autocomplete(typeof(SurvivorOrPerkAutocomplete))] string name)
        => RunPrivate(c => _ihave.Execute(c, name));

    [SlashCommand("donthave-perks", "Mark perks from your last build you don't have")]
    public Task DontHavePerks(
        [Summary("positions", "Perk positions from the last build, e.g. 1 3")] string positions)
        => RunPrivate(c => _dhtp.Execute(c, positions));

    [SlashCommand("donthave-survivor", "Mark a survivor or killer you don't have")]
    public Task DontHaveSurvivor(
        [Summary("character", "Survivor or killer"), Autocomplete(typeof(CharacterAutocomplete))] string survivor)
        => RunPrivate(c => _dhtc.Execute(c, survivor));

    [Cooldown]
    [SlashCommand("survivor-perks", "Show a survivor's or killer's perks")]
    public Task SurvivorPerks(
        [Summary("character", "Survivor or killer"), Autocomplete(typeof(CharacterAutocomplete))] string survivor)
        => Run(c => _charPerks.Execute(c, survivor));

    [SlashCommand("newbie", "Set your perks to a fresh account (base survivors only)")]
    public Task Newbie() => RunPrivate(c => _newbie.Execute(c, ""));

    [SlashCommand("resetperks", "Reset your perk lists")]
    public Task ResetPerks() => RunPrivate(c => _resetPerks.Execute(c, ""));

    [Cooldown]
    [SlashCommand("meta", "Community meta: most used perks in popular builds, and what's popular here")]
    public Task Meta(
        [Summary("role"), Choice("Survivor", "survivor"), Choice("Killer", "killer")] string role = "survivor",
        [Summary("killer", "Show builds for this killer"), Autocomplete(typeof(KillerAutocomplete))] string killer = "")
        => Run(c => _meta.Execute(c, role == "killer" || killer.Length > 0 ? $"killer {killer}".Trim() : "survivor"));

    [Cooldown]
    [SlashCommand("challenge", "Build of the week: play a match with it and mark it done")]
    public Task Challenge(
        [Summary("action"), Choice("Show the build", "show"), Choice("I played it!", "done"), Choice("Leaderboard", "top")] string action = "show",
        [Summary("role"), Choice("Survivor", "survivor"), Choice("Killer", "killer")] string role = "survivor")
        => Run(c => _challenge.Execute(c, $"{action} {role}"));

    [SlashCommand("mybuilds", "Your saved builds: list, show or delete")]
    public Task MyBuilds(
        [Summary("action"), Choice("List", "list"), Choice("Show", "show"), Choice("Delete", "delete")] string action = "list",
        [Summary("number", "Build number from the list"), MinValue(1)] int number = 0)
        => action == "show"
            ? Run(c => _myBuilds.Execute(c, $"show {number}"))   // картинку бачать усі
            : RunPrivate(c => _myBuilds.Execute(c, $"{action} {number}"));

    [SlashCommand("help", "Show help")]
    public Task Help() => RunPrivate(c => _help.Execute(c, ""));

}
