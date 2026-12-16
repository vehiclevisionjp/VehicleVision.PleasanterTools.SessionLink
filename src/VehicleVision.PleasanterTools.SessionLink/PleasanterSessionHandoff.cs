using System.Net;
using System.Security.Claims;

namespace VehicleVision.PleasanterTools.SessionLink;

public enum SessionHandoffResult
{
    SignedIn,
    AlreadySignedIn,
    Suppressed,
    PleasanterSignInRequired,
    VerificationFailed,
    AccessDenied
}

/// <summary><see cref="PleasanterSessionHandoff.TrySignInDetailedAsync"/> の結果。<see cref="Policy"/> は規則を渡して評価した場合だけ入る。</summary>
public sealed record SessionHandoffOutcome(SessionHandoffResult Result, LoginPolicyOutcome? Policy = null);

/// <summary>Pleasanter で確認した本人の情報を使って、アプリの認証セッションを開始する。</summary>
public sealed class PleasanterSessionHandoff
{
    private readonly IPleasanterSsoClient client;

    public PleasanterSessionHandoff(PleasanterSsoClient client)
        : this((IPleasanterSsoClient)client)
    {
    }

    // 公開の構築子を 1 つに保つ（DI の構築子の選択があいまいにならないように）。差し替え口からは Create で作る。
    private PleasanterSessionHandoff(IPleasanterSsoClient client)
    {
        this.client = client ?? throw new ArgumentNullException(nameof(client));
    }

    /// <summary>
    /// 差し替え口（<see cref="IPleasanterSsoClient"/>）から作る。アプリの試験で、偽の本人確認を使って引き継ぎを試すときに使う。
    /// 本番では <see cref="PleasanterSsoClient"/> を受ける構築子を使う。
    /// </summary>
    public static PleasanterSessionHandoff Create(IPleasanterSsoClient client) => new(client);

    /// <summary>未認証の利用者を確認し、アプリが許可した場合にだけサインイン処理を呼ぶ。</summary>
    /// <param name="cookieHeaders">アプリが受信した Cookie ヘッダー。</param>
    /// <param name="appIsAuthenticated">アプリ自身の認証スキームで認証済みか。</param>
    /// <param name="suppressAutomaticSignIn">明示ログアウトなどにより自動サインインを抑止するか。</param>
    /// <param name="authorizeAsync">確認済みの本人をアプリの利用者に対応付ける。未許可の場合は null を返す。</param>
    /// <param name="signInAsync">アプリの認証スキームでセッションを開始する。</param>
    /// <param name="trustedClientIp">信頼済みプロキシの情報から確定した IP。</param>
    /// <param name="cancellationToken">呼び出し元のキャンセル。</param>
    public async Task<SessionHandoffResult> TrySignInAsync(IEnumerable<string> cookieHeaders, bool appIsAuthenticated,
        bool suppressAutomaticSignIn, Func<SessionResult, CancellationToken, Task<ClaimsPrincipal?>> authorizeAsync,
        Func<ClaimsPrincipal, CancellationToken, Task> signInAsync, IPAddress? trustedClientIp = null,
        CancellationToken cancellationToken = default) =>
        (await TrySignInCoreAsync(cookieHeaders, appIsAuthenticated, suppressAutomaticSignIn, authorizeAsync, signInAsync, null,
            trustedClientIp, cancellationToken)).Result;

