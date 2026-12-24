using Xunit;

namespace DBDPerkBot.Tests;

public class UkrainianTextTests
{
    [Fact]
    public void NoKnownMistakesInUkrainianTexts()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "DBDPerkBot.csproj")))
            dir = dir.Parent;
        var text = File.ReadAllText(Path.Combine(dir!.FullName, "assets", "Locales", "ua.json"));

        // "вижилий" → "вцілілий", "відмічати" → "позначати", "невірний" → "неправильний"
        foreach (var bad in new[] { "вижил", "Вижил", "відміч", "Відміч", "відміть", "Відміть", "відміт", "евірн", "валідн" })
            Assert.DoesNotContain(bad, text);
    }
}
