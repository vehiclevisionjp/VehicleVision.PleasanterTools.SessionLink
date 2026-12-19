using System.Net;
using System.Net.Http.Headers;

namespace VehicleVision.PleasanterTools.SessionLink;

/// <summary>本人確認の設定。コードで組み立てるか、<see cref="FromValues(Func{string, string?}, string, string?)"/> で設定の値から読む。</summary>
public sealed partial record PleasanterSsoOptions
{
    public required Uri BaseUrl { get; init; }
    public string CookieName { get; init; } = DefaultCookieName;

    /// <summary>転送する認証 Cookie の名前を足す（<see cref="CookieName"/> に加えて。それぞれの分割 <c>C1</c>… も対象）。</summary>
    public IReadOnlyList<string> AdditionalCookieNames { get; init; } = [];

    /// <summary>Cookie の値 1 つあたりの上限（文字数）。超える Cookie があれば転送しない。</summary>
    public int MaxCookieValueLength { get; init; } = PleasanterSessionCookies.DefaultMaxValueLength;

    /// <summary>
    /// 本人確認を厳格にする（既定は <c>false</c>）。200 でも JSON ではない応答と、<c>TenantId</c> の無い（または不正な）応答を拒否する。
    /// ログイン画面の HTML などを本人確認の成功と取り違えないため。
    /// </summary>
    public bool StrictVerification { get; init; }
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(DefaultTimeoutSeconds);
    public bool AllowInternalHttp { get; init; }
    public bool RequireApiKey { get; init; }
    public PleasanterApiKeyPolicy ApiKeyPolicy { get; init; } = new();
}

public enum ApiKeyRequirement
{
    Disabled,
    AuthenticationRequired,
    ConfirmationRequired,
    Ready,
    Unavailable,
    InsufficientStrength
}

/// <summary>Pleasanter の認証 Cookie で本人を確認し、設定に応じて未発行の API キーを本人として発行する。</summary>
public sealed class PleasanterSsoClient : IPleasanterSsoClient, IDisposable
{
    private readonly PleasanterSsoOptions options;
    private readonly PleasanterSessionVerifier verifier;
    private readonly HttpClient client;
    private readonly PleasanterApiMembershipSource membership;
    private readonly SemaphoreSlim issuanceLock = new(1);

    public PleasanterSsoClient(PleasanterSsoOptions options, HttpMessageHandler? handler = null)
        : this(options, handler, disposeHandler: true)
    {
    }

