using System.Net;
using System.Text;

namespace VehicleVision.PleasanterTools.SessionLink.Tests;

// 未ログインの理由（Cookie が届いていないのか、Pleasanter が未ログインと答えたのか）を区別できること（#53）。
public sealed class PleasanterNotLoggedInReasonTests
{
    private static PleasanterSsoClient Create(CountingHandler handler, int maxCookieValueLength = PleasanterSessionCookies.DefaultMaxValueLength) =>
        new(new PleasanterSsoOptions
        {
            BaseUrl = new Uri("https://pleasanter.test/"),
            MaxCookieValueLength = maxCookieValueLength
        }, handler);

    [Fact]
    public void 既存の列挙値の数値は変えない()
    {
        Assert.Equal(0, (int)SessionFailureReason.None);
        Assert.Equal(1, (int)SessionFailureReason.Redirect);
        Assert.Equal(2, (int)SessionFailureReason.NotJson);
        Assert.Equal(3, (int)SessionFailureReason.UnexpectedStatus);
        Assert.Equal(4, (int)SessionFailureReason.ResponseTooLarge);
        Assert.Equal(5, (int)SessionFailureReason.Timeout);
        Assert.Equal(6, (int)SessionFailureReason.Unreachable);
        Assert.Equal(7, (int)SessionFailureReason.UnexpectedShape);
        Assert.Equal(8, (int)SessionFailureReason.NotSingle);
        Assert.Equal(9, (int)SessionFailureReason.NoCookie);
        Assert.Equal(10, (int)SessionFailureReason.Unauthorized);
        Assert.Equal(11, (int)SessionFailureReason.UserUnavailable);
    }

    [Theory]
    [InlineData("private=ignored")]
    [InlineData("")]
    [InlineData(".AspNetCore.Cookies=bad value")]
    public async Task 転送できるCookieが無いときはNoCookieで問い合わせない(string header)
    {
        using var handler = new CountingHandler(HttpStatusCode.OK);
        using var sso = Create(handler);
        var result = await sso.VerifyAsync([header]);
        Assert.Equal(SessionCheck.NotLoggedIn, result.Status);
        Assert.Equal(SessionFailureReason.NoCookie, result.FailureReason);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task 値が長すぎるCookieもNoCookieにする()
    {
        using var handler = new CountingHandler(HttpStatusCode.OK);
        using var sso = Create(handler, maxCookieValueLength: 4);
        var result = await sso.VerifyAsync([".AspNetCore.Cookies=12345"]);
        Assert.Equal(SessionCheck.NotLoggedIn, result.Status);
        Assert.Equal(SessionFailureReason.NoCookie, result.FailureReason);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task HTTP401はUnauthorizedにする()
    {
        using var handler = new CountingHandler(HttpStatusCode.Unauthorized);
        using var sso = Create(handler);
        var result = await sso.VerifyAsync([".AspNetCore.Cookies=session"]);
        Assert.Equal(SessionCheck.NotLoggedIn, result.Status);
        Assert.Equal(SessionFailureReason.Unauthorized, result.FailureReason);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task HTTP403は従来どおり理由なしのApiUnavailable()
    {
        using var handler = new CountingHandler(HttpStatusCode.Forbidden);
        using var sso = Create(handler);
        var result = await sso.VerifyAsync([".AspNetCore.Cookies=session"]);
        Assert.Equal(SessionCheck.ApiUnavailable, result.Status);
        Assert.Equal(SessionFailureReason.None, result.FailureReason);
    }

    [Fact]
    public async Task 本文のStatusCode401は従来どおりFailedのUnexpectedShape()
    {
        using var handler = new CountingHandler(HttpStatusCode.OK, """{"StatusCode":401,"Message":"x"}""");
        using var sso = Create(handler);
        var result = await sso.VerifyAsync([".AspNetCore.Cookies=session"]);
        Assert.Equal(SessionCheck.Failed, result.Status);
        Assert.Equal(SessionFailureReason.UnexpectedShape, result.FailureReason);
    }

    [Fact]
    public async Task 引き継ぎの結果は従来どおりPleasanterSignInRequired()
    {
        using var handler = new CountingHandler(HttpStatusCode.Unauthorized);
        using var sso = Create(handler);
        var handoff = new PleasanterSessionHandoff(sso);
        var result = await handoff.TrySignInAsync([".AspNetCore.Cookies=session"], false, false,
            (_, _) => throw new InvalidOperationException("呼ばれない"), (_, _) => Task.CompletedTask);
        Assert.Equal(SessionHandoffResult.PleasanterSignInRequired, result);
    }

    private sealed class CountingHandler(HttpStatusCode status, string body = "") : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
