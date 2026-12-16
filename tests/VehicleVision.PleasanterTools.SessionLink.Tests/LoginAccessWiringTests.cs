using System.Net;
using System.Text;

namespace VehicleVision.PleasanterTools.SessionLink.Tests;

// 本人確認の結果から、許可・拒否の一覧を評価する口（Issue #48）。
// Core.Web の AllowedDeptIds・AllowedGroupIds（どちらかに当てはまれば許可・どちらも空なら確かめない）と同じ判定になること。
public sealed class LoginAccessWiringTests
{
    private static readonly string[] Cookies = [".AspNetCore.Cookies=session"];

    private static async Task<(SessionResult Session, PleasanterSsoClient Sso, Handler Http)> VerifiedAsync(Handler? handler = null)
    {
        var http = handler ?? new Handler();
        var sso = new PleasanterSsoClient(new PleasanterSsoOptions { BaseUrl = new Uri("https://pleasanter.test/") }, http);
        var session = await sso.VerifyAsync(Cookies);
        Assert.Equal(SessionCheck.Verified, session.Status);
        http.Paths.Clear();
        return (session, sso, http);
    }

    [Fact]
    public async Task 規則が空なら所属を取らずに通す()
    {
        var (session, sso, http) = await VerifiedAsync();
        using var _ = sso;
        var outcome = await sso.EvaluateLoginAccessAsync(Cookies, 1, session, new LoginAccessRules());
        Assert.True(outcome.Allowed);
        Assert.Null(outcome.Membership);
        Assert.Empty(http.Paths);
    }

    [Fact]
    public async Task 許可する部署に当てはまれば通し_追加の呼び出しは0回()
    {
        var (session, sso, http) = await VerifiedAsync();
        using var _ = sso;
        var outcome = await sso.EvaluateLoginAccessAsync(Cookies, 1, session,
            new LoginAccessRules { Allow = new LoginAccessRule { Depts = [7] } });
        Assert.True(outcome.Allowed);
        Assert.Equal(MembershipCheck.Found, outcome.Membership);
        Assert.Empty(http.Paths);
    }

    [Fact]
    public async Task 部署にもグループにも当てはまらなければ拒否する()
    {
        var (session, sso, http) = await VerifiedAsync();
        using var _ = sso;
        var outcome = await sso.EvaluateLoginAccessAsync(Cookies, 1, session,
            new LoginAccessRules { Allow = new LoginAccessRule { Depts = [8], Groups = [99] } });
        Assert.False(outcome.Allowed);
        Assert.Equal(LoginAccessEvaluator.NotAllowedReason, outcome.Decision.Reason);
        Assert.Equal(["/api/groups/get"], http.Paths.ToArray());
    }

    [Fact]
    public async Task 許可するグループに当てはまれば通す()
    {
        var (session, sso, http) = await VerifiedAsync();
        using var _ = sso;
        var outcome = await sso.EvaluateLoginAccessAsync(Cookies, 1, session,
            new LoginAccessRules { Allow = new LoginAccessRule { Depts = [8], Groups = [3] } });
        Assert.True(outcome.Allowed);
        Assert.Equal(["/api/groups/get"], http.Paths.ToArray());
    }

    [Fact]
    public async Task 所属を取れなければ拒否に倒す()
    {
        var (session, sso, _) = await VerifiedAsync(new Handler { GroupsStatus = HttpStatusCode.Forbidden });
        using var __ = sso;
        var outcome = await sso.EvaluateLoginAccessAsync(Cookies, 1, session,
            new LoginAccessRules { Allow = new LoginAccessRule { Groups = [3] } });
        Assert.False(outcome.Allowed);
        Assert.Equal(LoginAccessOutcome.MembershipUnavailableReason, outcome.Decision.Reason);
        Assert.Equal(MembershipCheck.ApiUnavailable, outcome.Membership);
    }

    [Fact]
    public async Task 規則が空でも_本人確認が済んでいない結果とテナントの違いは拒否する()
    {
        var (session, sso, http) = await VerifiedAsync();
        using var _ = sso;
        var notVerified = await sso.EvaluateLoginAccessAsync(Cookies, 1, new SessionResult(SessionCheck.NotLoggedIn), new LoginAccessRules());
        Assert.False(notVerified.Allowed);
        var otherTenant = await sso.EvaluateLoginAccessAsync(Cookies, 2, session, new LoginAccessRules());
        Assert.False(otherTenant.Allowed);
        Assert.Equal(LoginAccessOutcome.MembershipUnavailableReason, otherTenant.Decision.Reason);
        Assert.Empty(http.Paths);
    }

    [Fact]
    public async Task 拒否の一覧は許可に勝つ()
    {
        var (session, sso, _) = await VerifiedAsync();
        using var __ = sso;
        var outcome = await sso.EvaluateLoginAccessAsync(Cookies, 1, session, new LoginAccessRules
        {
            Allow = new LoginAccessRule { Depts = [7] },
            Deny = new LoginAccessRule { Users = [42] },
        });
        Assert.False(outcome.Allowed);
        Assert.Equal(LoginAccessEvaluator.DeniedReason, outcome.Decision.Reason);
    }

    internal sealed class Handler : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];
        public HttpStatusCode GroupsStatus { get; init; } = HttpStatusCode.OK;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            lock (Paths)
            {
                Paths.Add(path);
            }
            if (path == "/api/groups/get" && GroupsStatus != HttpStatusCode.OK)
            {
                return Task.FromResult(new HttpResponseMessage(GroupsStatus));
            }
            var data = path switch
            {
                "/api/users/get" => """{"UserId":42,"LoginId":"u","TenantId":1,"DeptId":7}""",
                "/api/groups/get" => """{"GroupId":3,"GroupName":"G3"}""",
                _ => throw new InvalidOperationException(path)
            };
            var body = "{\"StatusCode\":200,\"Response\":{\"TotalCount\":1,\"Data\":[" + data + "]}}";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
