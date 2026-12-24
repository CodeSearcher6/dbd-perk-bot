using DBDPerkBot.Services;
using Xunit;

namespace DBDPerkBot.Tests;

public class NewsTextTests
{
    [Fact]
    public void StripsBbCodeAndImages()
    {
        var text = NewsService.Summarize("[img src=\"https://x/y.png\"][/img][b]Patch[/b] notes [url=https://a]here[/url]", 200);
        Assert.DoesNotContain("[", text);
        Assert.Contains("Patch notes", text);
    }

    [Fact]
    public void Classifies()
    {
        Assert.Equal("patch", NewsService.Classify("Live Balance Update | December 17", new()));
        Assert.Equal("news", NewsService.Classify("Hello", new()));
    }
}
