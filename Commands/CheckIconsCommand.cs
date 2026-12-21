using Discord.WebSocket;
using DBDPerkBot.Services;
using System.IO;
using System.Linq;

namespace DBDPerkBot.Commands;

public class CheckIconsCommand
{
    private readonly PerkStore _store;
    private readonly string _assetsPath;

    public CheckIconsCommand(PerkStore store)
    {
        _store = store;
        _assetsPath = Path.Combine(AppContext.BaseDirectory, "assets", "Perks");
    }

    public async Task Execute(IBotContext ctx, string args)
    {

        try
        {
            if (!Directory.Exists(_assetsPath))
            {
                await ctx.ReplyAsync($"❌ Assets folder not found: `{_assetsPath}`");
                return;
            }

            var files = Directory.GetFiles(_assetsPath)
                .Select(f => Normalize(Path.GetFileName(f)))
                .ToHashSet();

            var missing = new List<string>();

            foreach (var perk in _store.SurvivorPerks)
            {
                var name = Normalize(perk.image);
                if (!files.Contains(name))
                    missing.Add(perk.image);
            }

            if (missing.Count == 0)
            {
                await ctx.ReplyAsync("✅ Усі іконки знайдені!");
                return;
            }

            // якщо мало — виводимо в чат
            if (missing.Count <= 20)
            {
                string report = "⚠️ Відсутні іконки:\n```\n" + string.Join("\n", missing) + "\n```";
                await ctx.ReplyAsync(report);
                return;
            }

            // якщо багато — зберігаємо у файл і шлемо
            var filePath = Path.Combine(Path.GetTempPath(), "missing_icons.txt");
            await File.WriteAllLinesAsync(filePath, missing);

            await ctx.ReplyFileAsync(filePath, "📦 Багато відсутніх іконок — дивись файл");

            File.Delete(filePath);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ERROR][CheckIcons] {ex}");
            await ctx.ReplyAsync("❌ Error in !checkicons — check console.");
        }
    }

    private string Normalize(string s) =>
    s.ToLower()
     .Replace("iconperks", "")
     .Replace("iconsperks", "")
     .Replace("iconperk", "")
     .Replace("iconsperk", "")
     .Replace("t_ui_iconperks", "")
     .Replace("t_iconperks", "")
     .Replace("t_ui_iconsperks", "")
     .Replace("t_iconsperks", "")
     .Replace("_", "")
     .Replace("-", "")
     .Replace(" ", "")
     .Replace(".png", "")
     .Replace(".jpg", "")
     .Replace(".jpeg", "")
     .Trim();

}