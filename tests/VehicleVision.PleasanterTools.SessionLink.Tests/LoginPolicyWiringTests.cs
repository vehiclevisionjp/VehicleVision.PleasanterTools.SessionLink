using System.Net;
using System.Security.Claims;
using System.Text;

namespace VehicleVision.PleasanterTools.SessionLink.Tests;

public sealed class LoginPolicyWiringTests
{
    private static readonly string[] Cookies = [".AspNetCore.Cookies=session; private=ignored"];

    private static readonly LoginPolicyRules AllowGroup3 = new()
    {
        Groups = new Dictionary<int, LoginPolicyEffect> { [3] = LoginPolicyEffect.Allow }
    };

    private static readonly LoginPolicyRules DenyAll = new() { Tenant = LoginPolicyEffect.Deny };

    private static readonly ClaimsPrincipal AppPrincipal =
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "app-42")], "AppCookie"));

    [Fact]
    public async Task まとめた口は所属を取って許可を返す()
    {
        using var http = new Handler();
        using var sso = Create(http);
        var outcome = await sso.EvaluateLoginPolicyAsync(Cookies, 1, 42, AllowGroup3);
        Assert.True(outcome.Allowed);
        Assert.Equal(MembershipCheck.Found, outcome.Membership);
        Assert.Equal(LoginPolicyLevel.Group, outcome.Decision.Level);
        Assert.Equal(3, outcome.Decision.TargetId);
        Assert.Contains("\"GroupMembers\":\"[42]\"", http.Bodies[^1]);
    }

    [Fact]
    public async Task まとめた口は規則で拒否し理由を返す()
    {
        using var http = new Handler();
        using var sso = Create(http);
        var outcome = await sso.EvaluateLoginPolicyAsync(Cookies, 1, 42, DenyAll);
        Assert.False(outcome.Allowed);
        Assert.Equal(LoginPolicyLevel.Tenant, outcome.Decision.Level);
        Assert.False(string.IsNullOrEmpty(outcome.Decision.Reason));
    }

    [Fact]
    public async Task 管理者条件は本人確認結果の旗を要求する()
    {
        using var http = new Handler();
        using var sso = Create(http);
        var rules = AllowGroup3 with { RequireTenantManager = true };
        var session = new SessionResult(SessionCheck.Verified, 42, "test", 1) { DeptId = 2 };

        Assert.Equal(LoginPolicyLevel.TenantManagerRequirement,
            (await sso.EvaluateLoginPolicyAsync(Cookies, 1, 42, rules)).Decision.Level);
        Assert.Equal(LoginPolicyLevel.TenantManagerRequirement,
            (await sso.EvaluateLoginPolicyAsync(Cookies, 1, session, rules)).Decision.Level);
        Assert.Empty(http.Paths);
        Assert.True((await sso.EvaluateLoginPolicyAsync(Cookies, 1, session with { TenantManager = true }, rules)).Allowed);
    }

    [Fact]
    public async Task ORはテナント管理者でもツリーの許可でも通す()
    {
        using var http = new Handler();
        using var sso = Create(http);
        var rules = AllowGroup3 with { TenantManagerOrLoginPolicy = true };
        var session = new SessionResult(SessionCheck.Verified, 42, "test", 1) { DeptId = 2 };
        Assert.True((await sso.EvaluateLoginPolicyAsync(Cookies, 1, session, rules)).Allowed);
        var manager = session with { TenantManager = true };
        var deniedByTree = DenyAll with { TenantManagerOrLoginPolicy = true };
        Assert.False((await sso.EvaluateLoginPolicyAsync(Cookies, 1, session, deniedByTree)).Allowed);
        Assert.Equal(LoginPolicyLevel.TenantManagerGrant,
            (await sso.EvaluateLoginPolicyAsync(Cookies, 1, manager, deniedByTree)).Decision.Level);
        Assert.False((await sso.EvaluateLoginPolicyAsync(Cookies, 2, manager, deniedByTree)).Allowed);
    }

    [Fact]
    public async Task 特権ユーザーは確認済みテナントと完全一致するログインIDの組だけ通す()
    {
        using var http = new Handler();
        using var sso = Create(http);
        var rules = DenyAll with { RequireTenantManager = true, PrivilegedTenantId = 1, PrivilegedUsers = ["test"] };
        var session = new SessionResult(SessionCheck.Verified, 42, "test", 1) { DeptId = 2 };
        Assert.Equal(LoginPolicyLevel.PrivilegedUser,
            (await sso.EvaluateLoginPolicyAsync(Cookies, 1, session, rules)).Decision.Level);
        Assert.False((await sso.EvaluateLoginPolicyAsync(Cookies, 1, session with { LoginId = "TEST" }, rules)).Allowed);
        Assert.False((await sso.EvaluateLoginPolicyAsync(Cookies, 2, session, rules)).Allowed);
        Assert.False((await sso.EvaluateLoginPolicyAsync(Cookies, 1, session with { Status = SessionCheck.Failed }, rules)).Allowed);
        Assert.Empty(http.Paths);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, MembershipCheck.NotLoggedIn)]
    [InlineData(HttpStatusCode.Forbidden, MembershipCheck.ApiUnavailable)]
    [InlineData(HttpStatusCode.InternalServerError, MembershipCheck.Failed)]
    public async Task まとめた口は所属を取れなければ許可する規則でも拒否する(HttpStatusCode status, MembershipCheck expected)
    {
        using var http = new Handler { Status = status };
        using var sso = Create(http);
        var outcome = await sso.EvaluateLoginPolicyAsync(Cookies, 1, 42, new LoginPolicyRules { Tenant = LoginPolicyEffect.Allow });
        Assert.False(outcome.Allowed);
        Assert.Equal(expected, outcome.Membership);
        Assert.Equal(LoginPolicyLevel.None, outcome.Decision.Level);
    }

    [Fact]
    public async Task まとめた口は本人やテナントが一致しなければ拒否する()
    {
        using var http = new Handler();
        using var sso = Create(http);
        var rules = new LoginPolicyRules { Tenant = LoginPolicyEffect.Allow };
        Assert.False((await sso.EvaluateLoginPolicyAsync(Cookies, 1, 99, rules)).Allowed);
        Assert.False((await sso.EvaluateLoginPolicyAsync(Cookies, 2, 42, rules)).Allowed);
        Assert.DoesNotContain("/app/api/groups/get", http.Paths);
    }

    [Fact]
    public async Task つないだ口は許可なら規則の後にauthorizeを呼びサインインする()
    {
        using var http = new Handler();
        using var sso = Create(http);
        var handoff = new PleasanterSessionHandoff(sso);
        var order = new List<string>();
        ClaimsPrincipal? signedIn = null;

        var outcome = await handoff.TrySignInDetailedAsync(Cookies, false, false,
            (_, _) => { order.Add("authorize"); return Task.FromResult<ClaimsPrincipal?>(AppPrincipal); },
            (p, _) => { signedIn = p; return Task.CompletedTask; },
            (s, _) => { order.Add("policy"); Assert.Equal(42, s.UserId); return Task.FromResult<LoginPolicyRules?>(AllowGroup3); });

        Assert.Equal(SessionHandoffResult.SignedIn, outcome.Result);
        Assert.True(outcome.Policy!.Allowed);
        Assert.Same(AppPrincipal, signedIn);
        Assert.Equal(["policy", "authorize"], order);
    }

    [Fact]
    public async Task つないだ口は拒否ならauthorizeを呼ばずAccessDeniedで理由を載せる()
    {
        using var http = new Handler();
        using var sso = Create(http);
        var handoff = new PleasanterSessionHandoff(sso);
        var authorized = 0;

        var outcome = await handoff.TrySignInDetailedAsync(Cookies, false, false,
            (_, _) => { authorized++; return Task.FromResult<ClaimsPrincipal?>(AppPrincipal); },
            (_, _) => throw new InvalidOperationException(),
            (_, _) => Task.FromResult<LoginPolicyRules?>(DenyAll));

        Assert.Equal(SessionHandoffResult.AccessDenied, outcome.Result);
        Assert.Equal(LoginPolicyLevel.Tenant, outcome.Policy!.Decision.Level);
        Assert.Equal(0, authorized);

        var plain = await handoff.TrySignInAsync(Cookies, false, false,
            (_, _) => { authorized++; return Task.FromResult<ClaimsPrincipal?>(AppPrincipal); },
            (_, _) => throw new InvalidOperationException(),
            (_, _) => Task.FromResult<LoginPolicyRules?>(DenyAll));
        Assert.Equal(SessionHandoffResult.AccessDenied, plain);
        Assert.Equal(0, authorized);
    }

    [Fact]
    public async Task つないだ口は所属を取れなければ拒否しauthorizeを呼ばない()
    {
        using var http = new Handler { GroupsStatus = HttpStatusCode.InternalServerError };
        using var sso = Create(http);
        var handoff = new PleasanterSessionHandoff(sso);
        var authorized = 0;

        var outcome = await handoff.TrySignInDetailedAsync(Cookies, false, false,
            (_, _) => { authorized++; return Task.FromResult<ClaimsPrincipal?>(AppPrincipal); },
            (_, _) => throw new InvalidOperationException(),
            (_, _) => Task.FromResult<LoginPolicyRules?>(new LoginPolicyRules { Tenant = LoginPolicyEffect.Allow }));

        Assert.Equal(SessionHandoffResult.AccessDenied, outcome.Result);
        Assert.Equal(MembershipCheck.Failed, outcome.Policy!.Membership);
        Assert.Equal(0, authorized);
    }

    [Fact]
    public async Task つないだ口は規則がnullなら拒否する()
    {
        using var http = new Handler();
        using var sso = Create(http);
        var handoff = new PleasanterSessionHandoff(sso);
        var result = await handoff.TrySignInAsync(Cookies, false, false,
            (_, _) => throw new InvalidOperationException(), (_, _) => throw new InvalidOperationException(),
            (_, _) => Task.FromResult<LoginPolicyRules?>(null));
        Assert.Equal(SessionHandoffResult.AccessDenied, result);
        Assert.DoesNotContain("/app/api/groups/get", http.Paths);
    }

    [Fact]
    public async Task つないだ口は本人確認前の終了では規則を呼ばない()
    {
        using var http = new Handler { Status = HttpStatusCode.Unauthorized };
        using var sso = Create(http);
        var handoff = new PleasanterSessionHandoff(sso);
        Assert.Equal(SessionHandoffResult.PleasanterSignInRequired, await handoff.TrySignInAsync(Cookies, false, false,
            (_, _) => throw new InvalidOperationException(), (_, _) => throw new InvalidOperationException(),
            (_, _) => throw new InvalidOperationException()));
        Assert.Equal(SessionHandoffResult.AlreadySignedIn, await handoff.TrySignInAsync(Cookies, true, false,
            (_, _) => throw new InvalidOperationException(), (_, _) => throw new InvalidOperationException(),
            (_, _) => throw new InvalidOperationException()));
    }

    [Fact]
    public async Task 規則を渡さない従来の呼び出しは所属を取らずに動く()
    {
        using var http = new Handler();
        using var sso = Create(http);
        var handoff = new PleasanterSessionHandoff(sso);
        ClaimsPrincipal? signedIn = null;

        var result = await handoff.TrySignInAsync(Cookies, false, false,
            (_, _) => Task.FromResult<ClaimsPrincipal?>(AppPrincipal),
            (p, _) => { signedIn = p; return Task.CompletedTask; });

        Assert.Equal(SessionHandoffResult.SignedIn, result);
        Assert.Same(AppPrincipal, signedIn);
        Assert.Equal(["/app/api/users/get"], http.Paths);
    }

    private static PleasanterSsoClient Create(Handler handler) =>
        new(new PleasanterSsoOptions { BaseUrl = new Uri("https://test.example/app/") }, handler);

    private sealed class Handler : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];
        public List<string> Bodies { get; } = [];
        public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;
        public HttpStatusCode GroupsStatus { get; init; } = HttpStatusCode.OK;

        private static string Rows(string data) =>
            "{\"StatusCode\":200,\"Response\":{\"TotalCount\":" + (data == "" ? 0 : data.Split("},{").Length) + ",\"Data\":[" + data + "]}}";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            Paths.Add(path);
            Bodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            var status = path == "/app/api/groups/get" ? GroupsStatus : Status;
            var body = path switch
            {
                "/app/api/users/get" => Rows("""{"UserId":42,"LoginId":"u","TenantId":1,"DeptId":7,"DeptCode":"D7"}"""),
                "/app/api/depts/get" => Rows("""{"DeptId":7,"DeptCode":"D7","DeptName":"営業"}"""),
                "/app/api/groups/get" => Rows("""{"GroupId":3,"GroupName":"G3"},{"GroupId":4,"GroupName":"G4"}"""),
                _ => throw new InvalidOperationException()
            };
            return new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
