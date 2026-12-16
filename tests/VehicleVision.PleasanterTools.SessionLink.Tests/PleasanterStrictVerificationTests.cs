using System.Net;
using System.Text;

namespace VehicleVision.PleasanterTools.SessionLink.Tests;

public sealed class PleasanterStrictVerificationTests
{
    private static readonly string[] Cookies = [".AspNetCore.Cookies=session"];
    private const string Valid = """{"StatusCode":200,"Response":{"TotalCount":1,"Data":[{"UserId":42,"TenantId":1,"LoginId":"user"}]}}""";
    private const string NoTenant = """{"StatusCode":200,"Response":{"TotalCount":1,"Data":[{"UserId":42,"LoginId":"user"}]}}""";

    private static async Task<SessionResult> RunAsync(HttpStatusCode status, string body, string? mediaType, bool strict)
    {
        using var handler = new FixedHandler(status, body, mediaType);
        using var sso = new PleasanterSsoClient(new PleasanterSsoOptions
        {
            BaseUrl = new Uri("https://pleasanter.test/"),
            StrictVerification = strict
        }, handler);
        return await sso.VerifyAsync(Cookies);
    }

    [Fact]
    public async Task 厳格なとき200でもJSONでない応答は成功にしない()
    {
        var result = await RunAsync(HttpStatusCode.OK, Valid, "text/html", strict: true);
        Assert.Equal(SessionCheck.Failed, result.Status);
        Assert.Equal(SessionFailureReason.NotJson, result.FailureReason);
    }

    [Fact]
    public async Task 既定ではContentTypeを問わず従来どおり成功する()
    {
        var result = await RunAsync(HttpStatusCode.OK, Valid, "text/plain", strict: false);
        Assert.Equal(SessionCheck.Verified, result.Status);
        Assert.Equal(SessionFailureReason.None, result.FailureReason);
    }

    [Fact]
    public async Task 厳格なときTenantIdの無い応答を拒否し_既定では通す()
    {
        var strict = await RunAsync(HttpStatusCode.OK, NoTenant, "application/json", strict: true);
        Assert.Equal(SessionCheck.Failed, strict.Status);
        Assert.Equal(SessionFailureReason.UnexpectedShape, strict.FailureReason);

        var loose = await RunAsync(HttpStatusCode.OK, NoTenant, "application/json", strict: false);
        Assert.Equal(SessionCheck.Verified, loose.Status);
        Assert.Null(loose.TenantId);
    }

    [Fact]
    public async Task 厳格なときTenantIdがあれば成功する()
    {
        var result = await RunAsync(HttpStatusCode.OK, Valid, "application/json; charset=utf-8", strict: true);
        Assert.Equal(SessionCheck.Verified, result.Status);
        Assert.Equal(1, result.TenantId);
    }

    [Theory]
    [InlineData(HttpStatusCode.Found, SessionFailureReason.Redirect)]
    [InlineData(HttpStatusCode.MovedPermanently, SessionFailureReason.Redirect)]
    [InlineData(HttpStatusCode.InternalServerError, SessionFailureReason.UnexpectedStatus)]
    public async Task リダイレクトと想定外のステータスは理由つきで失敗する(HttpStatusCode status, SessionFailureReason reason)
    {
        var result = await RunAsync(status, "", "text/html", strict: false);
        Assert.Equal(SessionCheck.Failed, result.Status);
        Assert.Equal(reason, result.FailureReason);
    }

    [Theory]
    [InlineData("""{"StatusCode":200,"Response":{"TotalCount":2,"Data":[{},{}]}}""", SessionFailureReason.NotSingle)]
    [InlineData("""{"StatusCode":200,"Response":{"TotalCount":0,"Data":[]}}""", SessionFailureReason.NotSingle)]
    [InlineData("""{"StatusCode":200,"Response":{"TotalCount":1,"Data":[{"UserId":0,"LoginId":"u"}]}}""", SessionFailureReason.UnexpectedShape)]
    [InlineData("<html>", SessionFailureReason.UnexpectedShape)]
    public async Task 形の違う応答は理由コードを返す(string body, SessionFailureReason reason)
    {
        var result = await RunAsync(HttpStatusCode.OK, body, "application/json", strict: false);
        Assert.Equal(SessionCheck.Failed, result.Status);
        Assert.Equal(reason, result.FailureReason);
    }

