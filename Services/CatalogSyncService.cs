using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using DBDPerkBot.Models;

namespace DBDPerkBot.Services;

/// <summary>Результат синхронізації каталогу.</summary>
public class CatalogSyncReport
{
    public List<string> NewSurvivors { get; } = new();
    public List<string> NewKillers { get; } = new();
    public List<string> NewPerks { get; } = new();
    public int IconsDownloaded { get; set; }
    public List<string> IconsMissing { get; } = new();
    public int TotalSurvivorPerks { get; set; }
    public int TotalKillerPerks { get; set; }
    public bool HasChanges => NewSurvivors.Count + NewKillers.Count + NewPerks.Count + IconsDownloaded > 0;
}

/// <summary>
/// Підтягує персонажів і перки з відкритого DBD API (dbd.tricky.lol),
/// а іконки перків — з вікі DBD (deadbydaylight.wiki.gg).
/// Нічого не видаляє: лише додає нове й оновлює наявне.
/// </summary>
public class CatalogSyncService
{
    private readonly PerkStore _store;
    private readonly BotDatabase _db;
    private readonly UserSettingsService _users;
    /// <summary>Чесний User-Agent бота для зовнішніх API.</summary>
    public const string UserAgent = "AdaBongDiscordBot/1.0 (+https://github.com/CodeSearcher6/dbd-perk-bot)";

    private readonly HttpClient _http;
    private readonly string _apiBase;
    private readonly string _wikiApi;
    private readonly SemaphoreSlim _gate = new(1, 1);

    // Іконки на вікі мають різні префікси залежно від глави
    private static readonly string[] WikiIconPrefixes = { "IconPerks", "IconsPerks", "T_UI_iconPerks", "T_UI_iconsPerks" };
    private static readonly Regex PerkPrefix = new(@"^(Hex|Boon|Scourge Hook|Invocation|Teamwork):\s*", RegexOptions.IgnoreCase);

    public CatalogSyncService(PerkStore store, BotDatabase db, UserSettingsService users, IConfiguration config)
    {
        _store = store;
        _db = db;
        _users = users;
        _apiBase = (config["Catalog:ApiBaseUrl"] ?? "https://dbd.tricky.lol/api").TrimEnd('/');
        _wikiApi = config["Catalog:WikiApiUrl"] ?? "https://deadbydaylight.wiki.gg/api.php";

        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
    }

    public async Task<CatalogSyncReport> SyncAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return await SyncInternalAsync(ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<CatalogSyncReport> SyncInternalAsync(CancellationToken ct)
    {
        var report = new CatalogSyncReport();

        var characters = await _http.GetFromJsonAsync<Dictionary<string, ApiCharacter>>($"{_apiBase}/characters", ct)
            ?? throw new Exception("Empty characters response");
        var perks = await _http.GetFromJsonAsync<Dictionary<string, ApiPerk>>($"{_apiBase}/perks", ct)
            ?? throw new Exception("Empty perks response");

        // Хто зараз у каталозі — щоб знати, що нове
        var knownCharacters = _store.SurvivorPerks.Concat(_store.KillerPerks)
            .Where(p => !p.IsGeneral).Select(p => Key(p.name)).ToHashSet();
        var knownPerks = _store.SurvivorPerks.Concat(_store.KillerPerks)
            .Select(p => Key(p.perk)).ToHashSet();

        // Хто володів перком до синхронізації — щоб помітити перейменування персонажів
        var previousOwner = _store.SurvivorPerks.Concat(_store.KillerPerks)
            .Where(p => !p.IsGeneral)
            .GroupBy(p => Key(p.perk))
            .ToDictionary(g => g.Key, g => g.First().name);
        var renamedCharacters = new Dictionary<string, string>();

        // Ключ перка в API -> ім'я персонажа
        var perkOwner = new Dictionary<string, string>();
        foreach (var (id, c) in characters)
        {
            if (string.IsNullOrWhiteSpace(c.name) || c.role is not ("survivor" or "killer")) continue;
            foreach (var perkKey in c.perks ?? new List<string>())
                perkOwner[perkKey] = c.name.Trim();
        }

        using (var conn = _db.Open())
        using (var tx = conn.BeginTransaction())
        {
            foreach (var (id, c) in characters)
            {
                if (string.IsNullOrWhiteSpace(c.name) || c.role is not ("survivor" or "killer")) continue;
                var name = c.name.Trim();
                PerkStore.UpsertCharacter(conn, tx, name, c.role, c.id ?? id);

                // Новий = ні ім'я, ні жоден з його перків ще не відомі (ім'я могло бути написане інакше)
                bool known = knownCharacters.Contains(Key(name)) ||
                             (c.perks ?? new List<string>()).Any(k => perks.TryGetValue(k, out var kp) &&
                                                                       kp.name != null && knownPerks.Contains(Key(kp.name)));
                if (!known)
                    (c.role == "survivor" ? report.NewSurvivors : report.NewKillers).Add(name);
            }

            foreach (var (key, p) in perks)
            {
                if (string.IsNullOrWhiteSpace(p.name) || p.role is not ("survivor" or "killer")) continue;

                var name = CleanText(p.name);
                var owner = perkOwner.TryGetValue(key, out var o) ? o : PerkMeta.GeneralCharacter;
                var image = IconFileName(p.image, name);

                // Якщо в каталозі вже є перк з тим самим ключем, але інакше написаний — лишаємо старе написання,
                // щоб не зламати списки користувачів
                var existing = _store.SurvivorPerks.Concat(_store.KillerPerks)
                    .FirstOrDefault(x => Key(x.perk) == Key(name));
                var perkName = existing?.perk ?? name;
                var existingImage = existing != null && _store.ResolveDefaultIcon(existing.image) != null ? existing.image : image;

                if (owner != PerkMeta.GeneralCharacter && previousOwner.TryGetValue(Key(name), out var oldOwner) && oldOwner != owner)
                    renamedCharacters[oldOwner] = owner;

                var tags = PerkTagger.Tag(p.role, name, p.description, p.categories);
                PerkStore.UpsertPerk(conn, tx, perkName, p.role, owner, existingImage, tags);
                if (!knownPerks.Contains(Key(name)))
                    report.NewPerks.Add($"{name} ({owner})");
            }

            // Старі написання імен персонажів більше не потрібні
            foreach (var oldName in renamedCharacters.Keys)
            {
                using var del = conn.CreateCommand();
                del.Transaction = tx;
                del.CommandText = "DELETE FROM catalog_characters WHERE name = $n;";
                del.Parameters.AddWithValue("$n", oldName);
                del.ExecuteNonQuery();
            }

            tx.Commit();
        }

        _store.Reload();

        await DownloadMissingIconsAsync(report, ct);
        _store.Reload();

        // Привести старі записи користувачів до канонічних імен (напр. "Ashley_J._Williams")
        await _users.CanonicalizeNamesAsync(_store, renamedCharacters);

        report.TotalSurvivorPerks = _store.SurvivorPerks.Count;
        report.TotalKillerPerks = _store.KillerPerks.Count;
        return report;
    }

    private async Task DownloadMissingIconsAsync(CatalogSyncReport report, CancellationToken ct)
    {
        var missing = _store.SurvivorPerks.Concat(_store.KillerPerks)
            .Where(p => _store.ResolveDefaultIcon(p.image) == null)
            .ToList();
        if (missing.Count == 0)
            return;

        var wikiIcons = await LoadWikiIconIndexAsync(ct);

        foreach (var perk in missing)
        {
            string? url = null;
            foreach (var candidate in new[] { PerkStore.Normalize(perk.image), Key(perk.perk), Key(PerkPrefix.Replace(perk.perk, "")) })
            {
                if (wikiIcons.TryGetValue(candidate, out url))
                    break;
            }

            if (url == null)
            {
                report.IconsMissing.Add(perk.perk);
                continue;
            }

            try
            {
                var bytes = await _http.GetByteArrayAsync(url, ct);
                var file = Path.Combine(_store.DownloadedIconsDir, perk.image);
                await File.WriteAllBytesAsync(file, bytes, ct);
                report.IconsDownloaded++;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SYNC] Icon download failed for {perk.perk}: {ex.Message}");
                report.IconsMissing.Add(perk.perk);
            }
        }
    }

