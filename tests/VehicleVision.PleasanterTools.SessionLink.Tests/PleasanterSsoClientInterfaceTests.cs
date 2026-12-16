using System.Net;
using System.Security.Claims;

namespace VehicleVision.PleasanterTools.SessionLink.Tests;

// 差し替え口（IPleasanterSsoClient）で、アプリの試験が偽の本人確認を使えること（#52）。
public sealed class PleasanterSsoClientInterfaceTests
{
    private static readonly string[] Cookies = [".AspNetCore.Cookies=session"];

    [Fact]
    public void PleasanterSsoClientは差し替え口を実装する()
    {
        using var sso = new PleasanterSsoClient(new PleasanterSsoOptions { BaseUrl = new Uri("https://pleasanter.test/") });
        IPleasanterSsoClient client = sso;
        Assert.Equal(".AspNetCore.Cookies=session", client.GetForwardingCookie(Cookies));
    }

    [Fact]
    public void 差し替え口はPleasanterSsoClientの公開メソッドをすべて持つ()
    {
        // 後から PleasanterSsoClient に公開メソッドを足したときに、差し替え口への追加漏れを見つける（破棄は含めない）。
        static string Signature(System.Reflection.MethodInfo method) =>
            $"{method.ReturnType} {method.Name}({string.Join(",", method.GetParameters().Select(p => p.ParameterType))})";
        var expected = typeof(PleasanterSsoClient)
            .GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName && m.Name != nameof(IDisposable.Dispose))
            .Select(Signature)
            .Order();
        var actual = typeof(IPleasanterSsoClient).GetMethods().Select(Signature).Order();
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void 引き継ぎの公開の構築子は1つのまま()
    {
        // DI（Microsoft.Extensions.DependencyInjection）が構築子を選ぶときに、あいまいにならないようにする。
        var constructors = typeof(PleasanterSessionHandoff).GetConstructors();
        var constructor = Assert.Single(constructors);
        Assert.Equal(typeof(PleasanterSsoClient), Assert.Single(constructor.GetParameters()).ParameterType);
    }

    [Fact]
    public void 差し替え口からの生成はnullを拒否する()
    {
        Assert.Throws<ArgumentNullException>(() => PleasanterSessionHandoff.Create(null!));
    }

    [Fact]
    public async Task 偽の本人確認で引き継ぎを試せる()
    {
        var fake = new FakeSsoClient(new SessionResult(SessionCheck.Verified, 42, "user", 1));
        var handoff = PleasanterSessionHandoff.Create(fake);
        ClaimsPrincipal? signedIn = null;
        var result = await handoff.TrySignInAsync(Cookies, false, false,
            (session, _) => Task.FromResult<ClaimsPrincipal?>(new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, session.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture))], "test"))),
            (principal, _) =>
            {
                signedIn = principal;
                return Task.CompletedTask;
            });
        Assert.Equal(SessionHandoffResult.SignedIn, result);
        Assert.Equal("42", signedIn?.FindFirst(ClaimTypes.NameIdentifier)?.Value);
        Assert.Equal(1, fake.Verifications);
    }

    [Fact]
    public async Task 偽の規則の評価で拒否を試せる()
    {
        var fake = new FakeSsoClient(new SessionResult(SessionCheck.Verified, 42, "user", 1))
        {
            Policy = LoginPolicyOutcome.Denied("試験の拒否")
        };
        var handoff = PleasanterSessionHandoff.Create(fake);
        var outcome = await handoff.TrySignInDetailedAsync(Cookies, false, false,
            (_, _) => throw new InvalidOperationException("呼ばれない"), (_, _) => Task.CompletedTask,
            (_, _) => Task.FromResult<LoginPolicyRules?>(new LoginPolicyRules()));
        Assert.Equal(SessionHandoffResult.AccessDenied, outcome.Result);
        Assert.False(outcome.Policy?.Allowed);
    }

    [Theory]
    [InlineData(SessionCheck.NotLoggedIn, SessionHandoffResult.PleasanterSignInRequired)]
    [InlineData(SessionCheck.ApiUnavailable, SessionHandoffResult.VerificationFailed)]
    [InlineData(SessionCheck.Failed, SessionHandoffResult.VerificationFailed)]
    public async Task 偽の本人確認の結果ごとに引き継ぎの結果が決まる(SessionCheck status, SessionHandoffResult expected)
    {
        var handoff = PleasanterSessionHandoff.Create(new FakeSsoClient(new SessionResult(status)));
        var result = await handoff.TrySignInAsync(Cookies, false, false,
            (_, _) => throw new InvalidOperationException("呼ばれない"), (_, _) => Task.CompletedTask);
        Assert.Equal(expected, result);
    }

    // アプリの試験で書く偽物の例。必要なメンバーだけ意味のある値を返す。
    private sealed class FakeSsoClient(SessionResult session) : IPleasanterSsoClient
    {
        public int Verifications { get; private set; }

        public LoginPolicyOutcome Policy { get; init; } = new(new LoginPolicyDecision(true, LoginPolicyLevel.Tenant, null, "試験の許可"), MembershipCheck.Found);

        public string? GetForwardingCookie(IEnumerable<string> cookieHeaders) => "fake";

        public Task<SessionResult> VerifyAsync(IEnumerable<string> cookieHeaders, IPAddress? trustedClientIp = null,
            CancellationToken cancellationToken = default)
        {
            Verifications++;
            return Task.FromResult(session);
        }

        public Task<MembershipResult> GetMembershipAsync(IEnumerable<string> cookieHeaders, int tenantId, int confirmedUserId,
            IPAddress? trustedClientIp = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new MembershipResult(MembershipCheck.Failed));

        public Task<MembershipResult> GetMembershipAsync(IEnumerable<string> cookieHeaders, int tenantId, SessionResult session,
            MembershipScope scope, IPAddress? trustedClientIp = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new MembershipResult(MembershipCheck.Failed));

        public Task<LoginPolicyOutcome> EvaluateLoginPolicyAsync(IEnumerable<string> cookieHeaders, int tenantId, int confirmedUserId,
            LoginPolicyRules rules, IPAddress? trustedClientIp = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(Policy);

        public Task<LoginPolicyOutcome> EvaluateLoginPolicyAsync(IEnumerable<string> cookieHeaders, int tenantId, SessionResult session,
            LoginPolicyRules rules, IPAddress? trustedClientIp = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(Policy);

        public Task<LoginAccessOutcome> EvaluateLoginAccessAsync(IEnumerable<string> cookieHeaders, int tenantId, SessionResult session,
            LoginAccessRules rules, IPAddress? trustedClientIp = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new LoginAccessOutcome(LoginAccessDecision.Allow));

        public Task<ApiKeyRequirement> EnsureApiKeyAsync(IEnumerable<string> cookieHeaders, int tenantId,
            IPleasanterApiKeyStatusStore store, int? confirmedUserId = null, IPAddress? trustedClientIp = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiKeyRequirement.Disabled);
    }
}
