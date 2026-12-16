using System.Net;
using System.Security.Claims;
using System.Text;

namespace VehicleVision.PleasanterTools.SessionLink.Tests;

public sealed class PleasanterSsoTests
{
    private static readonly string[] Cookies = [".AspNetCore.Cookies=session; .AspNetCore.CookiesC1=chunk; private=ignored"];

    [Theory]
    [InlineData(",\"Name\":\" 山田 太郎 \"", "山田 太郎")]
    [InlineData(",\"Name\":\" \"", null)]
    [InlineData(",\"Name\":42", null)]
    [InlineData("", null)]
    public async Task 確認済み本人行の表示名を表示用途として返す(string nameProperty, string? expected)
    {
        var body = $$$"""{"StatusCode":200,"Response":{"TotalCount":1,"Data":[{"UserId":42,"TenantId":1,"LoginId":"user"{{{nameProperty}}}}]}}""";
        using var handler = new DisplayNameResponseHandler(body);
        using var sso = new PleasanterSsoClient(
            new PleasanterSsoOptions { BaseUrl = new Uri("https://pleasanter.test/") }, handler);

        var result = await sso.VerifyAsync(Cookies);

        Assert.Equal(SessionCheck.Verified, result.Status);
        Assert.Equal("user", result.LoginId);
        Assert.Equal(expected, result.DisplayName);
    }