    /// <summary>Нормалізоване ім'я файлу на вікі -> URL.</summary>
    private async Task<Dictionary<string, string>> LoadWikiIconIndexAsync(CancellationToken ct)
    {
        var index = new Dictionary<string, string>();

        foreach (var prefix in WikiIconPrefixes)
        {
            string? cont = null;
            do
            {
                var url = $"{_wikiApi}?action=query&list=allimages&aiprefix={Uri.EscapeDataString(prefix)}" +
                          $"&ailimit=500&aiprop=url&format=json" +
                          (cont != null ? $"&aicontinue={Uri.EscapeDataString(cont)}" : "");

                using var doc = JsonDocument.Parse(await _http.GetStringAsync(url, ct));
                foreach (var img in doc.RootElement.GetProperty("query").GetProperty("allimages").EnumerateArray())
                {
                    var name = img.GetProperty("name").GetString() ?? "";
                    if (name.Contains("_old", StringComparison.OrdinalIgnoreCase)) continue;
                    index.TryAdd(PerkStore.Normalize(name), img.GetProperty("url").GetString() ?? "");
                }

                cont = doc.RootElement.TryGetProperty("continue", out var c) && c.TryGetProperty("aicontinue", out var ac)
                    ? ac.GetString()
                    : null;
            } while (cont != null);
        }

        return index;
    }

    /// <summary>"/Game/UI/.../iconPerks_bond" -> "iconPerks_bond.png"</summary>
    private static string IconFileName(string? gamePath, string perkName)
    {
        var file = (gamePath ?? "").Split('/').LastOrDefault();
        if (string.IsNullOrWhiteSpace(file))
            file = "iconPerks_" + Key(perkName);
        return file.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? file : file + ".png";
    }

    private static string CleanText(string s) => s.Replace('’', '\'').Replace('‘', '\'').Trim();

    /// <summary>Ключ для порівняння імен: лише літери й цифри, '&' = "and".</summary>
    public static string Key(string s) =>
        new string(CleanText(s).ToLowerInvariant().Replace("&", "and").Where(char.IsLetterOrDigit).ToArray());

    private class ApiCharacter
    {
        public string? id { get; set; }
        public string? name { get; set; }
        public string? role { get; set; }
        public List<string>? perks { get; set; }
    }

    private class ApiPerk
    {
        public string? name { get; set; }
        public string? role { get; set; }
        public string? image { get; set; }
        public string? description { get; set; }
        public List<string>? categories { get; set; }
    }
}
