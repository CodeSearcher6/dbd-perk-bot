using Discord.Interactions;
using Microsoft.Extensions.DependencyInjection;

namespace DBDPerkBot.Interactions;

/// <summary>Спільна логіка підказок: шукає за входженням, спершу ті, що починаються з введеного.</summary>
internal static class Suggest
{
    public static AutocompletionResult From(IAutocompleteInteraction interaction, IEnumerable<string> source)
    {
        var input = (interaction.Data.Current.Value as string ?? string.Empty).Trim();

        var results = source
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(x => input.Length == 0 || x.Contains(input, StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => x.StartsWith(input, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(x => x, StringComparer.OrdinalIgnoreCase)
            .Take(25) // ліміт Discord
            .Select(x => new AutocompleteResult(x, x));

        return AutocompletionResult.FromSuccess(results);
    }
}

/// <summary>Підказки імен вижилих.</summary>
public class SurvivorAutocomplete : AutocompleteHandler
{
    public override Task<AutocompletionResult> GenerateSuggestionsAsync(
        IInteractionContext context, IAutocompleteInteraction autocompleteInteraction,
        IParameterInfo parameter, IServiceProvider services)
    {
        var store = services.GetRequiredService<PerkStore>();
        return Task.FromResult(Suggest.From(autocompleteInteraction, store.SurvivorNames));
    }
}

/// <summary>Підказки імен вбивць.</summary>
public class KillerAutocomplete : AutocompleteHandler
{
    public override Task<AutocompletionResult> GenerateSuggestionsAsync(
        IInteractionContext context, IAutocompleteInteraction autocompleteInteraction,
        IParameterInfo parameter, IServiceProvider services)
    {
        var store = services.GetRequiredService<PerkStore>();
        return Task.FromResult(Suggest.From(autocompleteInteraction, store.KillerNames));
    }
}

/// <summary>Підказки і вижилих, і перків (для /ihave).</summary>
public class SurvivorOrPerkAutocomplete : AutocompleteHandler
{
    public override Task<AutocompletionResult> GenerateSuggestionsAsync(
        IInteractionContext context, IAutocompleteInteraction autocompleteInteraction,
        IParameterInfo parameter, IServiceProvider services)
    {
        var store = services.GetRequiredService<PerkStore>();
        var names = store.SurvivorNames.Concat(store.KillerNames)
            .Concat(store.SurvivorPerks.Select(p => p.perk))
            .Concat(store.KillerPerks.Select(p => p.perk));
        return Task.FromResult(Suggest.From(autocompleteInteraction, names));
    }
}

/// <summary>Підказки і вижилих, і вбивць (для /guide).</summary>
public class CharacterAutocomplete : AutocompleteHandler
{
    public override Task<AutocompletionResult> GenerateSuggestionsAsync(
        IInteractionContext context, IAutocompleteInteraction autocompleteInteraction,
        IParameterInfo parameter, IServiceProvider services)
    {
        var store = services.GetRequiredService<PerkStore>();
        return Task.FromResult(Suggest.From(autocompleteInteraction, store.SurvivorNames.Concat(store.KillerNames)));
    }
}

/// <summary>Підказки всіх перків (для /perk).</summary>
public class PerkAutocomplete : AutocompleteHandler
{
    public override Task<AutocompletionResult> GenerateSuggestionsAsync(
        IInteractionContext context, IAutocompleteInteraction autocompleteInteraction,
        IParameterInfo parameter, IServiceProvider services)
    {
        var store = services.GetRequiredService<PerkStore>();
        return Task.FromResult(Suggest.From(autocompleteInteraction,
            store.SurvivorPerks.Concat(store.KillerPerks).Select(p => p.perk)));
    }
}
