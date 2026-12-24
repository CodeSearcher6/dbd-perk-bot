using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DBDPerkBot.Services;

public class NewsItem
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public DateTimeOffset Date { get; set; }
    public string Summary { get; set; } = "";
    public string Kind { get; set; } = "news";   // patch | chapter | event | news
    public string? ImageUrl { get; set; }
}

/// <summary>
/// Офіційні новини Dead by Daylight зі Steam (оголошення розробників: патчі, глави, івенти).
/// Безкоштовне публічне API, без ключів. Результат кешується на 15 хвилин.
/// </summary>
public class NewsService
{
    private const int DbdAppId = 381210;
    private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(15);

    private readonly HttpClient _http;
    private readonly BotDatabase _db;
    private List<NewsItem> _cache = new();
    private DateTime _cachedAt = DateTime.MinValue;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public NewsService(BotDatabase db) : this(db, new HttpClientHandler()) { }

    /// <summary>Для тестів: можна підставити фейковий HTTP, щоб не ходити в Steam.</summary>
    internal NewsService(BotDatabase db, HttpMessageHandler handler)
    {
        _db = db;
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("AdaBongDiscordBot/1.0");
    }

    public async Task<List<NewsItem>> GetLatestAsync(int count = 5, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (DateTime.UtcNow - _cachedAt > CacheFor || _cache.Count == 0)
            {
                _cache = await FetchAsync(ct);
                _cachedAt = DateTime.UtcNow;
            }
            return _cache.Take(count).ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Новини, яких ще не публікували в канал. Перший запуск лише запам'ятовує останню новину,
    /// щоб не засипати канал старими постами.
    /// </summary>
    public async Task<List<NewsItem>> TakeUnpublishedAsync(CancellationToken ct = default)
    {
        var latest = await GetLatestAsync(10, ct);
        if (latest.Count == 0)
            return new();

        var lastSeen = _db.GetState("news:last_published");
        _db.SetState("news:last_published", latest[0].Id);

        if (lastSeen == null)
            return new();

        return latest.TakeWhile(n => n.Id != lastSeen).Reverse().ToList();
    }

    private async Task<List<NewsItem>> FetchAsync(CancellationToken ct)
    {
        var url = $"https://api.steampowered.com/ISteamNews/GetNewsForApp/v2/?appid={DbdAppId}&count=30&feeds=steam_community_announcements&format=json";
        using var doc = JsonDocument.Parse(await _http.GetStringAsync(url, ct));

        var items = new List<NewsItem>();
        foreach (var n in doc.RootElement.GetProperty("appnews").GetProperty("newsitems").EnumerateArray())
        {
            var gid = n.GetProperty("gid").GetString() ?? "";
            var title = n.GetProperty("title").GetString() ?? "";
            var contents = n.GetProperty("contents").GetString() ?? "";
            var tags = n.TryGetProperty("tags", out var t) ? t.EnumerateArray().Select(x => x.GetString() ?? "").ToList() : new();

            items.Add(new NewsItem
            {
                Id = gid,
                Title = title,
                Url = $"https://store.steampowered.com/news/app/{DbdAppId}/view/{gid}",
                Date = DateTimeOffset.FromUnixTimeSeconds(n.GetProperty("date").GetInt64()),
                Summary = Summarize(contents, 280),
                Kind = Classify(title, tags),
                ImageUrl = FirstImage(contents),
            });
        }

        return items.OrderByDescending(i => i.Date).ToList();
    }

    internal static string Classify(string title, List<string> tags)
    {
        var t = title.ToLowerInvariant();
        if (t.Contains("chapter") || t.Contains("new killer") || t.Contains("new survivor")) return "chapter";
        if (tags.Contains("patchnotes") || t.Contains("patch") || t.Contains("hotfix") || t.Contains("balance") || t.Contains("ptb")) return "patch";
        if (t.Contains("event") || t.Contains("anniversary") || t.Contains("tome") || t.Contains("rift")) return "event";
        return "news";
    }

    /// <summary>Прибирає BBCode/HTML і обрізає до першого абзацу.</summary>
    internal static string Summarize(string raw, int max)
    {
        // [img src="..."][/img] і [img]...[/img]
        var s = Regex.Replace(raw, @"\[img[^\]]*\].*?\[/img\]", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        s = Regex.Replace(s, @"\[img[^\]]*\]", "", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\{STEAM_CLAN_IMAGE\}[^\s\[""]*", "");
        s = Regex.Replace(s, @"\[url=[^\]]*\](.*?)\[/url\]", "$1", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        s = Regex.Replace(s, @"\[/?[a-z0-9*]+(=[^\]]*)?\]", " ", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"<[^>]+>", " ");
        s = WebUtility.HtmlDecode(s);
        s = Regex.Replace(s, @"\s+", " ").Trim();

        if (s.Length <= max) return s;
        var cut = s.LastIndexOf(' ', max);
        return s[..(cut > max / 2 ? cut : max)] + "…";
    }

    internal static string? FirstImage(string raw)
    {
        var m = Regex.Match(raw, @"\{STEAM_CLAN_IMAGE\}(/[^\s\[\]""]+\.(?:png|jpg|jpeg|gif))", RegexOptions.IgnoreCase);
        if (m.Success)
            return "https://clan.akamai.steamstatic.com/images" + m.Groups[1].Value;

        m = Regex.Match(raw, @"\[img\](https?://[^\[]+)\[/img\]", RegexOptions.IgnoreCase);
        if (m.Success)
            return m.Groups[1].Value;

        // новий формат Steam: [img src="https://..."][/img]
        m = Regex.Match(raw, @"\[img\s+src=""?(https?://[^""\]\s]+)", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }
}
