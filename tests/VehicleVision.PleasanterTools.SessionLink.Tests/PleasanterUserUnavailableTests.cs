using System.Net;

namespace VehicleVision.PleasanterTools.SessionLink.Tests;

// Cookie は有効なのに利用者が使えない（無効・ロックアウト・削除）ときの、Pleasanter の 302（ログイン画面への転送）を、
// ほかの転送（URL の誤りなど）と区別できること（#66）。Pleasanter 1.5.11.0 の実機で、Location: /users/login を確認した。
public sealed class PleasanterUserUnavailableTests
{
    private static async Task<SessionResult> VerifyAsync(string baseUrl, string? location, HttpStatusCode status = HttpStatusCode.Found)
    {
        using var handler = new RedirectHandler(status, location);
        using var sso = new PleasanterSsoClient(new PleasanterSsoOptions { BaseUrl = new Uri(baseUrl) }, handler);
        return await sso.VerifyAsync([".AspNetCore.Cookies=session"]);
    }

    [Theory]
    [InlineData("https://pleasanter.test/", "/users/login")]
    [InlineData("https://pleasanter.test/", "/Users/Login")]
    [InlineData("https://pleasanter.test/", "https://pleasanter.test/users/login")]
    [InlineData("https://pleasanter.test/pleasanter/", "/pleasanter/users/login")]
    public async Task 自分のログイン画面への転送はUserUnavailableにする(string baseUrl, string location)
    {
        var result = await VerifyAsync(baseUrl, location);
        Assert.Equal(SessionCheck.Failed, result.Status);
        Assert.Equal(SessionFailureReason.UserUnavailable, result.FailureReason);
    }

    [Theory]
    [InlineData("https://pleasanter.test/", "/users/login?expired=1")]
    [InlineData("https://pleasanter.test/", "/users/login?returnUrl=%2F")]
    [InlineData("https://pleasanter.test/", "/users/login#top")]
    [InlineData("https://pleasanter.test/", "/login")]
    [InlineData("https://pleasanter.test/", "/errors/invalidipaddress")]
    [InlineData("https://pleasanter.test/", "https://idp.test/users/login")]
    [InlineData("https://pleasanter.test/", "http://pleasanter.test/users/login")]
    [InlineData("https://pleasanter.test/pleasanter/", "/users/login")]
    [InlineData("https://pleasanter.test/", "/pleasanter/users/login")]
    public async Task ほかの転送はRedirectのままにする(string baseUrl, string location)
    {
        var result = await VerifyAsync(baseUrl, location);
        Assert.Equal(SessionCheck.Failed, result.Status);
        Assert.Equal(SessionFailureReason.Redirect, result.FailureReason);
    }

    [Fact]
    public async Task 転送先が無い3xxはRedirectのままにする()
    {
        var result = await VerifyAsync("https://pleasanter.test/", null);
        Assert.Equal(SessionCheck.Failed, result.Status);
        Assert.Equal(SessionFailureReason.Redirect, result.FailureReason);
    }

    [Theory]
    [InlineData(HttpStatusCode.MovedPermanently)]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    [InlineData(HttpStatusCode.SeeOther)]
    public async Task 転送の種類によらず自分のログイン画面ならUserUnavailableにする(HttpStatusCode status)
    {
        var result = await VerifyAsync("https://pleasanter.test/", "/users/login", status);
        Assert.Equal(SessionFailureReason.UserUnavailable, result.FailureReason);
    }

    [Fact]
    public async Task 未ログインの401は従来どおりUnauthorizedで区別が付く()
    {
        using var handler = new RedirectHandler(HttpStatusCode.Unauthorized, null);
        using var sso = new PleasanterSsoClient(new PleasanterSsoOptions { BaseUrl = new Uri("https://pleasanter.test/") }, handler);
        var result = await sso.VerifyAsync([".AspNetCore.Cookies=session"]);
        Assert.Equal(SessionCheck.NotLoggedIn, result.Status);
        Assert.Equal(SessionFailureReason.Unauthorized, result.FailureReason);
    }

    private sealed class RedirectHandler(HttpStatusCode status, string? location) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(status);
            if (location is not null)
            {
                response.Headers.TryAddWithoutValidation("Location", location);
            }

            return Task.FromResult(response);
        }
    }
}
