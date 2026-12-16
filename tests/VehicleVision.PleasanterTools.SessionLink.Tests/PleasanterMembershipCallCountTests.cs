using System.Net;
using System.Text;

namespace VehicleVision.PleasanterTools.SessionLink.Tests;

public sealed class PleasanterMembershipCallCountTests
{
    private static readonly string[] Cookies = [".AspNetCore.Cookies=session"];

    private static async Task<(SessionResult Session, PleasanterSsoClient Sso, CountingHandler Http)> VerifiedAsync(string userRow = DefaultRow)
    {
        var http = new CountingHandler { UserRow = userRow };
        var sso = new PleasanterSsoClient(new PleasanterSsoOptions { BaseUrl = new Uri("https://pleasanter.test/") }, http);
        var session = await sso.VerifyAsync(Cookies);
        Assert.Equal(SessionCheck.Verified, session.Status);
        http.Paths.Clear();
        return (session, sso, http);
    }

    private const string DefaultRow = """{"UserId":42,"LoginId":"u","TenantId":1,"DeptId":7,"DeptCode":"D7"}""";

    [Fact]
    public async Task 部署のIDだけなら追加の呼び出しは0回で_本人確認の応答を再利用する()
    {
        var (session, sso, http) = await VerifiedAsync();
        using var _ = sso;
        var result = await sso.GetMembershipAsync(Cookies, 1, session, MembershipScope.DepartmentId);
        Assert.Equal(MembershipCheck.Found, result.Status);
        Assert.Equal([new PleasanterDepartment(7, "", "")], result.Membership!.Departments);
        Assert.Empty(result.Membership.Groups);
        Assert.Empty(http.Paths);
    }

    [Fact]
    public async Task グループだけなら1回()
    {
        var (session, sso, http) = await VerifiedAsync();
        using var _ = sso;
        var result = await sso.GetMembershipAsync(Cookies, 1, session, MembershipScope.Groups);
        Assert.Equal([new PleasanterGroup(3, "G3")], result.Membership!.Groups);
        Assert.Empty(result.Membership.Departments);
        Assert.Equal(["/api/groups/get"], http.Paths.ToArray());
    }

    [Fact]
    public async Task 名前もグループも要るなら2回で_usersは呼び直さない()
    {
        var (session, sso, http) = await VerifiedAsync();
        using var _ = sso;
        var result = await sso.GetMembershipAsync(Cookies, 1, session, MembershipScope.All);
        Assert.Equal([new PleasanterDepartment(7, "D7", "営業")], result.Membership!.Departments);
        Assert.Equal([new PleasanterGroup(3, "G3")], result.Membership.Groups);
        Assert.Equivalent(new[] { "/api/depts/get", "/api/groups/get" }, http.Paths.ToArray());
    }

    [Fact]
    public async Task 部署のない利用者は名前を要求しても部署を呼ばない()
    {
        var (session, sso, http) = await VerifiedAsync("""{"UserId":42,"LoginId":"u","TenantId":1,"DeptId":0}""");
        using var _ = sso;
        var result = await sso.GetMembershipAsync(Cookies, 1, session, MembershipScope.DepartmentName);
        Assert.Empty(result.Membership!.Departments);
        Assert.Empty(http.Paths);
    }

    [Fact]
    public async Task 再利用でもテナントが確認済みと違えば失敗し_何も呼ばない()
    {
        var (session, sso, http) = await VerifiedAsync();
        using var _ = sso;
        Assert.Equal(MembershipCheck.Failed, (await sso.GetMembershipAsync(Cookies, 2, session, MembershipScope.All)).Status);
        Assert.Empty(http.Paths);
    }

    [Fact]
    public async Task 本人確認に成功していない結果は再利用せず失敗にする()
    {
        var (_, sso, http) = await VerifiedAsync();
        using var __ = sso;
        Assert.Equal(MembershipCheck.Failed,
            (await sso.GetMembershipAsync(Cookies, 1, new SessionResult(SessionCheck.NotLoggedIn), MembershipScope.All)).Status);
        Assert.Empty(http.Paths);
    }

    [Fact]
    public async Task 部署IDが本人確認の応答に無いときは従来どおりusersを呼ぶ()
    {
        var (_, sso, http) = await VerifiedAsync("""{"UserId":42,"LoginId":"u","TenantId":1}""");
        using var __ = sso;
        var withoutDept = new SessionResult(SessionCheck.Verified, 42, "u", 1); // DeptId 不明
        var result = await sso.GetMembershipAsync(Cookies, 1, withoutDept, MembershipScope.Groups);
        Assert.Equal(MembershipCheck.Found, result.Status);
        Assert.Equal(["/api/users/get", "/api/groups/get"], http.Paths.ToArray());
    }

    [Fact]
    public async Task 規則の評価は本人確認を再利用し_グループの1回だけ呼ぶ()
    {
        var (session, sso, http) = await VerifiedAsync();
        using var _ = sso;
        var rules = new LoginPolicyRules { };
        var outcome = await sso.EvaluateLoginPolicyAsync(Cookies, 1, session, rules);
        Assert.Equal(MembershipCheck.Found, outcome.Membership);
        Assert.Equal(["/api/groups/get"], http.Paths.ToArray());
    }

    [Fact]
    public async Task 従来の口は同じ結果を返す()
    {
        var (_, sso, http) = await VerifiedAsync();
        using var __ = sso;
        var result = await sso.GetMembershipAsync(Cookies, 1, 42);
        Assert.Equal([new PleasanterDepartment(7, "D7", "営業")], result.Membership!.Departments);
        Assert.Equal([new PleasanterGroup(3, "G3")], result.Membership.Groups);
        Assert.Equal("/api/users/get", http.Paths[0]);
        Assert.Equal(3, http.Paths.Count);
    }

    private sealed class CountingHandler : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];
        public string UserRow { get; init; } = DefaultRow;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            lock (Paths)
            {
                Paths.Add(path);
            }
            var data = path switch
            {
                "/api/users/get" => UserRow,
                "/api/depts/get" => """{"DeptId":7,"DeptCode":"D7","DeptName":"営業"}""",
                "/api/groups/get" => """{"GroupId":3,"GroupName":"G3"}""",
                _ => throw new InvalidOperationException(path)
            };
            var body = "{\"StatusCode\":200,\"Response\":{\"TotalCount\":1,\"Data\":[" + data + "]}}";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
