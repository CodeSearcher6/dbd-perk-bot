using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DBDPerkBot.Services;

/// <summary>
/// Описи перків з dbd.tricky.lol для /perk. Один запит на всі перки, кеш на добу.
/// </summary>
public class PerkInfoService
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromHours(24);

    private readonly HttpClient _http;
    private readonly string _apiBase;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dictionary<string, ApiPerk> _byName = new(StringComparer.OrdinalIgnoreCase);
    private DateTime _loadedAt = DateTime.MinValue;

    public PerkInfoService(IConfiguration config) : this(config, new HttpClientHandler()) { }

    /// <summary>Для тестів: фейковий HTTP замість справжнього API.</summary>
    internal PerkInfoService(IConfiguration config, HttpMessageHandler handler)
    {
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
        // без User-Agent dbd.tricky.lol відповідає 403
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(CatalogSyncService.UserAgent);
        _apiBase = (config["Catalog:ApiBaseUrl"] ?? "https://dbd.tricky.lol/api").TrimEnd('/');
    }

    /// <summary>Опис перка звичайним текстом з Discord-розміткою або null, якщо його немає.</summary>
    public async Task<string?> DescriptionAsync(string perkName)
    {
        await _gate.WaitAsync();
        try
        {
            if (DateTime.UtcNow - _loadedAt > CacheFor || _byName.Count == 0)
            {
                var all = await _http.GetFromJsonAsync<Dictionary<string, ApiPerk>>($"{_apiBase}/perks") ?? new();
                _byName = all.Values
                    .Where(p => !string.IsNullOrWhiteSpace(p.name))
                    .GroupBy(p => CatalogSyncService.Key(p.name!))
                    .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
                _loadedAt = DateTime.UtcNow;
            }
        }
        finally
        {
            _gate.Release();
        }

        return _byName.TryGetValue(CatalogSyncService.Key(perkName), out var perk)
            ? Format(perk.description, perk.tunables)
            : null;
    }

    /// <summary>
    /// Перетворює опис з API на текст для Discord: підставляє числа з tunables
    /// ({Tunable.X.Haste%} → 3/4/5), ключові слова ({Keyword.Exhausted} → **Exhausted**) і HTML.
    /// </summary>
    internal static string Format(string? description, Dictionary<string, JsonElement>? tunables)
    {
        var text = description ?? "";

        text = Regex.Replace(text, @"\{Tunable\.[^}]*?\.([^.}]+)\}", m =>
        {
            var key = m.Groups[1].Value.ToLowerInvariant();
            if (tunables != null && tunables.TryGetValue(key, out var values) && values.ValueKind == JsonValueKind.Array)
                return "**" + string.Join("/", values.EnumerateArray().Select(v => v.ToString())) + "**";
            return "?";
        });
        text = Regex.Replace(text, @"\{Keyword\.([^}]+)\}", m => "**" + Regex.Replace(m.Groups[1].Value, "(?<=[a-z])(?=[A-Z])", " ") + "**");
        text = Regex.Replace(text, @"\{Input\.[^}]+\}", "the Active Ability button");
        text = Regex.Replace(text, @"\{[^}]+\}", "");

        text = Regex.Replace(text, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<li>", "\n• ", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"</?b>", "**", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"</?i>", "*", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "<[^>]+>", " ");
        text = System.Net.WebUtility.HtmlDecode(text);
        text = Regex.Replace(text, @"[ \t]+", " ");
        text = Regex.Replace(text, @" *\n *", "\n");
        text = Regex.Replace(text, @"\n{3,}", "\n\n").Trim();
        return text.Length > 3500 ? text[..3500] + "…" : text;
    }

    private class ApiPerk
    {
        public string? name { get; set; }
        public string? description { get; set; }
        public Dictionary<string, JsonElement>? tunables { get; set; }
    }
}
