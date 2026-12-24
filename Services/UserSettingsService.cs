using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace DBDPerkBot;

/// <summary>
/// Налаштування й перки користувачів. Дані живуть у SQLite (<see cref="BotDatabase"/>),
/// а в пам'яті тримається кеш, щоб команди працювали без змін.
/// При першому запуску автоматично імпортує старий user_settings.json.
/// </summary>
public class UserSettingsService
{
    private const string DefaultLang = "en";
    private const string DefaultMode = "random";

    private readonly BotDatabase _db;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly ConcurrentDictionary<ulong, UserSettings> _data = new();

    public UserSettingsService(BotDatabase db)
    {
        _db = db;
        ImportLegacyJsonIfNeeded();
        LoadAll();
    }

    public UserSettings GetSettings(ulong userId)
        => _data.GetOrAdd(userId, _ => new UserSettings { Language = DefaultLang, Mode = DefaultMode });

    /// <summary>
    /// Для нового користувача бере мову з налаштувань Discord (uk → ua, fr → fr, решта → en).
    /// Тих, хто вже користувався ботом або сам обрав мову через /lang, не чіпає.
    /// </summary>
    public bool TryInitLanguageFromLocale(ulong id, string? discordLocale)
    {
        if (string.IsNullOrWhiteSpace(discordLocale) || _data.ContainsKey(id))
            return false;

        var lang = discordLocale.StartsWith("uk", StringComparison.OrdinalIgnoreCase) ? "ua"
            : discordLocale.StartsWith("fr", StringComparison.OrdinalIgnoreCase) ? "fr"
            : "en";
        SetLang(id, lang);
        return true;
    }

    public string GetLang(ulong id)
        => _data.TryGetValue(id, out var u) && !string.IsNullOrWhiteSpace(u.Language) ? u.Language : DefaultLang;

    public void SetLang(ulong id, string lang)
    {
        GetSettings(id).Language = lang;
        _ = SaveInBackground(id);
    }

    public string GetMode(ulong id)
    {
        if (!_data.TryGetValue(id, out var u) || string.IsNullOrWhiteSpace(u.Mode))
            return DefaultMode;

        return u.Mode.Equals("normal", StringComparison.OrdinalIgnoreCase) ? DefaultMode : u.Mode;
    }

    public void SetMode(ulong id, string mode)
    {
        GetSettings(id).Mode = mode;
        _ = SaveInBackground(id);
    }

    /// <summary>Зберігає всі дані одного користувача однією транзакцією.</summary>
    public async Task SaveAsync(ulong userId)
    {
        var u = GetSettings(userId);

        await _writeLock.WaitAsync();
        try
        {
            // Знімок береться всередині блокування: інакше два паралельні збереження
            // могли б записати старіший стан поверх новішого
            var owned = u.OwnedPerks.ToList();
            var missing = u.MissingPerks.ToList();
            var ownedSurv = u.OwnedSurvivors.ToList();
            var missingSurv = u.MissingSurvivors.ToList();
            var lastRolled = JsonSerializer.Serialize(u.LastRolledPerks.ToList());

            using var conn = _db.Open();
            using var tx = conn.BeginTransaction();
            WriteUser(conn, tx, userId, u.Language, u.Mode, lastRolled, owned, missing, ownedSurv, missingSurv);
            tx.Commit();
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task SaveInBackground(ulong userId)
    {
        try { await SaveAsync(userId); }
        catch (Exception ex) { Console.WriteLine($"[DB] Save failed for {userId}: {ex.Message}"); }
    }

    private static void WriteUser(
        SqliteConnection conn, SqliteTransaction tx, ulong userId,
        string lang, string mode, string lastRolledJson,
        IEnumerable<string> ownedPerks, IEnumerable<string> missingPerks,
        IEnumerable<string> ownedSurvivors, IEnumerable<string> missingSurvivors)
    {
        var id = (long)userId;

        Exec(conn, tx, @"
            INSERT INTO users (user_id, lang, mode, last_rolled) VALUES ($u, $l, $m, $r)
            ON CONFLICT(user_id) DO UPDATE SET lang = $l, mode = $m, last_rolled = $r;",
            ("$u", id), ("$l", string.IsNullOrWhiteSpace(lang) ? DefaultLang : lang),
            ("$m", string.IsNullOrWhiteSpace(mode) ? DefaultMode : mode), ("$r", lastRolledJson));

        Exec(conn, tx, "DELETE FROM user_perks WHERE user_id = $u;", ("$u", id));
        Exec(conn, tx, "DELETE FROM user_survivors WHERE user_id = $u;", ("$u", id));

        foreach (var p in missingPerks)
            Exec(conn, tx, "INSERT OR REPLACE INTO user_perks VALUES ($u, $p, 0);", ("$u", id), ("$p", p));
        foreach (var p in ownedPerks)
            Exec(conn, tx, "INSERT OR REPLACE INTO user_perks VALUES ($u, $p, 1);", ("$u", id), ("$p", p));
        foreach (var s in missingSurvivors)
            Exec(conn, tx, "INSERT OR REPLACE INTO user_survivors VALUES ($u, $s, 0);", ("$u", id), ("$s", s));
        foreach (var s in ownedSurvivors)
            Exec(conn, tx, "INSERT OR REPLACE INTO user_survivors VALUES ($u, $s, 1);", ("$u", id), ("$s", s));
    }

    private static void Exec(SqliteConnection conn, SqliteTransaction tx, string sql, params (string, object)[] args)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (name, value) in args)
            cmd.Parameters.AddWithValue(name, value);
        cmd.ExecuteNonQuery();
    }

