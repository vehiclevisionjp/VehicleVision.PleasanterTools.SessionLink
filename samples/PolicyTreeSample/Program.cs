using PolicyTreeSample;
using VehicleVision.PleasanterTools.SessionLink;

var builder = WebApplication.CreateBuilder(args);

// アプリ自身の認証 Cookie。Pleasanter の Cookie（.AspNetCore.Cookies）とは別の名前にする。
builder.Services.AddAuthentication(SampleAuth.Scheme).AddCookie(SampleAuth.Scheme, options =>
{
    options.Cookie.Name = "PolicyTreeSample.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.ExpireTimeSpan = TimeSpan.FromHours(1);
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.Redirect("/");
        return Task.CompletedTask;
    };
});
builder.Services.AddAuthorization();
builder.Services.AddRazorPages();

// テナントと Pleasanter の接続先は、リクエストからではなく、アプリの設定から取る。
builder.Services.AddSingleton(_ => new PleasanterSsoClient(new PleasanterSsoOptions
{
    BaseUrl = new Uri(builder.Configuration["Pleasanter:BaseUrl"] ?? throw new InvalidOperationException("Pleasanter:BaseUrl が未設定")),
    AllowInternalHttp = builder.Configuration.GetValue<bool>("Pleasanter:AllowInternalHttp")
}));
builder.Services.AddSingleton<PleasanterSessionHandoff>();
builder.Services.AddSingleton<PolicyStore>();

var app = builder.Build();

app.Use(async (context, next) =>
{
    context.Response.Headers.CacheControl = "no-store";
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.ContentSecurityPolicy =
        "default-src 'self'; style-src 'self'; script-src 'self'; font-src 'self'; img-src 'self' data:; form-action 'self'; frame-ancestors 'none'";
    await next();
});
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.MapRazorPages();
app.Run();

namespace PolicyTreeSample
{
    public static class SampleAuth
    {
        public const string Scheme = "SampleCookie";
    }
}
