namespace DBDPerkBot.Services;

/// <summary>
/// Колекція гравця: які вижилі/вбивці в нього є. Спільна логіка для /ihave, /donthave-survivor
/// і меню з галочками /collection.
/// </summary>
public class CollectionService
{
    /// <summary>Discord дозволяє не більше 25 пунктів в одному меню.</summary>
    public const int MenuSize = 25;

    private readonly PerkStore _store;

    public CollectionService(PerkStore store) => _store = store;

    /// <summary>Персонажі, яких можна відмічати (без базових вижилих — вони є в усіх), за алфавітом.</summary>
    public List<string> Characters(string role)
        => (role == "killer" ? _store.KillerNames : _store.SurvivorNames)
            .Where(n => !DbDConstants.IsBaseCharacter(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>
    /// Розбиває персонажів на меню порівну (51 → 17/17/17), щоб не було меню з одним пунктом.
    /// </summary>
    public List<List<string>> Menus(string role)
    {
        var all = Characters(role);
        if (all.Count == 0) return new();
        int count = (all.Count + MenuSize - 1) / MenuSize;
        int size = (all.Count + count - 1) / count;
        return all.Chunk(size).Select(c => c.ToList()).ToList();
    }

    private IEnumerable<PerkMeta> PerksOf(string character)
        => _store.SurvivorPerks.Concat(_store.KillerPerks).Where(p => p.name == character);

    /// <summary>Позначити персонажа і всі його перки як наявні. Повертає кількість перків.</summary>
    public int MarkOwned(UserSettings u, string character)
    {
        var perks = PerksOf(character).Select(p => p.perk).ToList();
        foreach (var p in perks.Where(p => !_store.IsAlwaysOwned(p)))
        {
            u.OwnedPerks.Add(p);
            u.MissingPerks.Remove(p);
        }
        u.OwnedSurvivors.Add(character);
        u.MissingSurvivors.Remove(character);
        return perks.Count;
    }

    /// <summary>Позначити персонажа і його унікальні перки як відсутні. Повертає кількість перків.</summary>
    public int MarkMissing(UserSettings u, string character)
    {
        var perks = PerksOf(character).Where(p => !p.IsGeneral).Select(p => p.perk).ToList();
        foreach (var p in perks.Where(p => !_store.IsAlwaysOwned(p)))
        {
            u.MissingPerks.Add(p);
            u.OwnedPerks.Remove(p);
        }
        u.MissingSurvivors.Add(character);
        u.OwnedSurvivors.Remove(character);
        return perks.Count;
    }

    /// <summary>
    /// Застосувати вибір з одного меню: відмічені — є, решта з цього меню — немає.
    /// Повертає (скільки є, скільки всього в меню).
    /// </summary>
    public (int Owned, int Total) ApplyMenu(UserSettings u, string role, int menuIndex, IEnumerable<string> selected)
    {
        var menus = Menus(role);
        if (menuIndex < 0 || menuIndex >= menus.Count)
            return (0, 0);

        var chosen = selected.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var name in menus[menuIndex])
        {
            if (chosen.Contains(name)) MarkOwned(u, name);
            else MarkMissing(u, name);
        }
        return (menus[menuIndex].Count(chosen.Contains), menus[menuIndex].Count);
    }
}
