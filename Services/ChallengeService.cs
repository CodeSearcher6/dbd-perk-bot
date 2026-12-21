using System.Globalization;
using DBDPerkBot.Models;

namespace DBDPerkBot.Services;

/// <summary>
/// "Білд тижня": щотижня однакові для всіх 4 випадкові перки для вижилого і для вбивці.
/// Білд залежить лише від номера тижня, тож його не треба зберігати.
/// Хто зіграв з ним матч, відмічається через /challenge done (на чесне слово).
/// </summary>
public class ChallengeService
{
    public const int TwistCount = 6;

    private readonly PerkStore _store;
    private readonly BotDatabase _db;

    public ChallengeService(PerkStore store, BotDatabase db)
    {
        _store = store;
        _db = db;
    }

    /// <summary>Ключ тижня у форматі ISO, напр. 2026-W52. Тиждень починається в понеділок (UTC).</summary>
    public static string WeekKey(DateTime utcNow)
        => $"{ISOWeek.GetYear(utcNow)}-W{ISOWeek.GetWeekOfYear(utcNow):00}";

    public static DateTime WeekEndsUtc(DateTime utcNow)
    {
        var monday = ISOWeek.ToDateTime(ISOWeek.GetYear(utcNow), ISOWeek.GetWeekOfYear(utcNow), DayOfWeek.Monday);
        // ToDateTime повертає Kind=Unspecified — без цього час "зсунеться" на часовий пояс ПК
        return DateTime.SpecifyKind(monday.AddDays(7), DateTimeKind.Utc);
    }

    public WeeklyChallenge Current() => ForWeek(WeekKey(DateTime.UtcNow));

    public WeeklyChallenge ForWeek(string week)
    {
        // стабільне зерно (string.GetHashCode випадковий між запусками)
        int seed = week.Aggregate(17, (h, c) => unchecked(h * 31 + c));
        var rng = new Random(seed);

        return new WeeklyChallenge(
            week,
            Pick(_store.SurvivorPerks, rng),
            Pick(_store.KillerPerks, rng),
            rng.Next(TwistCount));
    }

    private static List<Perk> Pick(List<PerkMeta> pool, Random rng)
        => pool
            .GroupBy(p => p.perk)
            .Select(g => g.First())
            .OrderBy(p => p.perk, StringComparer.Ordinal)   // фіксований порядок перед жеребкуванням
            .OrderBy(_ => rng.Next())
            .Take(4)
            .Select(p => new Perk { Name = p.perk, IconPath = p.image })
            .ToList();

    /// <summary>Відмітити виконання. false — якщо вже було відмічено цього тижня.</summary>
    public bool MarkDone(ulong userId, string week, string role)
    {
        using var conn = _db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"INSERT OR IGNORE INTO challenge_done (user_id, week, role, done_at)
                            VALUES ($u, $w, $r, $t);";
        cmd.Parameters.AddWithValue("$u", (long)userId);
        cmd.Parameters.AddWithValue("$w", week);
        cmd.Parameters.AddWithValue("$r", role);
        cmd.Parameters.AddWithValue("$t", DateTime.UtcNow.ToString("o"));
        return cmd.ExecuteNonQuery() > 0;
    }

    public int CountDone(string week, string role)
    {
        using var conn = _db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM challenge_done WHERE week = $w AND role = $r;";
        cmd.Parameters.AddWithValue("$w", week);
        cmd.Parameters.AddWithValue("$r", role);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    /// <summary>Топ гравців за кількістю виконаних челенджів за весь час.</summary>
    public List<(ulong UserId, int Count)> Leaderboard(int limit = 10)
    {
        using var conn = _db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"SELECT user_id, COUNT(*) AS c FROM challenge_done
                            GROUP BY user_id ORDER BY c DESC, MIN(done_at) LIMIT $l;";
        cmd.Parameters.AddWithValue("$l", limit);
        using var r = cmd.ExecuteReader();
        var list = new List<(ulong, int)>();
        while (r.Read())
            list.Add(((ulong)r.GetInt64(0), r.GetInt32(1)));
        return list;
    }
}

public record WeeklyChallenge(string Week, List<Perk> Survivor, List<Perk> Killer, int Twist)
{
    public List<Perk> For(string role) => role == "killer" ? Killer : Survivor;
}
