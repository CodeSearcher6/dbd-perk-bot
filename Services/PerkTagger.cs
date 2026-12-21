using System.Text.RegularExpressions;

namespace DBDPerkBot.Services;

/// <summary>
/// Грубо визначає "роль" перка в білді за його описом з dbd.tricky.lol:
/// погоня, лікування, генератори, інфо, анти-тунель, стелс, сповільнення тощо.
/// Потрібно для /best: щоб білд покривав різні задачі, а не 4 перки на одне.
/// </summary>
public static class PerkTagger
{
    public const string Exhaustion = "exhaustion";

    private static readonly (string Tag, Regex Rule)[] SurvivorRules =
    {
        (Exhaustion, R(@"gain \{Keyword\.Exhausted\}|causes? .{0,20}\{Keyword\.Exhausted\}")),
        ("chase", R(@"\{Keyword\.(Haste|Endurance|Exhausted)\}|vault|Pallet|\bchase")),
        ("antitunnel", R(@"unhook|\{Keyword\.Endurance\}|Deep Wound")),
        ("heal", R(@"\bheal")),
        ("gens", R(@"\brepair|Generator.{0,40}(progress|faster)|Great Skill Check")),
        ("info", R(@"(you|Survivors|all Survivors|they) (can |also |instantly )?sees?\b[^.]{0,60}Aura|\bsees? (the )?Auras?|reveal")),
        ("stealth", R(@"Scratch Marks|Grunts of Pain|quieter|\{Keyword\.Undetectable\}|cannot see your Aura|Pools of Blood|attempts to see your Aura")),
    };

    private static readonly (string Tag, Regex Rule)[] KillerRules =
    {
        ("slowdown", R(@"regress|loses .{0,30}progress|Generators? .{0,40}blocked|repair.{0,30}slower|heal.{0,30}slower")),
        ("info", R(@"see (the )?Auras?|sees? .{0,40}Aura|Killer Instinct|\breveal")),
        ("chase", R(@"\{Keyword\.(Haste|Exposed|Hindered|Broken|Exhausted|Blindness)\}|Lunge|vault|Pallet|\bchase")),
        ("endgame", R(@"Generators are completed|Exit Gate|Endgame")),
        ("stealth", R(@"\{Keyword\.Undetectable\}|Terror Radius .{0,30}(smaller|reduced|0)")),
    };

    private static readonly Regex EndgameSurvivor = R(@"Exit Gates? (are|is|have been) powered|once the Exit Gates|^\s*When all Generators are completed");

    public static string Tag(string role, string name, string? description, IEnumerable<string>? categories = null)
    {
        var text = Regex.Replace(description ?? "", "<[^>]+>", " ");
        text = Regex.Replace(text, @"\{Tunable[^}]*\}", "N");   // числа-плейсхолдери заважають регуляркам
        var tags = new List<string>();

        foreach (var (tag, rule) in role == "killer" ? KillerRules : SurvivorRules)
            if (rule.IsMatch(text))
                tags.Add(tag);

        // перки вижилих, що працюють лише після відкриття воріт, — це ендгейм, а не погоня/лікування
        if (role == "survivor" && EndgameSurvivor.IsMatch(text))
        {
            tags.RemoveAll(t => t != Exhaustion);
            tags.Add("endgame");
        }

        if (role == "killer" && name.StartsWith("Hex:", StringComparison.OrdinalIgnoreCase))
            tags.Add("hex");

        // запасний варіант — офіційні категорії гри
        if (tags.Count == 0 && categories != null)
            foreach (var c in categories)
            {
                var mapped = c switch
                {
                    "perception" or "tracking" => "info",
                    "safeguard" => "heal",
                    "concealment" => "stealth",
                    "navigation" or "chasing" => "chase",
                    "strategy" or "support" => "gens",
                    "obstruction" => "slowdown",
                    _ => null,
                };
                if (mapped != null && !tags.Contains(mapped))
                    tags.Add(mapped);
            }

        return string.Join(",", tags);
    }

    public static string[] Split(string tags)
        => tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static Regex R(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled);
}
