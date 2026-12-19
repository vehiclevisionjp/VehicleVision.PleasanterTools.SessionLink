using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace VehicleVision.PleasanterTools.SessionLink;

public enum SessionCheck
{
    // 本人を確認できた。
    Verified,
    // 未ログイン（Cookie なし・期限切れ・別ホストで届かない場合を含む）。
    NotLoggedIn,
    // API が使えない（テナントの無効化・利用者の禁止・IP 制限）。内部ログでは区別し、利用者には一般的な案内にする。
    ApiUnavailable,
    // 想定外の応答（形式・件数・ステータス）や通信の失敗。
    Failed
}

/// <summary>
/// 本人確認が <see cref="SessionCheck.Failed"/> や <see cref="SessionCheck.NotLoggedIn"/> になった細かい理由。呼び出し側の監査用で、利用者には見せない。
/// 値の数値は変えない（新しい理由は末尾に足す）。
/// </summary>
public enum SessionFailureReason
{
    None,
    // 3xx（ログイン画面などへのリダイレクト）。
    Redirect,
    // 200 だが JSON ではない（厳格な検査のとき）。
    NotJson,
    // 想定外のステータス。
    UnexpectedStatus,
    // 応答が大きすぎる。
    ResponseTooLarge,
    // 時間切れ。
    Timeout,
    // 通信できない。
    Unreachable,
    // JSON の形が想定と違う（本人行・ID・TenantId・LoginId など）。
    UnexpectedShape,
    // 本人行が 1 件ではない。
    NotSingle,
    // 転送できる認証 Cookie が無い（届いていない・名前が違う・値が不正または長すぎる）。Pleasanter へは問い合わせていない（NotLoggedIn）。
    NoCookie,
    // Pleasanter が HTTP 401 で未ログインと答えた（期限切れ・ログアウト済みなど）（NotLoggedIn）。
    Unauthorized,
    // Cookie は有効だが、利用者が使えない（無効・ロックアウト・削除のいずれか。Pleasanter は区別を返さない）。Pleasanter は Cookie を破棄してログイン画面へ 302 で転送する（Failed）。
    UserUnavailable
}

// 本人確認の結果。応答本文は保持せず、確認できた本人の情報だけを持つ。
public sealed record SessionResult(SessionCheck Status, int UserId = 0, string LoginId = "", int? TenantId = null)
{
    /// <summary>
    /// 確認できなかった細かい理由（監査用。利用者には見せない）。確認できたとき（<see cref="SessionCheck.Verified"/>）と
    /// <see cref="SessionCheck.ApiUnavailable"/> のときは <see cref="SessionFailureReason.None"/>。
    /// <see cref="SessionCheck.NotLoggedIn"/> のときは <see cref="SessionFailureReason.NoCookie"/> か <see cref="SessionFailureReason.Unauthorized"/>。
    /// </summary>
    public SessionFailureReason FailureReason { get; init; }

    /// <summary>本人行の表示名。本人照合や認可には使わない。</summary>
    public string? DisplayName { get; init; }

    /// <summary>本人行の部署 ID（応答に正しい値があったときだけ。無い・不正なときは <c>null</c>）。所属の取得で本人確認の応答を再利用するために持つ。</summary>
    public int? DeptId { get; init; }

    /// <summary>
    /// 本人行のテナント管理者の印（<c>TenantManager</c>）。応答に真偽値があったときだけ値を持ち、無い・型が違うときは <c>null</c>。
    /// 認可に使うときは、<c>true</c> のときだけ管理者として扱い、<c>null</c> と <c>false</c> は管理者ではないとして扱う（fail-closed）。
    /// </summary>
    public bool? TenantManager { get; init; }
}

// 利用者の Cookie で Pleasanter の POST /api/users/get（UserId: Own）を呼び、本人を確かめる。
// Cookie は呼び出しごとのヘッダーにだけ置く。共有の HTTP クライアントや Cookie コンテナへは保存しない。
internal sealed class PleasanterSessionVerifier(HttpClient client, Uri baseUrl, bool strict = false)
{
    private const string OwnBody = """{"ApiVersion":1.1,"View":{"ColumnFilterHash":{"UserId":"[\"Own\"]"}}}""";
    private const int MaxResponseBytes = 262144;

