using System.Net.Http.Json;
using System.Text;
using Anthropic;
using Anthropic.Models.Beta.Messages;

namespace DBDPerkBot.Services;

/// <summary>
/// /guide — короткий AI-гайд по персонажу: як за нього грати, як проти нього,
/// поради новачкам. Claude шукає поради в мережі (Reddit, YouTube, вікі, стрімери)
/// і підсумовує. Відповідь кешується в БД, щоб не платити за кожен виклик.
///
/// Ключ: змінна оточення ANTHROPIC_API_KEY або Anthropic:ApiKey в appsettings.Local.json.
/// Без ключа /guide просто каже, що AI не налаштований.
/// </summary>
public class GuideService
{
    // Haiku — найдешевша модель, для коротких гайдів її достатньо. Можна змінити в Guide:Model.
    private const string DefaultModel = "claude-haiku-5-5";
    private readonly string _model;

    private readonly BotDatabase _db;
    private readonly PerkStore _store;
    private readonly string? _apiKey;
    private readonly TimeSpan _cacheLifetime;
    private readonly string _apiBase;
    private static readonly HttpClient Http = CreateHttp();

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd(CatalogSyncService.UserAgent);
        return http;
    }
    private readonly SemaphoreSlim _gate = new(1, 1);   // один запит до Claude за раз

    public GuideService(BotDatabase db, PerkStore store, IConfiguration config)
    {
        _db = db;
        _store = store;
        _apiKey = new[] { Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY"), config["Anthropic:ApiKey"] }
            .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        _cacheLifetime = TimeSpan.FromDays(double.TryParse(config["Guide:CacheDays"], out var d) ? d : 14);
        _model = string.IsNullOrWhiteSpace(config["Guide:Model"]) ? DefaultModel : config["Guide:Model"]!;
        _apiBase = (config["Catalog:ApiBaseUrl"] ?? "https://dbd.tricky.lol/api").TrimEnd('/');
    }

    public bool IsConfigured => _apiKey != null;

    public record Guide(string Character, string Role, string Text, DateTime CreatedUtc, bool FromCache);

    /// <summary>Повертає гайд з кешу або генерує новий. null — персонажа не знайдено.</summary>
    public async Task<Guide?> GetAsync(string character, string lang, bool forceRefresh = false)
    {
        var (name, role) = ResolveCharacter(character);
        if (name == null)
            return null;

        if (!forceRefresh && ReadCache(name, lang) is { } cached && DateTime.UtcNow - cached.CreatedUtc < _cacheLifetime)
            return cached;

        if (!IsConfigured)
            throw new InvalidOperationException("Claude API key is not configured");

        await _gate.WaitAsync();
        try
        {
            // поки чекали, хтось інший міг уже згенерувати
            if (!forceRefresh && ReadCache(name, lang) is { } fresh && DateTime.UtcNow - fresh.CreatedUtc < _cacheLifetime)
                return fresh;

            var text = await GenerateAsync(name, role!, lang);
            WriteCache(name, lang, text);
            return new Guide(name, role!, text, DateTime.UtcNow, false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private (string? Name, string? Role) ResolveCharacter(string query)
    {
        var q = CatalogSyncService.Key(query);
        foreach (var (list, role) in new[] { (_store.SurvivorPerks, "survivor"), (_store.KillerPerks, "killer") })
        {
            var match = list.Where(p => !p.IsGeneral).Select(p => p.name).Distinct()
                .FirstOrDefault(n => CatalogSyncService.Key(n) == q || CatalogSyncService.Key(n).Contains(q));
            if (match != null && q.Length > 0)
                return (match, role);
        }
        return (null, null);
    }

    private async Task<string> GenerateAsync(string name, string role, string lang)
    {
        var perks = (role == "killer" ? _store.KillerPerks : _store.SurvivorPerks)
            .Where(p => p.name == name).Select(p => p.perk).ToList();
        var descriptions = await PerkDescriptionsAsync(perks);

        var otz = new List<string>();
        try
        {
            otz = (await OtzParser.LoadEverythingAsync())
                .Where(b => b.Role == role && (role == "survivor" || b.Section.Contains(name, StringComparison.OrdinalIgnoreCase)))
                .Select(b => $"{b.Section} · {b.BuildName}: {string.Join(", ", b.Perks)}")
                .Take(role == "killer" ? 8 : 0)   // для вижилих білди не залежать від персонажа
                .ToList();
        }
        catch { /* без Отздарви теж можна */ }

        var language = lang switch { "ua" => "Ukrainian", "fr" => "French", _ => "English" };

        var context = new StringBuilder();
        context.AppendLine($"Character: {name} ({role}) in Dead by Daylight.");
        context.AppendLine("Their unique perks:");
        foreach (var p in perks)
            context.AppendLine($"- {p}: {descriptions.GetValueOrDefault(p, "(no description)")}");
        if (otz.Count > 0)
        {
            context.AppendLine("Otzdarva's recommended builds for this killer:");
            otz.ForEach(b => context.AppendLine("- " + b));
        }

        var prompt = $"""
            {context}
            Write a short guide for players on a small Discord server, in {language}.
            Search the web for current community advice (Reddit r/deadbydaylight, YouTube and Twitch creators such as Otzdarva, the DBD wiki) so the guide reflects the current patch, not old info.

            Sections, each 2-4 short bullet points:
            {(role == "killer"
                ? "1. How to play as them (power basics, key tips)\n2. Recommended perks (name the perks, say why)\n3. How survivors play against them\n4. Tips for beginners"
                : "1. What their perks are good for and when to bring them\n2. Perks that combine well with them\n3. Tips for beginners")}

            Format for a Discord embed: bold section titles (**Title**), "•" bullets, no tables, no links, no citations.
            Keep the whole answer under 3000 characters. Use the English names of perks and powers so players can find them in the game.
            Answer with the guide only, no preface.
            """;

        var client = new AnthropicClient { ApiKey = _apiKey };
        var messages = new List<BetaMessageParam> { new BetaUserMessageParam { Content = prompt } };
        var text = new StringBuilder();

        // Пошук у мережі виконується на боці Anthropic; якщо відповідь "на паузі" — продовжуємо
        for (int turn = 0; turn < 3; turn++)
        {
            var request = new MessageCreateParams
            {
                Model = _model,
                MaxTokens = 16000,
                OutputConfig = new BetaOutputConfig { Effort = Effort.Medium },
                Tools = [new BetaWebSearchTool20260318 { MaxUses = 5 }],
                Messages = messages,
            };
            // Opus/Sonnet/Fable: якщо модель відмовить, сервер сам перепитає іншу. Для Haiku цього немає.
            if (!_model.Contains("haiku"))
                request = request with { Betas = ["server-side-fallback-2026-07-01"], Fallbacks = new Default() };

            BetaMessage response = await client.Beta.Messages.Create(request);

            foreach (var block in response.Content)
                if (block.TryPickText(out BetaTextBlock? t))
                    text.Append(t.Text);

            if (response.StopReason == "refusal")
                throw new Exception("Claude declined to write this guide");
            if (response.StopReason != "pause_turn")
                break;

            messages.Add(new BetaAssistantMessageParam { Content = response.Content.Select(b => new BetaContentBlockParam(b.Json)).ToList() });
        }

        var result = text.ToString().Trim();
        if (result.Length == 0)
            throw new Exception("Empty guide");
        return result;
    }

    private async Task<Dictionary<string, string>> PerkDescriptionsAsync(List<string> perks)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var all = await Http.GetFromJsonAsync<Dictionary<string, ApiPerk>>($"{_apiBase}/perks");
            foreach (var p in all?.Values ?? Enumerable.Empty<ApiPerk>())
                if (p.name != null && perks.Contains(p.name, StringComparer.OrdinalIgnoreCase))
                    result[p.name] = System.Text.RegularExpressions.Regex.Replace(p.description ?? "", "<[^>]+>", " ");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[GUIDE] Perk descriptions unavailable: {ex.Message}");
        }
        return result;
    }

    private Guide? ReadCache(string name, string lang)
    {
        using var conn = _db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT role, text, created_at FROM guide_cache WHERE character = $c AND lang = $l;";
        cmd.Parameters.AddWithValue("$c", name);
        cmd.Parameters.AddWithValue("$l", lang);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;
        return new Guide(name, r.GetString(0), r.GetString(1),
            DateTime.Parse(r.GetString(2), null, System.Globalization.DateTimeStyles.RoundtripKind), true);
    }

    private void WriteCache(string name, string lang, string text)
    {
        var role = _store.KillerPerks.Any(p => p.name == name) ? "killer" : "survivor";
        using var conn = _db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"INSERT INTO guide_cache (character, lang, role, text, created_at) VALUES ($c, $l, $r, $t, $d)
                            ON CONFLICT(character, lang) DO UPDATE SET role = $r, text = $t, created_at = $d;";
        cmd.Parameters.AddWithValue("$c", name);
        cmd.Parameters.AddWithValue("$l", lang);
        cmd.Parameters.AddWithValue("$r", role);
        cmd.Parameters.AddWithValue("$t", text);
        cmd.Parameters.AddWithValue("$d", DateTime.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    private class ApiPerk
    {
        public string? name { get; set; }
        public string? description { get; set; }
    }
}