    private sealed class DisplayNameResponseHandler(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            });
    }

    [Fact]
    public async Task 既定は発行機能が無効で問い合わせもしない()
    {
        using var http = new TestHandler();
        using var sso = Create(http);
        Assert.Equal(ApiKeyRequirement.Disabled, await sso.EnsureApiKeyAsync(Cookies, 1, http, confirmedUserId: 42));
        Assert.Equal(0, http.Verifications);
        Assert.Equal(0, http.Issuances);
    }

    [Fact]
    public async Task 未発行の本人が確認したときだけ発行して状態を読み直す()
    {
        using var http = new TestHandler();
        using var sso = Create(http, requireApiKey: true);
        Assert.Equal(ApiKeyRequirement.ConfirmationRequired, await sso.EnsureApiKeyAsync(Cookies, 1, http));
        Assert.Equal(ApiKeyRequirement.Unavailable, await sso.EnsureApiKeyAsync(Cookies, 2, http, confirmedUserId: 42));
        Assert.Equal(ApiKeyRequirement.Unavailable, await sso.EnsureApiKeyAsync(Cookies, 1, http, confirmedUserId: 99));
        Assert.Equal(0, http.Issuances);

        var results = await Task.WhenAll(
            sso.EnsureApiKeyAsync(Cookies, 1, http, confirmedUserId: 42),
            sso.EnsureApiKeyAsync(Cookies, 1, http, confirmedUserId: 42));
        Assert.All(results, value => Assert.Equal(ApiKeyRequirement.Ready, value));
        Assert.Equal(1, http.Issuances);
        Assert.Equal(ApiKeyRequirement.Ready, await sso.EnsureApiKeyAsync(Cookies, 1, http));
    }

    [Fact]
    public async Task HTTP成功だけでは発行済みと判断しない()
    {
        using var http = new TestHandler { PersistKey = false };
        using var sso = Create(http, requireApiKey: true);
        Assert.Equal(ApiKeyRequirement.Unavailable, await sso.EnsureApiKeyAsync(Cookies, 1, http, confirmedUserId: 42));
        Assert.Equal(1, http.Issuances);
    }

    [Fact]
    public async Task 強度が不足する既存キーは再発行しない()
    {
        var policy = new PleasanterApiKeyPolicy { MinimumLength = 100, RequirePleasanterFormat = true };
        using var http = new TestHandler { ExistingStatus = ApiKeyStatus.InsufficientStrength, ExpectedPolicy = policy };
        using var sso = Create(http, requireApiKey: true, policy);
        Assert.Equal(ApiKeyRequirement.InsufficientStrength, await sso.EnsureApiKeyAsync(Cookies, 1, http, confirmedUserId: 42));
        Assert.Equal(0, http.Issuances);
    }

    [Fact]
    public async Task SSOだけでも分割Cookieと確定済みIPで本人を照合できる()
    {
        using var http = new TestHandler { ExpectedIp = "2001:db8::4" };
        using var sso = Create(http);
        Assert.Equal(new SessionResult(SessionCheck.Verified, 42, "user", 1),
            await sso.VerifyAsync(Cookies, IPAddress.Parse(http.ExpectedIp)));
        Assert.Equal(SessionCheck.NotLoggedIn, (await sso.VerifyAsync(["private=ignored"])).Status);
        Assert.Equal(1, http.Verifications);
        Assert.Equal(0, http.Issuances);
    }

    [Fact]
    public async Task セッション引き継ぎはアプリが許可した本人をサインインさせる()
    {
        using var http = new TestHandler();
        using var sso = Create(http);
        using var cancellation = new CancellationTokenSource();
        var handoff = new PleasanterSessionHandoff(sso);
        var appPrincipal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "app-42")], "AppCookie"));
        ClaimsPrincipal? signedIn = null;

        var result = await handoff.TrySignInAsync(Cookies, appIsAuthenticated: false, suppressAutomaticSignIn: false,
            (session, token) =>
            {
                Assert.Equal(new SessionResult(SessionCheck.Verified, 42, "user", 1), session);
                Assert.Equal(cancellation.Token, token);
                return Task.FromResult<ClaimsPrincipal?>(appPrincipal);
            },
            (principal, token) =>
            {
                Assert.Equal(cancellation.Token, token);
                signedIn = principal;
                return Task.CompletedTask;
            }, cancellationToken: cancellation.Token);

        Assert.Equal(SessionHandoffResult.SignedIn, result);
        Assert.Same(appPrincipal, signedIn);
        Assert.Equal(1, http.Verifications);
        Assert.Equal(0, http.Issuances);
    }

    [Theory]
    [InlineData(true, false, HttpStatusCode.OK, SessionHandoffResult.AlreadySignedIn, 0)]
    [InlineData(false, true, HttpStatusCode.OK, SessionHandoffResult.Suppressed, 0)]
    [InlineData(false, false, HttpStatusCode.Unauthorized, SessionHandoffResult.PleasanterSignInRequired, 1)]
    [InlineData(false, false, HttpStatusCode.Forbidden, SessionHandoffResult.VerificationFailed, 1)]
    [InlineData(false, false, HttpStatusCode.ServiceUnavailable, SessionHandoffResult.VerificationFailed, 1)]
    public async Task 本人確認前に終了する場合はアプリ認証を呼ばない(bool authenticated, bool suppressed,
        HttpStatusCode status, SessionHandoffResult expected, int verifications)
    {
        using var http = new TestHandler { VerificationStatusCode = status };
        using var sso = Create(http);
        var handoff = new PleasanterSessionHandoff(sso);

        Assert.Equal(expected, await handoff.TrySignInAsync(Cookies, authenticated, suppressed,
            (_, _) => throw new InvalidOperationException(), (_, _) => throw new InvalidOperationException()));
        Assert.Equal(verifications, http.Verifications);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task アプリに許可されない本人にはログインを発行しない(bool anonymousPrincipal)
    {
        using var http = new TestHandler();
        using var sso = Create(http);
        var handoff = new PleasanterSessionHandoff(sso);
        ClaimsPrincipal? principal = anonymousPrincipal ? new ClaimsPrincipal(new ClaimsIdentity()) : null;

        Assert.Equal(SessionHandoffResult.AccessDenied, await handoff.TrySignInAsync(Cookies,
            appIsAuthenticated: false, suppressAutomaticSignIn: false,
            (_, _) => Task.FromResult(principal), (_, _) => throw new InvalidOperationException()));
        Assert.Equal(1, http.Verifications);
    }

    [Theory]
    [InlineData(PleasanterDbms.SqlServer, "[Users]", "[ApiKey]", "[TenantId]", "[UserId]")]
    [InlineData(PleasanterDbms.PostgreSql, "\"Users\"", "\"ApiKey\"", "\"TenantId\"", "\"UserId\"")]
    [InlineData(PleasanterDbms.MySql, "`Users`", "`ApiKey`", "`TenantId`", "`UserId`")]
    public void DBMSごとに引用した読み取りSQLでキーの有無だけを取得する(
        PleasanterDbms dbms, string table, string key, string tenant, string user)
    {
        var query = PleasanterApiKeyStatusStore.BuildQuery(dbms);
        Assert.StartsWith("SELECT ", query, StringComparison.Ordinal);
        Assert.Contains($"CASE WHEN {key} IS NULL OR LTRIM(RTRIM({key})) = '' THEN 1", query);
        Assert.Contains("< @minimum OR (@standard = 1 AND NOT", query);
        Assert.Contains($"ELSE 3 END FROM {table}", query);
        Assert.EndsWith($"WHERE {tenant} = @tenant AND {user} = @user", query, StringComparison.Ordinal);
    }

    [Fact]
    public void 転送用Cookieは認証Cookieと分割だけを返す()
    {
        using var sso = Create(new TestHandler());
        Assert.Equal(".AspNetCore.Cookies=session; .AspNetCore.CookiesC1=chunk", sso.GetForwardingCookie(Cookies));
    }

    [Fact]
    public void 転送用Cookieは複数ヘッダーをまとめSessionGuidとアプリのCookieを除く()
    {
        using var sso = Create(new TestHandler());
        string[] headers =
        [
            "app=secret; Pleasanter_SessionGuid=guid; .AspNetCore.Cookies=a",
            ".AspNetCore.CookiesC1=b; .AspNetCore.CookiesC2=c; .AspNetCore.CookiesX=x; .AspNetCore.Cookies2=y"
        ];
        Assert.Equal(".AspNetCore.Cookies=a; .AspNetCore.CookiesC1=b; .AspNetCore.CookiesC2=c", sso.GetForwardingCookie(headers));
    }

    [Theory]
    [InlineData("")]
    [InlineData("app=secret; Pleasanter_SessionGuid=guid")]
    [InlineData(".AspNetCore.Cookies=")]
    [InlineData(".aspnetcore.cookies=lower")]
    public void 転送用Cookieは認証Cookieがなければnullを返す(string header)
    {
        using var sso = Create(new TestHandler());
        Assert.Null(sso.GetForwardingCookie([header]));
        Assert.Null(sso.GetForwardingCookie([]));
        Assert.Null(sso.GetForwardingCookie([null!]));
    }

    [Theory]
    [InlineData(".AspNetCore.Cookies=a\r\nX-Injected: 1")]
    [InlineData(".AspNetCore.Cookies=a\tb")]
    [InlineData(".AspNetCore.Cookies=a b")]
    [InlineData(".AspNetCore.Cookies=a,b")]
    [InlineData(".AspNetCore.Cookies=a\u00e9")]
    public void 転送用Cookieは制御文字や区切りを含む値を拒否する(string header)
    {
        using var sso = Create(new TestHandler());
        Assert.Null(sso.GetForwardingCookie([header]));
    }

    [Fact]
    public void 転送用Cookieは長すぎる場合に返さない()
    {
        using var sso = Create(new TestHandler());
        Assert.Null(sso.GetForwardingCookie([".AspNetCore.Cookies=" + new string('a', 9000)]));
    }

    [Fact]
    public void 転送用Cookieは設定したCookie名に従う()
    {
        using var sso = new PleasanterSsoClient(new PleasanterSsoOptions
        {
            BaseUrl = new Uri("https://test.example/app/"),
            CookieName = "custom.auth"
        }, new TestHandler());
        Assert.Equal("custom.auth=v; custom.authC1=w",
            sso.GetForwardingCookie(["custom.auth=v; .AspNetCore.Cookies=x; custom.authC1=w; Pleasanter_SessionGuid=g"]));
    }

    private static PleasanterSsoClient Create(TestHandler handler, bool requireApiKey = false,
        PleasanterApiKeyPolicy? policy = null) =>
        new(new PleasanterSsoOptions
        {
            BaseUrl = new Uri("https://test.example/app/"),
            RequireApiKey = requireApiKey,
            ApiKeyPolicy = policy ?? new()
        }, handler);

    private sealed class TestHandler : HttpMessageHandler, IPleasanterApiKeyStatusStore
    {
        private int issued;
        private int issuances;
        private int verifications;
        public int Issuances => Volatile.Read(ref issuances);
        public int Verifications => Volatile.Read(ref verifications);
        public string? ExpectedIp { get; init; }
        public HttpStatusCode VerificationStatusCode { get; init; } = HttpStatusCode.OK;
        public bool PersistKey { get; init; } = true;
        public ApiKeyStatus ExistingStatus { get; init; } = ApiKeyStatus.Missing;
        public PleasanterApiKeyPolicy ExpectedPolicy { get; init; } = new();

        public Task<ApiKeyStatus> ReadAsync(int tenantId, int userId, string loginId, PleasanterApiKeyPolicy policy,
            CancellationToken cancellationToken)
        {
            Assert.Equal((1, 42, "user"), (tenantId, userId, loginId));
            Assert.Equal(ExpectedPolicy, policy);
            return Task.FromResult(Volatile.Read(ref issued) == 1 ? ApiKeyStatus.Ready : ExistingStatus);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal(".AspNetCore.Cookies=session; .AspNetCore.CookiesC1=chunk", Assert.Single(request.Headers.GetValues("Cookie")));
            Assert.Equal(ExpectedIp, request.Headers.TryGetValues("X-Forwarded-For", out var values) ? Assert.Single(values) : null);
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            if (request.RequestUri!.AbsolutePath == "/app/api/users/get")
            {
                Interlocked.Increment(ref verifications);
                Assert.Contains("Own", body, StringComparison.Ordinal);
                return new(VerificationStatusCode)
                {
                    Content = new StringContent(
                        """{"StatusCode":200,"Response":{"TotalCount":1,"Data":[{"UserId":42,"LoginId":"user","TenantId":1}]}}""",
                        Encoding.UTF8, "application/json")
                };
            }
            Assert.Equal("/app/users/createapikey", request.RequestUri.AbsolutePath);
            Assert.Equal("ControlId=CreateApiKey", body);
            Interlocked.Increment(ref issuances);
            await Task.Yield();
            if (PersistKey)
            {
                Interlocked.Exchange(ref issued, 1);
            }
            return new(HttpStatusCode.OK) { Content = new StringContent("ignored") };
        }
    }
}