    [Fact]
    public void 大きすぎる応答は理由コードを返す()
    {
        Assert.Equal(SessionFailureReason.ResponseTooLarge, PleasanterSessionVerifierProbe.ParseNull());
    }

    [Fact]
    public async Task 通信できないときと時間切れは理由が分かれる()
    {
        using var down = new ThrowingHandler(new HttpRequestException("down"));
        using var sso = new PleasanterSsoClient(new PleasanterSsoOptions { BaseUrl = new Uri("https://pleasanter.test/") }, down);
        Assert.Equal(SessionFailureReason.Unreachable, (await sso.VerifyAsync(Cookies)).FailureReason);

        using var slow = new SlowHandler();
        using var slowSso = new PleasanterSsoClient(
            new PleasanterSsoOptions { BaseUrl = new Uri("https://pleasanter.test/"), Timeout = TimeSpan.FromMilliseconds(50) }, slow);
        Assert.Equal(SessionFailureReason.Timeout, (await slowSso.VerifyAsync(Cookies)).FailureReason);
    }

    [Fact]
    public void Cookieの値は1つあたり4096文字までで_超えれば転送しない()
    {
        using var sso = new PleasanterSsoClient(new PleasanterSsoOptions { BaseUrl = new Uri("https://pleasanter.test/") }, new FixedHandler(HttpStatusCode.OK, "", null));
        Assert.NotNull(sso.GetForwardingCookie([".AspNetCore.Cookies=" + new string('a', 4096)]));
        Assert.Null(sso.GetForwardingCookie([".AspNetCore.Cookies=" + new string('a', 4097)]));
        // 分割Cookieの合計が8192を超えれば従来どおり返さない。
        Assert.Null(sso.GetForwardingCookie([".AspNetCore.Cookies=" + new string('a', 4096) + "; .AspNetCore.CookiesC1=" + new string('b', 4096)]));
    }

    [Fact]
    public void 値の上限は設定で変えられる()
    {
        using var sso = new PleasanterSsoClient(new PleasanterSsoOptions
        {
            BaseUrl = new Uri("https://pleasanter.test/"),
            MaxCookieValueLength = 10
        }, new FixedHandler(HttpStatusCode.OK, "", null));
        Assert.NotNull(sso.GetForwardingCookie([".AspNetCore.Cookies=" + new string('a', 10)]));
        Assert.Null(sso.GetForwardingCookie([".AspNetCore.Cookies=" + new string('a', 11)]));
    }

    [Fact]
    public void 追加した認証Cookie名とその分割も転送し_ほかは除く()
    {
        using var sso = new PleasanterSsoClient(new PleasanterSsoOptions
        {
            BaseUrl = new Uri("https://pleasanter.test/"),
            AdditionalCookieNames = ["second.auth"]
        }, new FixedHandler(HttpStatusCode.OK, "", null));
        Assert.Equal(".AspNetCore.Cookies=a; second.auth=b; second.authC1=c",
            sso.GetForwardingCookie([".AspNetCore.Cookies=a; other=x; second.auth=b; second.authC1=c; Pleasanter_SessionGuid=g"]));
    }

    private static class PleasanterSessionVerifierProbe
    {
        public static SessionFailureReason ParseNull() => PleasanterSessionVerifier.Parse(null).FailureReason;
    }

    private sealed class FixedHandler(HttpStatusCode status, string body, string? mediaType) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8) };
            response.Content.Headers.ContentType = mediaType is null ? null : System.Net.Http.Headers.MediaTypeHeaderValue.Parse(mediaType);
            return Task.FromResult(response);
        }
    }

    private sealed class ThrowingHandler(Exception error) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => throw error;
    }

    private sealed class SlowHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
            return new(HttpStatusCode.OK);
        }
    }
}
