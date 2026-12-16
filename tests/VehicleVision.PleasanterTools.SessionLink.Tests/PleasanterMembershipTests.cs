using System.Net;
using System.Text;

namespace VehicleVision.PleasanterTools.SessionLink.Tests;

public sealed class PleasanterMembershipTests
{
    private static readonly string[] Cookies = [".AspNetCore.Cookies=session; private=ignored"];

    private static string Rows(string data)
    {
        var count = data == "" ? 0 : data.Split("},{").Length;
        return "{\"StatusCode\":200,\"Response\":{\"TotalCount\":" + count + ",\"Data\":[" + data + "]}}";
    }

    [Fact]
    public async Task 本人の組織とグループを取り本人のIDだけを問い合わせる()
    {
        using var http = new Handler();
        using var sso = Create(http);
        var result = await sso.GetMembershipAsync(Cookies, 1, 42);
        Assert.Equal(MembershipCheck.Found, result.Status);
        Assert.Equal([new PleasanterDepartment(7, "D7", "営業")], result.Membership!.Departments);
        Assert.Equal([new PleasanterGroup(3, "G3"), new PleasanterGroup(4, "G4")], result.Membership.Groups);
        // 本人確認の後、部署とグループは同時に呼ぶので順序は問わない。
        Assert.Equal("/app/api/users/get", http.Paths[0]);
        Assert.Equivalent(new[] { "/app/api/depts/get", "/app/api/groups/get" }, http.Paths.Skip(1).ToArray());
        Assert.Contains("\"GroupMembers\":\"[42]\"", http.Bodies[http.Paths.IndexOf("/app/api/groups/get")]);
        Assert.Contains("Own", http.Bodies[0]);
        Assert.Contains("Own", http.Bodies[http.Paths.IndexOf("/app/api/depts/get")]);
        Assert.All(http.Cookies, c => Assert.Equal(".AspNetCore.Cookies=session", c));
    }

    [Fact]
    public async Task 組織がない利用者は組織の問い合わせをしない()
    {
        using var http = new Handler { UserRow = """{"UserId":42,"LoginId":"u","TenantId":1,"DeptId":0,"DeptCode":""}""" };
        using var sso = Create(http);
        var result = await sso.GetMembershipAsync(Cookies, 1, 42);
        Assert.Empty(result.Membership!.Departments);
        Assert.Equal(["/app/api/users/get", "/app/api/groups/get"], http.Paths.ToArray());
    }

    [Fact]
    public async Task 確認済みの本人やテナントと一致しなければ失敗しグループを問い合わせない()
    {
        using var http = new Handler();
        using var sso = Create(http);
        Assert.Equal(MembershipCheck.Failed, (await sso.GetMembershipAsync(Cookies, 1, 99)).Status);
        Assert.Equal(MembershipCheck.Failed, (await sso.GetMembershipAsync(Cookies, 2, 42)).Status);
        Assert.DoesNotContain("/app/api/groups/get", http.Paths);
    }

    [Fact]
    public async Task 認証Cookieがなければ通信しない()
    {
        using var http = new Handler();
        using var sso = Create(http);
        Assert.Equal(MembershipCheck.NotLoggedIn, (await sso.GetMembershipAsync(["private=x"], 1, 42)).Status);
        Assert.Empty(http.Paths);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, MembershipCheck.NotLoggedIn)]
    [InlineData(HttpStatusCode.Forbidden, MembershipCheck.ApiUnavailable)]
    [InlineData(HttpStatusCode.Found, MembershipCheck.Failed)]
    [InlineData(HttpStatusCode.InternalServerError, MembershipCheck.Failed)]
    public async Task ステータスに応じた結果を返す(HttpStatusCode status, MembershipCheck expected)
    {
        using var http = new Handler { Status = status };
        using var sso = Create(http);
        Assert.Equal(expected, (await sso.GetMembershipAsync(Cookies, 1, 42)).Status);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"StatusCode":500,"Response":{"TotalCount":0,"Data":[]}}""")]
    [InlineData("""{"StatusCode":200,"Response":{"TotalCount":5,"Data":[{"GroupId":3}]}}""")]
    [InlineData("""{"StatusCode":200,"Response":{"TotalCount":1,"Data":[{"GroupName":"x"}]}}""")]
    [InlineData("""{"StatusCode":200,"Response":{"TotalCount":1,"Data":[{"GroupId":0}]}}""")]
    public async Task グループの応答が不正または一部しか読めなければ失敗にする(string body)
    {
        using var http = new Handler { GroupsBody = body };
        using var sso = Create(http);
        Assert.Equal(MembershipCheck.Failed, (await sso.GetMembershipAsync(Cookies, 1, 42)).Status);
    }

    [Fact]
    public async Task グループがなければ空の一覧を返し重複は除く()
    {
        using var http = new Handler { GroupsBody = Rows("") };
        using var sso = Create(http);
        Assert.Empty((await sso.GetMembershipAsync(Cookies, 1, 42)).Membership!.Groups);
        http.GroupsBody = Rows("""{"GroupId":3,"GroupName":"a"},{"GroupId":3,"GroupName":"a"}""");
        Assert.Single((await sso.GetMembershipAsync(Cookies, 1, 42)).Membership!.Groups);
    }

    [Fact]
    public async Task 取得用のインターフェースは分離されている()
    {
        using var http = new Handler();
        using var sso = Create(http);
        IPleasanterMembershipSource source = new FixedSource();
        Assert.Equal(MembershipCheck.Found, (await source.ReadAsync(1, 42, null, null, CancellationToken.None)).Status);
        Assert.NotNull(sso);
    }

    private static PleasanterSsoClient Create(Handler handler) =>
        new(new PleasanterSsoOptions { BaseUrl = new Uri("https://test.example/app/") }, handler);

    private sealed class FixedSource : IPleasanterMembershipSource
    {
        public Task<MembershipResult> ReadAsync(int tenantId, int confirmedUserId, string? forwardingCookie, IPAddress? trustedClientIp,
            CancellationToken cancellationToken) =>
            Task.FromResult(new MembershipResult(MembershipCheck.Found, new PleasanterMembership([], [])));
    }

    private sealed class Handler : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];
        public List<string> Bodies { get; } = [];
        public List<string> Cookies { get; } = [];
        public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;
        public string UserRow { get; init; } = """{"UserId":42,"LoginId":"u","TenantId":1,"DeptId":7,"DeptCode":"D7"}""";
        public string GroupsBody { get; set; } = Rows("""{"GroupId":3,"GroupName":"G3"},{"GroupId":4,"GroupName":"G4"}""");

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var requestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            lock (Paths)
            {
                Paths.Add(request.RequestUri!.AbsolutePath);
                Bodies.Add(requestBody);
                Cookies.Add(Assert.Single(request.Headers.GetValues("Cookie")));
            }
            var body = request.RequestUri.AbsolutePath switch
            {
                "/app/api/users/get" => Rows(UserRow),
                "/app/api/depts/get" => Rows("""{"DeptId":7,"DeptCode":"D7","DeptName":"営業"}"""),
                "/app/api/groups/get" => GroupsBody,
                _ => throw new InvalidOperationException()
            };
            return new(Status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