    private void LoadAll()
    {
        using var conn = _db.Open();

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT user_id, lang, mode, last_rolled FROM users;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var u = new UserSettings
                {
                    Language = r.GetString(1),
                    Mode = r.GetString(2),
                    LastRolledPerks = JsonSerializer.Deserialize<List<string>>(r.GetString(3)) ?? new()
                };
                _data[(ulong)r.GetInt64(0)] = u;
            }
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT user_id, perk, owned FROM user_perks;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var u = GetSettings((ulong)r.GetInt64(0));
                (r.GetInt64(2) == 1 ? u.OwnedPerks : u.MissingPerks).Add(r.GetString(1));
            }
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT user_id, name, owned FROM user_survivors;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var u = GetSettings((ulong)r.GetInt64(0));
                (r.GetInt64(2) == 1 ? u.OwnedSurvivors : u.MissingSurvivors).Add(r.GetString(1));
            }
        }

        Console.WriteLine($"[DB] Loaded {_data.Count} users");
    }

    // ---------- Узгодження імен з каталогом ----------

    /// <summary>
    /// Замінює в списках користувачів старі написання імен (напр. "Ashley_J._Williams")
    /// на ті, що зараз у каталозі. Порівнює лише літери й цифри.
    /// </summary>
    public async Task CanonicalizeNamesAsync(PerkStore store, IReadOnlyDictionary<string, string>? renamedSurvivors = null)
    {
        static string Key(string s) => CatalogSyncService.Key(s);

        var survivorNames = store.SurvivorNames
            .GroupBy(Key).ToDictionary(g => g.Key, g => g.First());

        // Персонажі, яких перейменували в каталозі (напр. "... — The Troupe" -> нове ім'я з API)
        if (renamedSurvivors != null)
            foreach (var (oldName, newName) in renamedSurvivors)
                survivorNames.TryAdd(Key(oldName), newName);
        var perkNames = store.SurvivorPerks.Select(p => p.perk)
            .GroupBy(Key).ToDictionary(g => g.Key, g => g.First());

        static bool Fix(HashSet<string> set, Dictionary<string, string> canonical)
        {
            bool changed = false;
            foreach (var item in set.ToList())
            {
                if (canonical.TryGetValue(Key(item), out var good) && good != item)
                {
                    set.Remove(item);
                    set.Add(good);
                    changed = true;
                }
            }
            return changed;
        }

        int fixedUsers = 0;
        foreach (var (id, u) in _data)
        {
            bool changed = Fix(u.OwnedSurvivors, survivorNames)
                         | Fix(u.MissingSurvivors, survivorNames)
                         | Fix(u.OwnedPerks, perkNames)
                         | Fix(u.MissingPerks, perkNames);

            // базові персонажі й перки є в усіх: прибираємо їх зі списків відсутніх
            changed |= u.MissingSurvivors.RemoveWhere(DbDConstants.IsBaseCharacter) > 0;
            changed |= u.MissingPerks.RemoveWhere(store.IsAlwaysOwned) > 0;

            for (int i = 0; i < u.LastRolledPerks.Count; i++)
            {
                if (perkNames.TryGetValue(Key(u.LastRolledPerks[i]), out var good) && good != u.LastRolledPerks[i])
                {
                    u.LastRolledPerks[i] = good;
                    changed = true;
                }
            }

            if (changed)
            {
                await SaveAsync(id);
                fixedUsers++;
            }
        }

        if (fixedUsers > 0)
            Console.WriteLine($"[DB] Updated names for {fixedUsers} users to match the catalog");
    }

    // ---------- Одноразова міграція зі старого user_settings.json ----------

    private void ImportLegacyJsonIfNeeded()
    {
        var file = new[]
            {
                Path.Combine(Directory.GetCurrentDirectory(), "user_settings.json"),
                Path.Combine(AppContext.BaseDirectory, "user_settings.json"),
            }
            .FirstOrDefault(File.Exists);

        if (file is null)
            return;

        using var conn = _db.Open();
        using (var check = conn.CreateCommand())
        {
            check.CommandText = "SELECT COUNT(*) FROM users;";
            if ((long)(check.ExecuteScalar() ?? 0L) > 0)
                return; // база вже заповнена, нічого не імпортуємо
        }

        LegacySettings? legacy;
        try
        {
            legacy = JsonSerializer.Deserialize<LegacySettings>(File.ReadAllText(file));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[DB] Could not read {file}: {ex.Message}");
            return;
        }
        if (legacy is null)
            return;

        var ids = new HashSet<ulong>();
        if (legacy.modes != null) ids.UnionWith(legacy.modes.Keys);
        if (legacy.langs != null) ids.UnionWith(legacy.langs.Keys);
        if (legacy.users != null) ids.UnionWith(legacy.users.Keys);
        ids.Remove(0);

        using var tx = conn.BeginTransaction();
        foreach (var id in ids)
        {
            UserSettings? u = null;
            legacy.users?.TryGetValue(id, out u);
            u ??= new UserSettings();

            var lang = legacy.langs != null && legacy.langs.TryGetValue(id, out var l) ? l : DefaultLang;
            var mode = legacy.modes != null && legacy.modes.TryGetValue(id, out var m) ? m : DefaultMode;

            WriteUser(conn, tx, id, lang, mode, JsonSerializer.Serialize(u.LastRolledPerks),
                u.OwnedPerks, u.MissingPerks, u.OwnedSurvivors, u.MissingSurvivors);
        }
        tx.Commit();

        File.Move(file, file + ".migrated", overwrite: true);
        Console.WriteLine($"[DB] Imported {ids.Count} users from {file}");
    }

    private class LegacySettings
    {
        public Dictionary<ulong, string>? modes { get; set; }
        public Dictionary<ulong, string>? langs { get; set; }
        public Dictionary<ulong, UserSettings>? users { get; set; }
    }
}
