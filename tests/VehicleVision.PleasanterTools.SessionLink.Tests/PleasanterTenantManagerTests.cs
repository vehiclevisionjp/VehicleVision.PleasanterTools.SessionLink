using System.Net;
using System.Text;

namespace VehicleVision.PleasanterTools.SessionLink.Tests;

// 本人行の TenantManager を SessionResult へ載せる（Issue #46）。
// 応答の形は Pleasanter 1.5.11.0 の実機（2026-12-16）に合わせる: テナント管理者の本人行には "TenantManager":true が載り、
// 一般利用者の本人行には項目そのものが無い（列の ReadAccessControl が ManageTenant のため）。
public sealed class PleasanterTenantManagerTests
{
    private static readonly string[] Cookies = [".AspNetCore.Cookies=session"];

    private static string Body(string extra) =>
        """{"StatusCode":200,"Response":{"TotalCount":1,"Data":[{"TenantId":1,"UserId":42,"LoginId":"user","DeptId":0"""
        + extra + "}]}}";

    private static async Task<SessionResult> RunAsync(string body, bool strict = false)
    {
        using var handler = new FixedHandler(body);
        using var sso = new PleasanterSsoClient(new PleasanterSsoOptions
        {
            BaseUrl = new Uri("https://pleasanter.test/"),
            StrictVerification = strict
        }, handler);
        return await sso.VerifyAsync(Cookies);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task テナント管理者の本人行ならtrueになる(bool strict)
    {
        var result = await RunAsync(Body(""","TenantManager":true"""), strict);
        Assert.Equal(SessionCheck.Verified, result.Status);
        Assert.True(result.TenantManager);
    }

    [Fact]
    public async Task 一般利用者の本人行には項目が無くnullになる()
    {
        var result = await RunAsync(Body(""));
        Assert.Equal(SessionCheck.Verified, result.Status);
        Assert.Null(result.TenantManager);
    }

    [Fact]
    public async Task falseが返ればfalseになる()
    {
        var result = await RunAsync(Body(""","TenantManager":false"""));
        Assert.Equal(SessionCheck.Verified, result.Status);
        Assert.False(result.TenantManager);
    }

    [Theory]
    [InlineData(",\"TenantManager\":\"true\"")]
    [InlineData(""","TenantManager":1""")]
    [InlineData(""","TenantManager":null""")]
    [InlineData(""","TenantManager":{}""")]
    public async Task 真偽値でなければ読み替えずnullにし_本人確認は成功のまま(string extra)
    {
        var result = await RunAsync(Body(extra));
        Assert.Equal(SessionCheck.Verified, result.Status);
        Assert.Null(result.TenantManager);
    }

    [Fact]
    public async Task 本人確認に失敗したときはnull()
    {
        var result = await RunAsync("""{"StatusCode":200,"Response":{"TotalCount":0,"Data":[]}}""");
        Assert.Equal(SessionCheck.Failed, result.Status);
        Assert.Null(result.TenantManager);
    }

    [Fact]
    public void 既存の主コンストラクターで作った結果はnullのまま()
    {
        var result = new SessionResult(SessionCheck.Verified, 42, "user", 1);
        Assert.Null(result.TenantManager);
        Assert.True((result with { TenantManager = true }).TenantManager);
    }

    private sealed class FixedHandler(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            return Task.FromResult(response);
        }
    }
}