    public async Task<SessionResult> VerifyAsync(string cookieHeader, IPAddress? clientIp, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUrl, "api/users/get"))
        {
            Content = new StringContent(OwnBody, Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        // 信頼できるプロキシ経由で得た利用者の IP だけを渡す。Pleasanter の IP 制限は、この値を利用者の IP として評価する。
        if (clientIp is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Forwarded-For", clientIp.ToString());
        }

        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            // 応答の Set-Cookie は利用者へ返さず、読まない。
            var code = (int)response.StatusCode;
            switch (code)
            {
                case 401:
                    return new SessionResult(SessionCheck.NotLoggedIn) { FailureReason = SessionFailureReason.Unauthorized };
                case 403:
                    return new SessionResult(SessionCheck.ApiUnavailable);
                case 200:
                    if (strict && response.Content.Headers.ContentType?.MediaType?.Contains("json", StringComparison.OrdinalIgnoreCase) != true)
                    {
                        return Failed(SessionFailureReason.NotJson);
                    }

                    return Parse(await ReadLimitedAsync(response.Content, cancellationToken), strict);
                case >= 300 and < 400:
                    return Failed(IsLoginRedirect(response.Headers.Location, request.RequestUri!, baseUrl)
                        ? SessionFailureReason.UserUnavailable
                        : SessionFailureReason.Redirect);
                default:
                    return Failed(SessionFailureReason.UnexpectedStatus);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return Failed(ex is TaskCanceledException ? SessionFailureReason.Timeout : SessionFailureReason.Unreachable);
        }
    }

    // Pleasanter は、Cookie は有効なのに利用者が使えないとき（無効・ロックアウト・削除）、Cookie を破棄して自分のログイン画面（<ベース URL>users/login。クエリなし）へ 302 で転送する
    // （Pleasanter 1.5.6.1 のソースの Filters/CheckContextAttributes.cs と、1.5.11.0 の実機で確認）。
    // 転送先がそれと完全に一致するときだけ UserUnavailable にし、ほかの転送（URL の誤り・前段の別のログイン画面・契約期限の ?expired=1 など）は Redirect のままにする。
    private static bool IsLoginRedirect(Uri? location, Uri requestUri, Uri baseUrl)
    {
        if (location is null)
        {
            return false;
        }

        var resolved = location.IsAbsoluteUri ? location : new Uri(requestUri, location);
        return resolved.Scheme == baseUrl.Scheme
            && string.Equals(resolved.Authority, baseUrl.Authority, StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrEmpty(resolved.Query)
            && string.IsNullOrEmpty(resolved.Fragment)
            && string.Equals(resolved.AbsolutePath, new Uri(baseUrl, "users/login").AbsolutePath, StringComparison.OrdinalIgnoreCase);
    }

    private static SessionResult Failed(SessionFailureReason reason) => new(SessionCheck.Failed) { FailureReason = reason };

    // 応答は 1 件の本人行だけのはずなので、大きい応答は読まずに拒否する。
    private static async Task<byte[]?> ReadLimitedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaxResponseBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    // 応答の検証: ステータス（本文の StatusCode）、件数（TotalCount と Data が 1 件）、ID（正の整数）、
    // テナント（含まれていれば呼び出し側の TenantId と照合できるように返す）。
    internal static SessionResult Parse(byte[]? body, bool requireTenant = false)
    {
        if (body is null)
        {
            return Failed(SessionFailureReason.ResponseTooLarge);
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !Number(root, "StatusCode", out var status) || status != 200
                || !root.TryGetProperty("Response", out var response) || response.ValueKind != JsonValueKind.Object
                || !Number(response, "TotalCount", out var total)
                || !response.TryGetProperty("Data", out var data) || data.ValueKind != JsonValueKind.Array)
            {
                return Failed(SessionFailureReason.UnexpectedShape);
            }

            if (total != 1 || data.GetArrayLength() != 1)
            {
                return Failed(SessionFailureReason.NotSingle);
            }

            var row = data[0];
            if (row.ValueKind != JsonValueKind.Object || !Number(row, "UserId", out var userId) || userId is <= 0 or > int.MaxValue)
            {
                return Failed(SessionFailureReason.UnexpectedShape);
            }

            int? tenant = null;
            if (row.TryGetProperty("TenantId", out _) || requireTenant)
            {
                if (!Number(row, "TenantId", out var tenantId) || tenantId is <= 0 or > int.MaxValue)
                {
                    return Failed(SessionFailureReason.UnexpectedShape);
                }

                tenant = (int)tenantId;
            }

            var loginId = row.TryGetProperty("LoginId", out var login) && login.ValueKind == JsonValueKind.String ? login.GetString() ?? "" : "";
            if (string.IsNullOrWhiteSpace(loginId))
            {
                return Failed(SessionFailureReason.UnexpectedShape);
            }
            var displayName = row.TryGetProperty("Name", out var name) && name.ValueKind == JsonValueKind.String
                ? name.GetString()?.Trim()
                : null;
            int? deptId = Number(row, "DeptId", out var dept) && dept is >= 0 and <= int.MaxValue ? (int)dept : null;
            // 真偽値だけを受け付ける。文字列や数値は推測で読み替えず null にする（認可で使うので、取り違えを避ける）。
            bool? tenantManager = row.TryGetProperty("TenantManager", out var manager)
                ? manager.ValueKind switch
                {
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    _ => null
                }
                : null;
            return new SessionResult(SessionCheck.Verified, (int)userId, loginId, tenant)
            {
                DeptId = deptId,
                TenantManager = tenantManager,
                DisplayName = string.IsNullOrEmpty(displayName) ? null : displayName,
            };
        }
        catch (JsonException)
        {
            return Failed(SessionFailureReason.UnexpectedShape);
        }
    }

    // 数値または数字だけの文字列を受け付ける（Pleasanter は ID を数値で返すが、文字列でも解釈する）。
    private static bool Number(JsonElement element, string name, out long value)
    {
        value = 0;
        if (!element.TryGetProperty(name, out var property))
        {
            return false;
        }

        return property.ValueKind switch
        {
            JsonValueKind.Number => property.TryGetInt64(out value),
            JsonValueKind.String => long.TryParse(property.GetString(), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out value),
            _ => false
        };
    }
}