    /// <summary>
    /// つないだ口。規則を渡すと、本人確認の後・<paramref name="authorizeAsync"/> の前に、所属の取得と評価
    /// （<see cref="PleasanterSsoClient.EvaluateLoginPolicyAsync"/>）を行う。拒否なら <paramref name="authorizeAsync"/> を呼ばず
    /// <see cref="SessionHandoffResult.AccessDenied"/> で終える。所属を取れない場合、規則が null の場合、テナントを確認できない場合も拒否。
    /// 判定の理由が必要なら <see cref="TrySignInDetailedAsync"/> を使う。
    /// </summary>
    /// <param name="policyAsync">確認済みの本人を受け取り、規則を返す。固定の規則なら、それを返す関数でよい。</param>
    public async Task<SessionHandoffResult> TrySignInAsync(IEnumerable<string> cookieHeaders, bool appIsAuthenticated,
        bool suppressAutomaticSignIn, Func<SessionResult, CancellationToken, Task<ClaimsPrincipal?>> authorizeAsync,
        Func<ClaimsPrincipal, CancellationToken, Task> signInAsync,
        Func<SessionResult, CancellationToken, Task<LoginPolicyRules?>> policyAsync, IPAddress? trustedClientIp = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(policyAsync);
        return (await TrySignInCoreAsync(cookieHeaders, appIsAuthenticated, suppressAutomaticSignIn, authorizeAsync, signInAsync,
            policyAsync, trustedClientIp, cancellationToken)).Result;
    }

    /// <summary>規則を渡す <c>TrySignInAsync</c> と同じ処理で、規則の判定（理由つき）も返す。</summary>
    public Task<SessionHandoffOutcome> TrySignInDetailedAsync(IEnumerable<string> cookieHeaders, bool appIsAuthenticated,
        bool suppressAutomaticSignIn, Func<SessionResult, CancellationToken, Task<ClaimsPrincipal?>> authorizeAsync,
        Func<ClaimsPrincipal, CancellationToken, Task> signInAsync,
        Func<SessionResult, CancellationToken, Task<LoginPolicyRules?>> policyAsync, IPAddress? trustedClientIp = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(policyAsync);
        return TrySignInCoreAsync(cookieHeaders, appIsAuthenticated, suppressAutomaticSignIn, authorizeAsync, signInAsync,
            policyAsync, trustedClientIp, cancellationToken);
    }

    private async Task<SessionHandoffOutcome> TrySignInCoreAsync(IEnumerable<string> cookieHeaders, bool appIsAuthenticated,
        bool suppressAutomaticSignIn, Func<SessionResult, CancellationToken, Task<ClaimsPrincipal?>> authorizeAsync,
        Func<ClaimsPrincipal, CancellationToken, Task> signInAsync,
        Func<SessionResult, CancellationToken, Task<LoginPolicyRules?>>? policyAsync, IPAddress? trustedClientIp,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cookieHeaders);
        ArgumentNullException.ThrowIfNull(authorizeAsync);
        ArgumentNullException.ThrowIfNull(signInAsync);

        if (appIsAuthenticated)
        {
            return new(SessionHandoffResult.AlreadySignedIn);
        }
        if (suppressAutomaticSignIn)
        {
            return new(SessionHandoffResult.Suppressed);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var session = await client.VerifyAsync(cookieHeaders, trustedClientIp, cancellationToken);
        if (session.Status == SessionCheck.NotLoggedIn)
        {
            return new(SessionHandoffResult.PleasanterSignInRequired);
        }
        if (session.Status != SessionCheck.Verified)
        {
            return new(SessionHandoffResult.VerificationFailed);
        }

        cancellationToken.ThrowIfCancellationRequested();
        LoginPolicyOutcome? policy = null;
        if (policyAsync is not null)
        {
            if (session.TenantId is not { } tenantId)
            {
                policy = LoginPolicyOutcome.Denied("テナントを確認できないため拒否");
            }
            else
            {
                var rules = await policyAsync(session, cancellationToken);
                policy = rules is null
                    ? LoginPolicyOutcome.Denied("規則を取得できないため拒否")
                    : await client.EvaluateLoginPolicyAsync(cookieHeaders, tenantId, session, rules, trustedClientIp,
                        cancellationToken);
            }
            if (!policy.Allowed)
            {
                return new(SessionHandoffResult.AccessDenied, policy);
            }
            cancellationToken.ThrowIfCancellationRequested();
        }

        var principal = await authorizeAsync(session, cancellationToken);
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return new(SessionHandoffResult.AccessDenied, policy);
        }

        cancellationToken.ThrowIfCancellationRequested();
        await signInAsync(principal, cancellationToken);
        return new(SessionHandoffResult.SignedIn, policy);
    }
}
