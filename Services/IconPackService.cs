using System.IO.Compression;
using System.Text.Json;

namespace DBDPerkBot.Services;

public class IconPackInfo
{
    public string Name { get; set; } = "";
    public DateTime ImportedAtUtc { get; set; }
    public int Files { get; set; }
}

public class IconPackResult
{
    public IconPackInfo Info { get; set; } = new();
    public int PerksCovered { get; set; }
    public int PerksTotal { get; set; }
    public List<string> NotInPack { get; } = new();
}

/// <summary>
/// Пак іконок перків (напр. з NightLight). Пак імпортується з zip-архіву:
/// беруться лише PNG-іконки перків, а новий імпорт повністю замінює попередній пак,
/// тож для оновлення до нової версії достатньо імпортувати свіжий zip.
/// Файли паку лежать у data/iconpack і не потрапляють у git.
/// </summary>
public class IconPackService
{
    private const long MaxEntryBytes = 5 * 1024 * 1024;      // одна іконка
    private const long MaxTotalBytes = 300L * 1024 * 1024;   // весь розпакований пак

    private readonly PerkStore _store;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(5) };

    public IconPackService(PerkStore store) => _store = store;

    private string InfoFile => Path.Combine(_store.IconPackDir, "pack.json");

    public IconPackInfo? GetInfo()
    {
        try
        {
            return File.Exists(InfoFile)
                ? JsonSerializer.Deserialize<IconPackInfo>(File.ReadAllText(InfoFile))
                : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Імпорт zip за URL (напр. вкладення в Discord).</summary>
    public async Task<IconPackResult> ImportFromUrlAsync(string url, string name, CancellationToken ct = default)
    {
        var tmp = Path.GetTempFileName();
        try
        {
            await using (var src = await _http.GetStreamAsync(url, ct))
            await using (var dst = File.Create(tmp))
                await src.CopyToAsync(dst, ct);

            return await ImportZipAsync(tmp, name, ct);
        }
        finally
        {
            try { File.Delete(tmp); } catch { }
        }
    }

    /// <summary>Імпорт zip з диска. Попередній пак замінюється лише після успішного розпакування.</summary>
    public async Task<IconPackResult> ImportZipAsync(string zipPath, string name, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        var staging = _store.IconPackDir + ".new";
        try
        {
            if (Directory.Exists(staging))
                Directory.Delete(staging, true);
            Directory.CreateDirectory(staging);

            int files = 0;
            long total = 0;

            using (var zip = ZipFile.OpenRead(zipPath))
            {
                foreach (var entry in zip.Entries)
                {
                    if (!IsPerkIcon(entry.FullName) || entry.Length == 0 || entry.Length > MaxEntryBytes)
                        continue;

                    total += entry.Length;
                    if (total > MaxTotalBytes)
                        throw new InvalidOperationException("Icon pack is too large.");

                    // Лише ім'я файлу, без шляхів з архіву (захист від "../")
                    var target = Path.Combine(staging, entry.FullName.Replace('\\', '/').Split('/').Last());
                    if (File.Exists(target))
                        continue;

                    await using var input = entry.Open();
                    await using var output = File.Create(target);
                    await input.CopyToAsync(output, ct);
                    files++;
                }
            }

            if (files == 0)
                throw new InvalidOperationException("No perk icons (iconPerks_*.png) found in the archive.");

            var info = new IconPackInfo { Name = name, ImportedAtUtc = DateTime.UtcNow, Files = files };
            await File.WriteAllTextAsync(Path.Combine(staging, "pack.json"), JsonSerializer.Serialize(info), ct);

            // Заміна старого паку новим
            if (Directory.Exists(_store.IconPackDir))
                Directory.Delete(_store.IconPackDir, true);
            Directory.Move(staging, _store.IconPackDir);

            _store.Reload();
            return BuildResult(info);
        }
        finally
        {
            if (Directory.Exists(staging))
                try { Directory.Delete(staging, true); } catch { }
            _gate.Release();
        }
    }

    /// <summary>Вимкнути пак і повернутися до стандартних іконок.</summary>
    public bool Remove()
    {
        if (!Directory.Exists(_store.IconPackDir))
            return false;

        Directory.Delete(_store.IconPackDir, true);
        _store.Reload();
        return true;
    }

    public IconPackResult? Describe()
    {
        var info = GetInfo();
        return info == null ? null : BuildResult(info);
    }

    private IconPackResult BuildResult(IconPackInfo info)
    {
        var perks = _store.SurvivorPerks.Concat(_store.KillerPerks).ToList();
        var result = new IconPackResult { Info = info, PerksTotal = perks.Count };

        foreach (var p in perks)
        {
            if (_store.HasPackIcon(p.image))
                result.PerksCovered++;
            else
                result.NotInPack.Add(p.perk);
        }

        return result;
    }

    /// <summary>Іконка перка: PNG з назвою iconPerks_/iconsPerks_ (або в папці Perks).</summary>
    private static bool IsPerkIcon(string path)
    {
        if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            return false;

        var normalizedPath = path.Replace('\\', '/').ToLowerInvariant();
        var file = normalizedPath.Split('/').Last();

        return file.Contains("iconperks") || file.Contains("iconsperks") || normalizedPath.Contains("/perks/");
    }
}
