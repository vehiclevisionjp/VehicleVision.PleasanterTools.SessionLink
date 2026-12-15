using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using VehicleVision.PleasanterTools.SessionLink;

namespace PolicyTreeSample.Pages;

public sealed class IndexModel(PleasanterSessionHandoff handoff, PolicyStore store, IConfiguration configuration) : PageModel
{
    /// <summary>ログイン処理の結果。画面に出す。</summary>
    public SessionHandoffOutcome? Outcome { get; private set; }

    /// <summary>直前のログインで許可された理由（リダイレクト越しに受け取る）。</summary>
    public string? AllowedReason { get; private set; }

    public string PleasanterUrl => configuration["Pleasanter:BaseUrl"] ?? "";

    public void OnGet() => AllowedReason = TempData["AllowedReason"] as string;

    public async Task<IActionResult> OnPostSignInAsync(CancellationToken cancellationToken)
    {
        var existing = await HttpContext.AuthenticateAsync(SampleAuth.Scheme);
        var trustedTenantId = configuration.GetValue("Pleasanter:TenantId", 1);

        // つないだ口。規則を返す関数を渡すと、本人確認の後・authorizeAsync の前に、所属の取得と評価が行われる。
        Outcome = await handoff.TrySignInDetailedAsync(
            Request.Headers.Cookie.OfType<string>(),
            appIsAuthenticated: existing.Succeeded,
            suppressAutomaticSignIn: false,
            authorizeAsync: AuthorizeAsync,
            signInAsync: (principal, _) => HttpContext.SignInAsync(SampleAuth.Scheme, principal),
            policyAsync: (session, _) => Task.FromResult(
                // テナントは設定の値と照合する。違えば null（= 拒否）。
                session.TenantId == trustedTenantId ? store.Load().ToRules() : null),
            cancellationToken: cancellationToken);

        if (Outcome.Result is SessionHandoffResult.SignedIn or SessionHandoffResult.AlreadySignedIn)
        {
            TempData["AllowedReason"] = Outcome.Policy?.Decision.Reason;
            return RedirectToPage();
        }
        return Page();
    }

    public async Task<IActionResult> OnPostSignOutAsync()
    {
        await HttpContext.SignOutAsync(SampleAuth.Scheme);
        return RedirectToPage();
    }

    // アプリの利用者台帳の代わり。サンプルでは、規則で許可された本人をそのまま通す。
    // 実アプリでは、ここで台帳に照合し、未登録・無効なら null を返す（規則との AND になる）。
    private static Task<ClaimsPrincipal?> AuthorizeAsync(SessionResult session, CancellationToken cancellationToken)
    {
        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, session.LoginId),
            new Claim(ClaimTypes.NameIdentifier, session.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture))
        ], SampleAuth.Scheme);
        return Task.FromResult<ClaimsPrincipal?>(new ClaimsPrincipal(identity));
    }

    public static string LevelLabel(LoginPolicyLevel level) => level switch
    {
        LoginPolicyLevel.Tenant => "テナント",
        LoginPolicyLevel.Department => "組織",
        LoginPolicyLevel.Group => "グループ",
        LoginPolicyLevel.User => "ユーザー",
        _ => "指定なし"
    };
}