    /// <summary>
    /// 渡したハンドラーを破棄するかを選んで作る。<paramref name="disposeHandler"/> が <c>false</c> なら、このクライアントを破棄してもハンドラーは破棄しない。
    /// 設定が変わるたびにクライアントを作り直し、ハンドラーは共有する（<c>IHttpMessageHandlerFactory</c> などから得る）場合に使う。
    /// 共有のハンドラーは、Cookie を覚えない（<c>UseCookies = false</c>）・リダイレクトを辿らない（<c>AllowAutoRedirect = false</c>）設定にすること。
    /// </summary>
    /// <param name="options">接続先と本人確認の設定。</param>
    /// <param name="handler">通信に使うハンドラー。<c>null</c> なら既定のハンドラーを作り、<paramref name="disposeHandler"/> にかかわらず破棄する。</param>
    /// <param name="disposeHandler">このクライアントの破棄で <paramref name="handler"/> も破棄するか。</param>
    public PleasanterSsoClient(PleasanterSsoOptions options, HttpMessageHandler? handler, bool disposeHandler)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.BaseUrl);
        var url = options.BaseUrl;
        if (!url.IsAbsoluteUri || !(url.Scheme == "https" || options.AllowInternalHttp && url.Scheme == "http")
            || !url.AbsolutePath.EndsWith('/') || url.UserInfo.Length > 0 || url.Query.Length > 0 || url.Fragment.Length > 0)
        {
            throw new ArgumentException("Pleasanter の接続先は末尾が / の HTTPS URL を指定してください。", nameof(options));
        }
        ArgumentException.ThrowIfNullOrWhiteSpace(options.CookieName);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.MaxCookieValueLength, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.Timeout, TimeSpan.Zero);
        ArgumentNullException.ThrowIfNull(options.ApiKeyPolicy);
        options.ApiKeyPolicy.Validate();
        this.options = options;
        client = new HttpClient(handler ?? new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(5)
        }, handler is null || disposeHandler) { Timeout = Timeout.InfiniteTimeSpan };
        verifier = new PleasanterSessionVerifier(client, url, options.StrictVerification);
        membership = new PleasanterApiMembershipSource(client, url, options.Timeout);
    }

    /// <summary>
    /// 受信した Cookie ヘッダーから、Pleasanter の API を本人として呼ぶために転送する <c>Cookie</c> ヘッダーの値を作る。
    /// 認証 Cookie（<see cref="PleasanterSsoOptions.CookieName"/> とその分割 <c>C1</c>…）だけを含み、
    /// <c>Pleasanter_SessionGuid</c> とアプリ自身の Cookie は含めない（<see cref="VerifyAsync(IEnumerable{string}, IPAddress?, CancellationToken)"/> と同じ選別）。
    /// 認証 Cookie がない・値が不正・長すぎる場合は <c>null</c> を返す。値はログに出さない。
    /// </summary>
    /// <param name="cookieHeaders">ブラウザーから受け取った生の Cookie ヘッダー。</param>
    public string? GetForwardingCookie(IEnumerable<string> cookieHeaders)
    {
        ArgumentNullException.ThrowIfNull(cookieHeaders);
        return SelectCookie(cookieHeaders);
    }

    /// <summary>
    /// 確認済みの本人の所属（組織・グループ）を、本人の Cookie で Pleasanter の API から取る（<see cref="SessionResult"/> には含めない別の問い合わせ）。
    /// 渡す <paramref name="confirmedUserId"/> は <see cref="VerifyAsync(IEnumerable{string}, IPAddress?, CancellationToken)"/> で確認した本人の ID だけにする。
    /// Cookie の本人（Own）と一致しない場合や、テナントが異なる場合は <see cref="MembershipCheck.Failed"/> を返す。
    /// </summary>
    /// <param name="cookieHeaders">ブラウザーから受け取った生の Cookie ヘッダー。</param>
    /// <param name="tenantId">アプリの信頼済み設定のテナント ID。</param>
    /// <param name="confirmedUserId">確認済みの本人の利用者 ID。</param>
    /// <param name="trustedClientIp">信頼済みプロキシの情報から確定した IP。</param>
    public Task<MembershipResult> GetMembershipAsync(IEnumerable<string> cookieHeaders, int tenantId, int confirmedUserId,
        IPAddress? trustedClientIp = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cookieHeaders);
        return ((IPleasanterMembershipSource)membership).ReadAsync(tenantId, confirmedUserId, GetForwardingCookie(cookieHeaders),
            trustedClientIp, cancellationToken);
    }

    /// <summary>
    /// 規則が使う分だけ所属を取る。本人確認の結果（<paramref name="session"/>）を再利用するので、<c>api/users/get</c> を呼び直さない。
    /// 部署の ID だけなら追加の呼び出しは 0 回、名前も要るなら <c>depts</c>、グループも要るなら <c>groups</c> を、同時に呼ぶ。
    /// <paramref name="session"/> は同じ Cookie の <see cref="VerifyAsync(IEnumerable{string}, IPAddress?, CancellationToken)"/> の結果にする。
    /// 本人・テナントが確認済みと一致しなければ <see cref="MembershipCheck.Failed"/>。
    /// </summary>
    public Task<MembershipResult> GetMembershipAsync(IEnumerable<string> cookieHeaders, int tenantId, SessionResult session,
        MembershipScope scope, IPAddress? trustedClientIp = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cookieHeaders);
        ArgumentNullException.ThrowIfNull(session);
        if (session.Status != SessionCheck.Verified)
        {
            return Task.FromResult(new MembershipResult(MembershipCheck.Failed));
        }
        return membership.ReadAsync(tenantId, session.UserId, GetForwardingCookie(cookieHeaders), trustedClientIp, scope, session,
            cancellationToken);
    }

    /// <summary>
    /// まとめた口。確認済みの本人の所属を取り（<see cref="GetMembershipAsync"/>）、規則で評価して、判定（理由つき）を返す。
    /// 所属を取れなかった場合（<see cref="MembershipCheck.Found"/> 以外）は拒否側に倒す。ログインの流れの外（ログイン後の再確認など）でも使える。
    /// </summary>
    /// <param name="cookieHeaders">ブラウザーから受け取った生の Cookie ヘッダー。</param>
    /// <param name="tenantId">アプリの信頼済み設定のテナント ID。</param>
    /// <param name="confirmedUserId"><see cref="VerifyAsync(IEnumerable{string}, IPAddress?, CancellationToken)"/> で確認した本人の ID だけを渡す。他人の ID を渡さない。</param>
    /// <param name="rules">アプリが保持する規則。</param>
    /// <param name="trustedClientIp">信頼済みプロキシの情報から確定した IP。</param>
    public async Task<LoginPolicyOutcome> EvaluateLoginPolicyAsync(IEnumerable<string> cookieHeaders, int tenantId, int confirmedUserId,
        LoginPolicyRules rules, IPAddress? trustedClientIp = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cookieHeaders);
        ArgumentNullException.ThrowIfNull(rules);
        if (LoginPolicyEvaluator.TenantManagerDecision(rules, tenantManager: null) is { } denied)
        {
            return new(denied);
        }

        var result = await GetMembershipAsync(cookieHeaders, tenantId, confirmedUserId, trustedClientIp, cancellationToken);
        if (result.Status != MembershipCheck.Found || result.Membership is null)
        {
            return LoginPolicyOutcome.Denied($"所属を取得できないため拒否（{result.Status}）", result.Status);
        }
        return new(LoginPolicyEvaluator.Evaluate(rules, confirmedUserId, result.Membership), MembershipCheck.Found);
    }

    /// <summary>
    /// 本人確認の結果（<paramref name="session"/>）を再利用して、規則を評価する。木の評価は ID だけを使うので、部署の名前は取らず、
    /// <c>api/users/get</c> も呼び直さない（呼び出しは、グループの所属の 1 回だけ）。<paramref name="session"/> は同じ Cookie の本人確認の結果にする。
    /// </summary>
    public async Task<LoginPolicyOutcome> EvaluateLoginPolicyAsync(IEnumerable<string> cookieHeaders, int tenantId, SessionResult session,
        LoginPolicyRules rules, IPAddress? trustedClientIp = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(rules);
        var hasTenantManagerCondition = rules.RequireTenantManager || rules.TenantManagerOrLoginPolicy;
        if (hasTenantManagerCondition || rules.PrivilegedUsers.Count > 0)
        {
            if (session.Status != SessionCheck.Verified || tenantId <= 0 || session.TenantId != tenantId
                || session.UserId <= 0 || GetForwardingCookie(cookieHeaders) is null)
            {
                return LoginPolicyOutcome.Denied("本人と対象テナントを確認できないため拒否");
            }

            if (rules.PrivilegedTenantId == tenantId && !string.IsNullOrWhiteSpace(session.LoginId)
                && rules.PrivilegedUsers.Contains(session.LoginId, StringComparer.Ordinal))
            {
                return new(new(true, LoginPolicyLevel.PrivilegedUser, null, "確認済みの特権ユーザーのため許可"));
            }

            if (LoginPolicyEvaluator.TenantManagerDecision(rules, session.TenantManager) is { } decision)
            {
                return new(decision);
            }
        }
        var result = await GetMembershipAsync(cookieHeaders, tenantId, session,
            MembershipScope.DepartmentId | MembershipScope.Groups, trustedClientIp, cancellationToken);
        if (result.Status != MembershipCheck.Found || result.Membership is null)
        {
            return LoginPolicyOutcome.Denied($"所属を取得できないため拒否（{result.Status}）", result.Status);
        }
        return new(LoginPolicyEvaluator.Evaluate(rules, session.UserId, result.Membership, session.TenantManager), MembershipCheck.Found);
    }

    /// <summary>
    /// 本人確認の結果（<paramref name="session"/>）を再利用して、許可・拒否の一覧（<see cref="LoginAccessRules"/>）で判定する。
    /// 規則が空なら所属を取らずに通す。グループの指定が無ければグループの所属を取らない（部署は本人確認の応答の <c>DeptId</c> を使う）。
    /// 本人確認が済んでいない・確認したテナントが <paramref name="tenantId"/> と違う場合は、規則が空でも拒否する。所属を取れない場合も拒否に倒す
    /// （どちらも理由は <see cref="LoginAccessOutcome.MembershipUnavailableReason"/>）。
    /// グループは、直接のメンバー・組織経由・入れ子（子グループのメンバーは親グループにも所属）を Pleasanter が展開した結果で判定する。
    /// </summary>
    /// <param name="cookieHeaders">ブラウザーから受け取った生の Cookie ヘッダー。</param>
    /// <param name="tenantId">アプリの信頼済み設定のテナント ID。</param>
    /// <param name="session">同じ Cookie の <see cref="VerifyAsync(IEnumerable{string}, IPAddress?, CancellationToken)"/> の結果。</param>
    /// <param name="rules">アプリが保持する規則。</param>
    /// <param name="trustedClientIp">信頼済みプロキシの情報から確定した IP。</param>
    /// <param name="cancellationToken">呼び出し元のキャンセル。</param>
    public async Task<LoginAccessOutcome> EvaluateLoginAccessAsync(IEnumerable<string> cookieHeaders, int tenantId, SessionResult session,
        LoginAccessRules rules, IPAddress? trustedClientIp = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cookieHeaders);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(rules);
        // 規則が空でも、本人確認が済んでいない・テナントが違う本人は通さない（所属の取得と同じ検査を先に行う）。
        if (session.Status != SessionCheck.Verified || session.TenantId is { } verifiedTenant && verifiedTenant != tenantId)
        {
            return new(new LoginAccessDecision(false, LoginAccessOutcome.MembershipUnavailableReason), MembershipCheck.Failed);
        }
        if (rules.IsEmpty)
        {
            return new(LoginAccessDecision.Allow);
        }

        var scope = rules.NeedsGroups ? MembershipScope.DepartmentId | MembershipScope.Groups : MembershipScope.DepartmentId;
        var result = await GetMembershipAsync(cookieHeaders, tenantId, session, scope, trustedClientIp, cancellationToken);
        if (result.Status != MembershipCheck.Found || result.Membership is null)
        {
            return new(new LoginAccessDecision(false, LoginAccessOutcome.MembershipUnavailableReason), result.Status);
        }
        return new(LoginAccessEvaluator.Evaluate(rules, tenantId, session.UserId, result.Membership), MembershipCheck.Found);
    }

    /// <summary>Cookie はブラウザーから受け取った値、IP は信頼済みプロキシで確定した情報を渡す。</summary>
    public async Task<SessionResult> VerifyAsync(IEnumerable<string> cookieHeaders, IPAddress? trustedClientIp = null,
        CancellationToken cancellationToken = default)
    {
        var cookie = SelectCookie(cookieHeaders);
        if (cookie is null)
        {
            return new(SessionCheck.NotLoggedIn) { FailureReason = SessionFailureReason.NoCookie };
        }
        return await VerifyAsync(cookie, trustedClientIp, cancellationToken);
    }

    /// <summary>有効時はキーを照合し、未発行の利用者には本人確認を要求する。</summary>
    /// <param name="cookieHeaders">ブラウザーから受け取った生の Cookie ヘッダー。</param>
    /// <param name="tenantId">アプリの信頼済み設定のテナント ID。</param>
    /// <param name="store">本人とキー発行済みかを読み取り専用で確認するサービス。</param>
    /// <param name="confirmedUserId">CSRF を検証した確認 POST の場合に、確認画面を表示した本人の ID を渡す。</param>
    /// <param name="trustedClientIp">信頼済みプロキシの情報から確定した IP。</param>
    /// <param name="cancellationToken">呼び出し元のキャンセル。</param>
    public async Task<ApiKeyRequirement> EnsureApiKeyAsync(IEnumerable<string> cookieHeaders, int tenantId,
        IPleasanterApiKeyStatusStore store, int? confirmedUserId = null, IPAddress? trustedClientIp = null,
        CancellationToken cancellationToken = default)
    {
        if (!options.RequireApiKey)
        {
            return ApiKeyRequirement.Disabled;
        }
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tenantId);
        ArgumentNullException.ThrowIfNull(store);
        var cookie = PleasanterSessionCookies.Select(cookieHeaders, options.CookieName);
        if (cookie is null)
        {
            return ApiKeyRequirement.AuthenticationRequired;
        }
        var session = await VerifyAsync(cookie, trustedClientIp, cancellationToken);
        if (session.Status == SessionCheck.NotLoggedIn)
        {
            return ApiKeyRequirement.AuthenticationRequired;
        }
        if (session.Status != SessionCheck.Verified || string.IsNullOrWhiteSpace(session.LoginId)
            || session.TenantId is { } verifiedTenant && verifiedTenant != tenantId
            || confirmedUserId is { } confirmed && confirmed != session.UserId)
        {
            return ApiKeyRequirement.Unavailable;
        }
        Task<ApiKeyStatus> ReadStatusAsync() =>
            store.ReadAsync(tenantId, session.UserId, session.LoginId, options.ApiKeyPolicy, cancellationToken);

        var before = await ReadStatusAsync();
        if (before != ApiKeyStatus.Missing)
        {
            return AsRequirement(before);
        }
        if (confirmedUserId is null)
        {
            return ApiKeyRequirement.ConfirmationRequired;
        }

        await issuanceLock.WaitAsync(cancellationToken);
        try
        {
            // 待機中に同じ本人が発行を済ませていれば、既存キーを作り直さない。
            before = await ReadStatusAsync();
            if (before != ApiKeyStatus.Missing)
            {
                return AsRequirement(before);
            }
            await RequestApiKeyAsync(cookie, trustedClientIp, cancellationToken);
            return AsRequirement(await ReadStatusAsync());
        }
        finally
        {
            issuanceLock.Release();
        }
    }

    private static ApiKeyRequirement AsRequirement(ApiKeyStatus status) => status switch
    {
        ApiKeyStatus.Ready => ApiKeyRequirement.Ready,
        ApiKeyStatus.InsufficientStrength => ApiKeyRequirement.InsufficientStrength,
        _ => ApiKeyRequirement.Unavailable
    };

    private async Task<SessionResult> VerifyAsync(string cookie, IPAddress? trustedClientIp, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.Timeout);
        try
        {
            return await verifier.VerifyAsync(cookie, trustedClientIp, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(SessionCheck.Failed) { FailureReason = SessionFailureReason.Timeout };
        }
    }

    private string? SelectCookie(IEnumerable<string> cookieHeaders) =>
        PleasanterSessionCookies.Select(cookieHeaders, [options.CookieName, .. options.AdditionalCookieNames], options.MaxCookieValueLength);

    private async Task RequestApiKeyAsync(string cookie, IPAddress? trustedClientIp, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(options.BaseUrl, "users/createapikey"))
        {
            Content = new FormUrlEncodedContent([new("ControlId", "CreateApiKey")])
        };
        request.Headers.TryAddWithoutValidation("Cookie", cookie);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));
        if (trustedClientIp is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Forwarded-For", trustedClientIp.ToString());
        }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.Timeout);
        try
        {
            // 本体が返すキーを読まず破棄し、発行結果は読み取り接続で確認する。
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // 応答を受け取れなくても発行済みの場合があるので、呼び出し元で DB を読み直す。
        }
    }

    public void Dispose()
    {
        client.Dispose();
        issuanceLock.Dispose();
    }
}
