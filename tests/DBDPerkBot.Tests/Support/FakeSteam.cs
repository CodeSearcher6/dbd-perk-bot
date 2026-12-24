using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;

namespace DBDPerkBot.Tests;

/// <summary>Підставляє відповідь Steam News API замість справжнього запиту.</summary>
internal sealed class FakeSteam : HttpMessageHandler
{
    private readonly Func<string> _body;
    public int Calls { get; private set; }
    public FakeSteam(Func<string> body) => _body = body;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Calls++;
        Assert.Contains("appid=381210", request.RequestUri!.Query);
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(_body(), Encoding.UTF8, "application/json"),
        });
    }

    public static string Json(params (string Gid, string Title, long Date, string Contents)[] items)
        => JsonSerializer.Serialize(new
        {
            appnews = new
            {
                appid = 381210,
                newsitems = items.Select(i => new { gid = i.Gid, title = i.Title, date = i.Date, contents = i.Contents, tags = new[] { "patchnotes" } }),
            },
        });
}
