using DBDPerkBot.Models;

/// <summary>
/// Персонажі й перки, які є в кожного гравця з базовою грою (у dbd.tricky.lol у них немає DLC).
/// Їх не можна позначити як відсутні.
/// </summary>
public static class DbDConstants
{
    public static readonly HashSet<string> BaseSurvivors = new(StringComparer.OrdinalIgnoreCase)
    {
        "Dwight Fairfield", "Meg Thomas", "Claudette Morel", "Jake Park", "Nea Karlsson"
    };

    public static readonly HashSet<string> BaseKillers = new(StringComparer.OrdinalIgnoreCase)
    {
        "The Trapper", "The Wraith", "The Hillbilly", "The Nurse"
    };

    /// <summary>Усі базові персонажі: і вцілілі, і вбивці.</summary>
    public static bool IsBaseCharacter(string name) => BaseSurvivors.Contains(name) || BaseKillers.Contains(name);

    public static readonly HashSet<string> BasePerks = new(StringComparer.OrdinalIgnoreCase)
    {
        // Dwight
        "Bond", "Prove Thyself", "Leader",
        // Meg
        "Quick & Quiet", "Sprint Burst", "Adrenaline",
        // Claudette
        "Empathy", "Botany Knowledge", "Self-Care",
        // Jake
        "Iron Will", "Calm Spirit", "Saboteur",
        // Nea
        "Balanced Landing", "Urban Evasion", "Streetwise",
        // Trapper
        "Unnerving Presence", "Brutal Strength", "Agitation",
        // Wraith
        "Predator", "Bloodhound", "Shadowborn",
        // Hillbilly
        "Enduring", "Lightborn", "Tinkerer",
        // Nurse
        "Stridor", "Thanatophobia", "A Nurse's Calling"
    };
}
