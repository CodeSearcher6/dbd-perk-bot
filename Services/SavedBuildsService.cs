using System.Text.Json;

namespace DBDPerkBot.Services;

/// <summary>Збережені білди гравця (кнопка 💾 і /mybuilds). Не більше MaxPerUser на людину.</summary>
public class SavedBuildsService
{
    public const int MaxPerUser = 20;

    private readonly BotDatabase _db;
    private readonly PerkStore _store;

    public SavedBuildsService(BotDatabase db, PerkStore store)
    {
        _db = db;
        _store = store;
    }

    public record SavedBuild(long Id, string Role, List<string> Perks, DateTime SavedUtc);

    public enum SaveResult { Saved, AlreadySaved, LimitReached, Empty }

    public SaveResult Save(ulong userId, IReadOnlyList<string> perks)
    {
        if (perks.Count == 0)
            return SaveResult.Empty;

        var list = List(userId);
        var key = string.Join("|", perks.OrderBy(p => p, StringComparer.OrdinalIgnoreCase));
        if (list.Any(b => string.Join("|", b.Perks.OrderBy(p => p, StringComparer.OrdinalIgnoreCase)) == key))
            return SaveResult.AlreadySaved;
        if (list.Count >= MaxPerUser)
            return SaveResult.LimitReached;

        var role = perks.Any(p => _store.KillerPerks.Any(k => k.perk == p)) ? "killer" : "survivor";
        using var conn = _db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO saved_builds (user_id, role, perks, saved_at) VALUES ($u, $r, $p, $t);";
        cmd.Parameters.AddWithValue("$u", (long)userId);
        cmd.Parameters.AddWithValue("$r", role);
        cmd.Parameters.AddWithValue("$p", JsonSerializer.Serialize(perks));
        cmd.Parameters.AddWithValue("$t", DateTime.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();
        return SaveResult.Saved;
    }

    /// <summary>Білди гравця від найстаршого; номер у списку (з 1) — це те, що бачить гравець.</summary>
    public List<SavedBuild> List(ulong userId)
    {
        using var conn = _db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, role, perks, saved_at FROM saved_builds WHERE user_id = $u ORDER BY id;";
        cmd.Parameters.AddWithValue("$u", (long)userId);
        using var r = cmd.ExecuteReader();
        var list = new List<SavedBuild>();
        while (r.Read())
            list.Add(new SavedBuild(r.GetInt64(0), r.GetString(1),
                JsonSerializer.Deserialize<List<string>>(r.GetString(2)) ?? new(),
                DateTime.Parse(r.GetString(3), null, System.Globalization.DateTimeStyles.RoundtripKind)));
        return list;
    }

    public SavedBuild? Get(ulong userId, int number)
    {
        var list = List(userId);
        return number >= 1 && number <= list.Count ? list[number - 1] : null;
    }

    public bool Delete(ulong userId, int number)
    {
        var build = Get(userId, number);
        if (build == null)
            return false;
        using var conn = _db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM saved_builds WHERE id = $id AND user_id = $u;";
        cmd.Parameters.AddWithValue("$id", build.Id);
        cmd.Parameters.AddWithValue("$u", (long)userId);
        return cmd.ExecuteNonQuery() > 0;
    }
}
