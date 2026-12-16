using System.Net;

namespace VehicleVision.PleasanterTools.SessionLink;

/// <summary>
/// <see cref="PleasanterSsoClient"/> の差し替え口。アプリの試験で、本人確認・所属の取得・規則の評価を偽物に差し替えるために使う。
/// 本番では <see cref="PleasanterSsoClient"/> を使う（この型の実装を自作して、本人確認を緩めない）。
/// </summary>
/// <remarks>
/// 各メンバーの意味は <see cref="PleasanterSsoClient"/> の同名のメンバーと同じ。
/// 破棄（<see cref="IDisposable"/>）は含めない（偽物に破棄を強いないため）。<see cref="PleasanterSsoClient"/> の破棄は、作った側が行う。
/// </remarks>
public interface IPleasanterSsoClient
{
    /// <inheritdoc cref="PleasanterSsoClient.GetForwardingCookie(IEnumerable{string})"/>
    string? GetForwardingCookie(IEnumerable<string> cookieHeaders);

    /// <inheritdoc cref="PleasanterSsoClient.VerifyAsync(IEnumerable{string}, IPAddress?, CancellationToken)"/>
    Task<SessionResult> VerifyAsync(IEnumerable<string> cookieHeaders, IPAddress? trustedClientIp = null,
        CancellationToken cancellationToken = default);

    /// <inheritdoc cref="PleasanterSsoClient.GetMembershipAsync(IEnumerable{string}, int, int, IPAddress?, CancellationToken)"/>
    Task<MembershipResult> GetMembershipAsync(IEnumerable<string> cookieHeaders, int tenantId, int confirmedUserId,
        IPAddress? trustedClientIp = null, CancellationToken cancellationToken = default);

    /// <inheritdoc cref="PleasanterSsoClient.GetMembershipAsync(IEnumerable{string}, int, SessionResult, MembershipScope, IPAddress?, CancellationToken)"/>
    Task<MembershipResult> GetMembershipAsync(IEnumerable<string> cookieHeaders, int tenantId, SessionResult session,
        MembershipScope scope, IPAddress? trustedClientIp = null, CancellationToken cancellationToken = default);

    /// <inheritdoc cref="PleasanterSsoClient.EvaluateLoginPolicyAsync(IEnumerable{string}, int, int, LoginPolicyRules, IPAddress?, CancellationToken)"/>
    Task<LoginPolicyOutcome> EvaluateLoginPolicyAsync(IEnumerable<string> cookieHeaders, int tenantId, int confirmedUserId,
        LoginPolicyRules rules, IPAddress? trustedClientIp = null, CancellationToken cancellationToken = default);

    /// <inheritdoc cref="PleasanterSsoClient.EvaluateLoginPolicyAsync(IEnumerable{string}, int, SessionResult, LoginPolicyRules, IPAddress?, CancellationToken)"/>
    Task<LoginPolicyOutcome> EvaluateLoginPolicyAsync(IEnumerable<string> cookieHeaders, int tenantId, SessionResult session,
        LoginPolicyRules rules, IPAddress? trustedClientIp = null, CancellationToken cancellationToken = default);

    /// <inheritdoc cref="PleasanterSsoClient.EvaluateLoginAccessAsync(IEnumerable{string}, int, SessionResult, LoginAccessRules, IPAddress?, CancellationToken)"/>
    Task<LoginAccessOutcome> EvaluateLoginAccessAsync(IEnumerable<string> cookieHeaders, int tenantId, SessionResult session,
        LoginAccessRules rules, IPAddress? trustedClientIp = null, CancellationToken cancellationToken = default);

    /// <inheritdoc cref="PleasanterSsoClient.EnsureApiKeyAsync(IEnumerable{string}, int, IPleasanterApiKeyStatusStore, int?, IPAddress?, CancellationToken)"/>
    Task<ApiKeyRequirement> EnsureApiKeyAsync(IEnumerable<string> cookieHeaders, int tenantId,
        IPleasanterApiKeyStatusStore store, int? confirmedUserId = null, IPAddress? trustedClientIp = null,
        CancellationToken cancellationToken = default);
}
