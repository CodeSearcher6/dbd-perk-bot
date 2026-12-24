using System.Net;
using DBDPerkBot.Services;
using Xunit;

namespace DBDPerkBot.Tests;

public class TrickyUserAgentTests
{
    private class UaCheck : HttpMessageHandler
    {
        public string? UserAgent;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            UserAgent = request.Headers.UserAgent.ToString();
            // як справжній tricky: без User-Agent — 403
            if (string.IsNullOrEmpty(UserAgent))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"x\":{\"name\":\"Small Game\",\"description\":\"Hello\"}}")
            });
        }
    }

    [Fact]
    public async Task PerkDescriptionsSendUserAgent()
    {
        using var env = new TestEnv();
        var handler = new UaCheck();
        var info = new PerkInfoService(env.Config, handler);
        Assert.Equal("Hello", await info.DescriptionAsync("Small Game"));
        Assert.Contains("AdaBongDiscordBot", handler.UserAgent);
    }
}
