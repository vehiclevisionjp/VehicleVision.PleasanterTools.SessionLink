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

/// <summary>Pleasanter で確認した本人の情報を使って、アプリの認証セッションを開始する。</summary>
public sealed class PleasanterSessionHandoff(PleasanterSsoClient client)
{
    private readonly PleasanterSsoClient client = client ?? throw new ArgumentNullException(nameof(client));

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
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cookieHeaders);
        ArgumentNullException.ThrowIfNull(authorizeAsync);
        ArgumentNullException.ThrowIfNull(signInAsync);

        if (appIsAuthenticated)
        {
            return SessionHandoffResult.AlreadySignedIn;
        }
        if (suppressAutomaticSignIn)
        {
            return SessionHandoffResult.Suppressed;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var session = await client.VerifyAsync(cookieHeaders, trustedClientIp, cancellationToken);
        if (session.Status == SessionCheck.NotLoggedIn)
        {
            return SessionHandoffResult.PleasanterSignInRequired;
        }
        if (session.Status != SessionCheck.Verified)
        {
            return SessionHandoffResult.VerificationFailed;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var principal = await authorizeAsync(session, cancellationToken);
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return SessionHandoffResult.AccessDenied;
        }

        cancellationToken.ThrowIfCancellationRequested();
        await signInAsync(principal, cancellationToken);
        return SessionHandoffResult.SignedIn;
    }
}
