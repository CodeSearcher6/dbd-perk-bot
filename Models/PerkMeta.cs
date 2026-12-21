namespace DBDPerkBot.Models;

public class PerkMeta
{
    public const string GeneralCharacter = "General";

    public int id { get; set; }
    public string role { get; set; } = "survivor";
    /// <summary>Ім'я персонажа-власника або "General" для загальних перків.</summary>
    public string name { get; set; } = "";
    public string perk { get; set; } = "";
    public string image { get; set; } = "";
    /// <summary>Ролі перка в білді через кому (chase, heal, info...). Див. PerkTagger.</summary>
    public string tags { get; set; } = "";

    /// <summary>Загальний перк (не належить конкретному персонажу).</summary>
    public bool IsGeneral =>
        name.Equals(GeneralCharacter, StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Base Survivor", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Base Killer", StringComparison.OrdinalIgnoreCase);
}
