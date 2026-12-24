using System.Globalization;

namespace DBDPerkBot.Services;

public class UsageStats
{
    public int Days { get; set; }
    public int TotalCommands { get; set; }
    public int UniqueUsers { get; set; }
    public int Failures { get; set; }
    public int NewUsers { get; set; }
    public List<(string Name, int Count)> TopCommands { get; } = new();
    public List<(ulong UserId, int Count)> TopUsers { get; } = new();
    public List<(string Name, int Count)> TopDetails { get; } = new();
    public List<(string Day, int Count)> PerDay { get; } = new();
}

/// <summary>
/// Метрики використання для власного сервера: Discord ID користувача, команда, вибрані опції, час.
/// Тексти повідомлень не зберігаються. Старі записи видаляються через Metrics:RetentionDays.
/// </summary>
public class UsageMetricsService
{
    private readonly BotDatabase _db;
    private readonly bool _enabled;
    private readonly int _retentionDays;

    public UsageMetricsService(BotDatabase db, IConfiguration config)
    {
        _db = db;
        _enabled = !bool.TryParse(config["Metrics:Enabled"], out var e) || e;
        _retentionDays = int.TryParse(config["Metrics:RetentionDays"], out var d) ? d : 180;
        Purge();
    }

    public void Record(ulong userId, ulong? guildId, string command, string? detail, string source, bool success)
    {
        if (!_enabled)
            return;

        // бот може працювати тижнями без перезапуску — чистимо старі записи раз на добу
        if (DateTime.UtcNow - _lastPurgeUtc > TimeSpan.FromDays(1))
            Purge();

        try
        {
            using var conn = _db.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO command_usage (ts, user_id, guild_id, command, detail, source, success)
                VALUES ($ts, $u, $g, $c, $d, $s, $ok);";
            cmd.Parameters.AddWithValue("$ts", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$u", (long)userId);
            cmd.Parameters.AddWithValue("$g", guildId.HasValue ? (long)guildId.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("$c", command);
            cmd.Parameters.AddWithValue("$d", string.IsNullOrWhiteSpace(detail) ? DBNull.Value : Truncate(detail, 200));
            cmd.Parameters.AddWithValue("$s", source);
            cmd.Parameters.AddWithValue("$ok", success ? 1 : 0);
            cmd.ExecuteNonQuery();
        }
        catch (Exception ex)
        {
            // метрики ніколи не повинні ламати команду
            Console.WriteLine($"[METRICS] {ex.Message}");
        }
    }

    public UsageStats GetStats(int days)
    {
        var since = DateTime.UtcNow.AddDays(-days).ToString("O", CultureInfo.InvariantCulture);
        var stats = new UsageStats { Days = days };

        using var conn = _db.Open();

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = @"SELECT COUNT(*), COUNT(DISTINCT user_id), COALESCE(SUM(success = 0), 0)
                                FROM command_usage WHERE ts >= $since;";
            cmd.Parameters.AddWithValue("$since", since);
            using var r = cmd.ExecuteReader();
            if (r.Read())
            {
                stats.TotalCommands = r.GetInt32(0);
                stats.UniqueUsers = r.GetInt32(1);
                stats.Failures = r.GetInt32(2);
            }
        }

        using (var cmd = conn.CreateCommand())
        {
            // нові = вперше скористались ботом у цьому періоді
            cmd.CommandText = @"SELECT COUNT(*) FROM (
                                  SELECT user_id, MIN(ts) AS first FROM command_usage GROUP BY user_id
                                ) WHERE first >= $since;";
            cmd.Parameters.AddWithValue("$since", since);
            stats.NewUsers = Convert.ToInt32(cmd.ExecuteScalar());
        }

        Fill(conn, @"SELECT command, COUNT(*) c FROM command_usage WHERE ts >= $since
                     GROUP BY command ORDER BY c DESC LIMIT 10;", since,
            r => stats.TopCommands.Add((r.GetString(0), r.GetInt32(1))));

        Fill(conn, @"SELECT user_id, COUNT(*) c FROM command_usage WHERE ts >= $since
                     GROUP BY user_id ORDER BY c DESC LIMIT 5;", since,
            r => stats.TopUsers.Add(((ulong)r.GetInt64(0), r.GetInt32(1))));

        Fill(conn, @"SELECT command || ': ' || detail, COUNT(*) c FROM command_usage
                     WHERE ts >= $since AND detail IS NOT NULL
                     GROUP BY command, detail ORDER BY c DESC LIMIT 8;", since,
            r => stats.TopDetails.Add((r.GetString(0), r.GetInt32(1))));

        Fill(conn, @"SELECT substr(ts, 1, 10) d, COUNT(*) FROM command_usage WHERE ts >= $since
                     GROUP BY d ORDER BY d;", since,
            r => stats.PerDay.Add((r.GetString(0), r.GetInt32(1))));

        return stats;
    }

    /// <summary>
    /// Найчастіші значення опції (напр. survivor=...) у команді за період.
    /// </summary>
    public List<(string Value, int Count)> TopOptionValues(string command, string option, int days, int limit = 5)
    {
        var since = DateTime.UtcNow.AddDays(-days).ToString("O", CultureInfo.InvariantCulture);
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        using var conn = _db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT detail FROM command_usage WHERE ts >= $since AND command = $c AND detail IS NOT NULL;";
        cmd.Parameters.AddWithValue("$since", since);
        cmd.Parameters.AddWithValue("$c", command);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            foreach (var part in r.GetString(0).Split(", "))
            {
                var kv = part.Split('=', 2);
                if (kv.Length == 2 && kv[0] == option && kv[1].Length > 0)
                    counts[kv[1]] = counts.GetValueOrDefault(kv[1]) + 1;
            }
        }

        return counts.OrderByDescending(x => x.Value).Take(limit).Select(x => (x.Key, x.Value)).ToList();
    }

    private static void Fill(Microsoft.Data.Sqlite.SqliteConnection conn, string sql, string since,
        Action<Microsoft.Data.Sqlite.SqliteDataReader> row)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$since", since);
        using var r = cmd.ExecuteReader();
        while (r.Read())
            row(r);
    }

    private DateTime _lastPurgeUtc;

    private void Purge()
    {
        _lastPurgeUtc = DateTime.UtcNow;
        if (_retentionDays <= 0)
            return;

        try
        {
            using var conn = _db.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM command_usage WHERE ts < $cutoff;";
            cmd.Parameters.AddWithValue("$cutoff",
                DateTime.UtcNow.AddDays(-_retentionDays).ToString("O", CultureInfo.InvariantCulture));
            var removed = cmd.ExecuteNonQuery();
            if (removed > 0)
                Console.WriteLine($"[METRICS] Removed {removed} records older than {_retentionDays} days");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[METRICS] Purge failed: {ex.Message}");
        }
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
