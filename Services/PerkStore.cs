using System.Text.Json;
using DBDPerkBot.Models;
using Microsoft.Data.Sqlite;

namespace DBDPerkBot.Services;

/// <summary>
/// Каталог персонажів і перків. Живе в базі (catalog_*), оновлюється командою sync.
/// При першому запуску заповнюється з assets/perks_meta.json.
/// Іконки шукаються в assets/Perks і в папці завантажених іконок (Paths:Icons).
/// </summary>
public class PerkStore
{
    private readonly BotDatabase _db;
    private readonly string[] _defaultIconDirs;
    private volatile Snapshot _snap = new(new(), new(), new(StringComparer.OrdinalIgnoreCase), new(StringComparer.OrdinalIgnoreCase));

    private sealed record Snapshot(
        List<PerkMeta> Survivor,
        List<PerkMeta> Killer,
        Dictionary<string, string> DefaultIcons,
        Dictionary<string, string> PackIcons);

    /// <summary>
    /// Перк, який є в кожного: базового персонажа або загальний (без власника).
    /// Такий перк не може бути "відсутнім".
    /// </summary>
    public bool IsAlwaysOwned(string perk)
        => DbDConstants.BasePerks.Contains(perk)
           || SurvivorPerks.Concat(KillerPerks).Any(p => p.IsGeneral && p.perk.Equals(perk, StringComparison.OrdinalIgnoreCase));

    /// <summary>Перки вцілілих (включно із загальними).</summary>
    public List<PerkMeta> SurvivorPerks => _snap.Survivor;

    /// <summary>Перки вбивць (включно із загальними).</summary>
    public List<PerkMeta> KillerPerks => _snap.Killer;

    /// <summary>Імена вижилих без псевдо-персонажа "General".</summary>
    public IEnumerable<string> SurvivorNames => SurvivorPerks
        .Where(p => !p.IsGeneral)
        .Select(p => p.name)
        .Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>Імена вбивць без псевдо-персонажа "General".</summary>
    public IEnumerable<string> KillerNames => KillerPerks
        .Where(p => !p.IsGeneral)
        .Select(p => p.name)
        .Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Знаходить перк у каталозі за назвою з іншого джерела ("Déjà Vu", "Barbecue &amp; Chilli"):
    /// без діакритики й розділових знаків, з допуском у 2 символи.
    /// </summary>
    public PerkMeta? FindPerk(string name)
    {
        var all = SurvivorPerks.Concat(KillerPerks).ToList();
        var key = LooseKey(name);

        var exact = all.FirstOrDefault(p => LooseKey(p.perk) == key);
        if (exact != null || key.Length < 6)
            return exact;

        return all
            .Select(p => (p, d: Levenshtein(LooseKey(p.perk), key)))
            .Where(x => x.d <= 2)
            .OrderBy(x => x.d)
            .Select(x => x.p)
            .FirstOrDefault();
    }

    private static string LooseKey(string s)
    {
        var decomposed = s.Normalize(System.Text.NormalizationForm.FormD);
        var chars = decomposed
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            .Where(char.IsLetterOrDigit)
            .Select(char.ToLowerInvariant);
        return new string(chars.ToArray()).Replace("and", "");
    }

    private static int Levenshtein(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
            for (int j = 1; j <= b.Length; j++)
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
        return d[a.Length, b.Length];
    }

    /// <summary>Папка, куди sync завантажує нові іконки.</summary>
    public string DownloadedIconsDir { get; }

    /// <summary>Папка активного паку іконок (напр. з NightLight). Має пріоритет над стандартними.</summary>
    public string IconPackDir { get; }

