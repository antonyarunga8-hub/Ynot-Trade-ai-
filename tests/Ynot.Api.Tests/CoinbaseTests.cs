using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Ynot.Api;

public class CoinbaseTests
{
    sealed class Slow(string body) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            await Task.Delay(TimeSpan.FromSeconds(12), ct);
            return new(HttpStatusCode.OK) { Content = new StringContent(body) };
        }
    }
    static CoinbaseMarketData Market(string body) => new(new(new Slow(body)) { BaseAddress = new("https://example.test/"), Timeout = TimeSpan.FromSeconds(30) }, NullLogger<CoinbaseMarketData>.Instance);

    [Fact] public async Task Slow_history_is_waited_for()
    {
        var from = DateTimeOffset.FromUnixTimeSeconds(3600);
        Assert.Single(await Market("[[3600,1,4,2,3,10]]").GetCandles("BTC-USD", 3600, from, from.AddHours(1), TestContext.Current.CancellationToken));
    }

    [Fact] public async Task A_slow_quote_is_given_up_instead_of_shown_late() =>
        Assert.Equal("PROVIDER_UNAVAILABLE", (await Assert.ThrowsAsync<ApiError>(() => Market("{}").GetQuote("BTC-USD", TestContext.Current.CancellationToken))).Code);
}