// 転送する Cookie を限定して組み立てる。名前の完全一致（と分割された名前）以外は渡さない。
public static class PleasanterSessionCookies
{
    private const int MaxLength = 8192;

    /// <summary>Cookie の値 1 つあたりの既定の上限（文字数）。</summary>
    public const int DefaultMaxValueLength = 4096;

    // 要求の Cookie ヘッダーから、許可した名前だけを取り出して 1 つの値にする。該当がなければ null。
    public static string? Select(IEnumerable<string> headers, string cookieName) =>
        Select(headers, [cookieName], DefaultMaxValueLength);

    /// <summary>
    /// 複数の認証 Cookie 名（それぞれの分割 <c>C1</c>… を含む）だけを取り出す。値が <paramref name="maxValueLength"/> を超える Cookie があれば <c>null</c>。
    /// </summary>
    public static string? Select(IEnumerable<string> headers, IReadOnlyCollection<string> cookieNames, int maxValueLength = DefaultMaxValueLength)
    {
        var picked = new List<string>();
        foreach (var header in headers)
        {
            if (header is null)
            {
                continue;
            }

            foreach (var part in header.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var separator = part.IndexOf('=');
                if (separator <= 0)
                {
                    continue;
                }

                var name = part[..separator];
                var value = part[(separator + 1)..];
                if (!cookieNames.Any(cookieName => Allowed(name, cookieName)) || !SafeValue(value))
                {
                    continue;
                }

                if (value.Length > maxValueLength)
                {
                    return null;
                }

                picked.Add(part);
            }
        }

        var result = string.Join("; ", picked);
        return picked.Count == 0 || result.Length > MaxLength ? null : result;
    }

    // ASP.NET Core の分割 Cookie は、元の名前に C1, C2... を付ける。
    private static bool Allowed(string name, string cookieName) =>
        string.Equals(name, cookieName, StringComparison.Ordinal)
        || (name.Length > cookieName.Length && name.StartsWith(cookieName, StringComparison.Ordinal)
            && name[cookieName.Length] == 'C' && name.AsSpan(cookieName.Length + 1).Length is > 0 and <= 3
            && name.AsSpan(cookieName.Length + 1).ToString().All(char.IsAsciiDigit));

    // 制御文字・空白・区切りを含む値は渡さない。
    private static bool SafeValue(string value) => value.Length > 0 && value.All(c => c is > ' ' and < (char)0x7F and not ';' and not ',' and not '\\');
}