    public PerkStore(BotDatabase db, IConfiguration config)
    {
        _db = db;

        var downloaded = config["Paths:Icons"];
        if (string.IsNullOrWhiteSpace(downloaded))
            downloaded = Path.Combine("data", "icons");
        if (!Path.IsPathRooted(downloaded))
            downloaded = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, downloaded));
        Directory.CreateDirectory(downloaded);
        DownloadedIconsDir = downloaded;

        var pack = config["Paths:IconPack"];
        if (string.IsNullOrWhiteSpace(pack))
            pack = Path.Combine("data", "iconpack");
        IconPackDir = Path.IsPathRooted(pack) ? pack : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, pack));

        _defaultIconDirs = new[] { Path.Combine(AppContext.BaseDirectory, "assets", "Perks"), downloaded };

        SeedFromJsonIfEmpty();
        Reload();
    }

    /// <summary>Перечитує каталог з бази та переіндексовує іконки.</summary>
    public void Reload()
    {
        var survivor = new List<PerkMeta>();
        var killer = new List<PerkMeta>();

        using (var conn = _db.Open())
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT perk, role, character, image, tags FROM catalog_perks ORDER BY character, perk;";
            using var r = cmd.ExecuteReader();
            int id = 0;
            while (r.Read())
            {
                var meta = new PerkMeta
                {
                    id = ++id,
                    perk = r.GetString(0),
                    role = r.GetString(1),
                    name = r.GetString(2),
                    image = r.GetString(3),
                    tags = r.GetString(4),
                };
                (meta.role == "killer" ? killer : survivor).Add(meta);
            }
        }

        var defaults = IndexIcons(_defaultIconDirs);
        var pack = IndexIcons(new[] { IconPackDir });

        _snap = new Snapshot(survivor, killer, defaults, pack);
        Console.WriteLine($"[CATALOG] {survivor.Count} survivor perks, {killer.Count} killer perks, " +
                          $"{defaults.Count} icons" + (pack.Count > 0 ? $" + {pack.Count} from icon pack" : ""));
    }

    private static Dictionary<string, string> IndexIcons(IEnumerable<string> dirs)
    {
        var icons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in dirs.Where(Directory.Exists))
        {
            foreach (var file in Directory.GetFiles(dir, "*.png", SearchOption.AllDirectories))
                icons.TryAdd(Normalize(Path.GetFileName(file)), file);
        }
        return icons;
    }

    private void SeedFromJsonIfEmpty()
    {
        using var conn = _db.Open();
        using (var check = conn.CreateCommand())
        {
            check.CommandText = "SELECT COUNT(*) FROM catalog_perks;";
            if ((long)(check.ExecuteScalar() ?? 0L) > 0)
                return;
        }

        var jsonPath = Path.Combine(AppContext.BaseDirectory, "assets", "perks_meta.json");
        if (!File.Exists(jsonPath))
            return;

        var list = JsonSerializer.Deserialize<List<PerkMeta>>(File.ReadAllText(jsonPath)) ?? new();
        using var tx = conn.BeginTransaction();
        foreach (var p in list)
        {
            var character = p.IsGeneral ? PerkMeta.GeneralCharacter : p.name.Replace('_', ' ').Trim();
            UpsertPerk(conn, tx, p.perk, p.role, character, p.image);
            if (!p.IsGeneral)
                UpsertCharacter(conn, tx, character, p.role, null);
        }
        tx.Commit();
        Console.WriteLine($"[CATALOG] Seeded {list.Count} perks from perks_meta.json");
    }

    internal static void UpsertPerk(SqliteConnection conn, SqliteTransaction tx, string perk, string role, string character, string image, string? tags = null)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
            INSERT INTO catalog_perks (perk, role, character, image, tags) VALUES ($p, $r, $c, $i, COALESCE($t, ''))
            ON CONFLICT(perk) DO UPDATE SET role = $r, character = $c, image = $i, tags = COALESCE($t, tags);";
        cmd.Parameters.AddWithValue("$t", (object?)tags ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$p", perk);
        cmd.Parameters.AddWithValue("$r", role);
        cmd.Parameters.AddWithValue("$c", character);
        cmd.Parameters.AddWithValue("$i", image);
        cmd.ExecuteNonQuery();
    }

    internal static void UpsertCharacter(SqliteConnection conn, SqliteTransaction tx, string name, string role, string? apiId)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
            INSERT INTO catalog_characters (name, role, api_id) VALUES ($n, $r, $a)
            ON CONFLICT(name) DO UPDATE SET role = $r, api_id = COALESCE($a, api_id);";
        cmd.Parameters.AddWithValue("$n", name);
        cmd.Parameters.AddWithValue("$r", role);
        cmd.Parameters.AddWithValue("$a", (object?)apiId ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Повертає повний шлях до іконки, ігноруючи регістр/префікси/дефіси тощо.</summary>
    /// <summary>Іконка з паку, якщо він є, інакше стандартна.</summary>
    public string? ResolveIcon(string iconFromCatalog)
        => Find(_snap.PackIcons, iconFromCatalog) ?? Find(_snap.DefaultIcons, iconFromCatalog);

    /// <summary>Лише стандартна іконка (без паку) — щоб sync знав, що докачати.</summary>
    public string? ResolveDefaultIcon(string iconFromCatalog) => Find(_snap.DefaultIcons, iconFromCatalog);

    /// <summary>Чи є для перка іконка в активному паку.</summary>
    public bool HasPackIcon(string iconFromCatalog) => Find(_snap.PackIcons, iconFromCatalog) != null;

    private static string? Find(Dictionary<string, string> icons, string name)
    {
        if (icons.TryGetValue(Normalize(name), out var path))
            return path;
        if (icons.TryGetValue(Normalize(RemoveAccents(name)), out path))
            return path;
        return null;
    }

    public static string Normalize(string s)
    {
        s = s.Trim().ToLowerInvariant();

        // прибрати відомі префікси та шум (довші префікси першими)
        foreach (var prefix in new[] { "t_ui_iconsperks", "t_ui_iconperks", "t_iconsperks", "t_iconperks",
                                       "iconsperks", "iconperks", "iconsperk", "iconperk" })
            s = s.Replace(prefix, "");

        s = s.Replace(".png", "").Replace(".jpg", "").Replace(".jpeg", "");
        return new string(s.Where(char.IsLetterOrDigit).ToArray());
    }

    public static string RemoveAccents(string s)
    {
        return s
            .Replace("é", "e").Replace("É", "E")
            .Replace("á", "a").Replace("Á", "A")
            .Replace("í", "i").Replace("Í", "I")
            .Replace("ó", "o").Replace("Ó", "O")
            .Replace("ú", "u").Replace("Ú", "U");
    }
}
