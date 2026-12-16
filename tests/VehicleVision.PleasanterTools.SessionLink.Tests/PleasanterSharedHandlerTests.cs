using System.Net;
using System.Text;

namespace VehicleVision.PleasanterTools.SessionLink.Tests;

// 共有のハンドラーを破棄しない生成方法（Issue #49）。
public sealed class PleasanterSharedHandlerTests
{
    private static readonly string[] Cookies = [".AspNetCore.Cookies=session"];
    private static readonly PleasanterSsoOptions Options = new() { BaseUrl = new Uri("https://pleasanter.test/") };

    [Fact]
    public async Task 破棄しない指定なら_クライアントを作り直しても共有のハンドラーを使い続けられる()
    {
        using var shared = new CountingHandler();
        for (var i = 0; i < 3; i++)
        {
            using var sso = new PleasanterSsoClient(Options, shared, disposeHandler: false);
            var result = await sso.VerifyAsync(Cookies);
            Assert.Equal(SessionCheck.Verified, result.Status);
        }

        Assert.False(shared.Disposed);
        Assert.Equal(3, shared.Calls);
    }

    [Fact]
    public void 既定のコンストラクターは従来どおりハンドラーを破棄する()
    {
        var handler = new CountingHandler();
        new PleasanterSsoClient(Options, handler).Dispose();
        Assert.True(handler.Disposed);
    }

    [Fact]
    public void 破棄する指定ならハンドラーを破棄する()
    {
        var handler = new CountingHandler();
        new PleasanterSsoClient(Options, handler, disposeHandler: true).Dispose();
        Assert.True(handler.Disposed);
    }

    [Fact]
    public void ハンドラーを渡さないときは破棄しない指定でも作れる()
    {
        using var sso = new PleasanterSsoClient(Options, null, disposeHandler: false);
        Assert.Null(sso.GetForwardingCookie(["other=1"]));
    }

    private sealed class CountingHandler : HttpMessageHandler
    {
        public bool Disposed { get; private set; }
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            ObjectDisposedException.ThrowIf(Disposed, this);
            Calls++;
            const string body = """{"StatusCode":200,"Response":{"TotalCount":1,"Data":[{"UserId":42,"TenantId":1,"LoginId":"user"}]}}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }
}
