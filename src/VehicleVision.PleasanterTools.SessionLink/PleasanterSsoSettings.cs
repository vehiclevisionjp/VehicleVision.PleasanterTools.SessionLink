using System.Globalization;

namespace VehicleVision.PleasanterTools.SessionLink;

/// <summary>
/// 設定の値から <see cref="PleasanterSsoOptions"/> を読むときの鍵の名前。アプリの接頭辞（末尾の下線を含む。例: <c>ATOMFEED_</c>）に続けて使う。
/// 本人確認の項目（<see cref="PleasanterSsoOptions"/>）と、管理画面の項目（<see cref="PleasanterSsoAdminSettings"/>）の鍵を持つ。
/// 鍵の名前は、Core.Web の <c>PleasanterSsoSettingKeys</c> と同じ。
/// </summary>
public sealed class PleasanterSsoOptionKeys
{
    /// <param name="prefix">アプリの設定の接頭辞。末尾の下線も含める（例: <c>ATOMFEED_</c>）。鍵は <c>{prefix}PLEASANTERSSO_…</c> になる。</param>
    public PleasanterSsoOptionKeys(string prefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        Prefix = prefix + "PLEASANTERSSO_";
    }

    private string Prefix { get; }

    /// <summary><see cref="PleasanterSsoAdminSettings.Enabled"/>（<c>true</c>／<c>false</c>）。Core.Web と同じ名前。</summary>
    public string EnabledKey => Prefix + "ENABLED";

    /// <summary><see cref="PleasanterSsoAdminSettings.LoginUrl"/>。Core.Web と同じ名前。</summary>
    public string LoginUrlKey => Prefix + "LOGINURL";

    /// <summary><see cref="PleasanterSsoAdminSettings.LogoutUrl"/>。Core.Web と同じ名前。</summary>
    public string LogoutUrlKey => Prefix + "LOGOUTURL";

    /// <summary><see cref="PleasanterSsoAdminSettings.ButtonLabel"/>。Core.Web と同じ名前。</summary>
    public string ButtonLabelKey => Prefix + "BUTTONLABEL";

    /// <summary><see cref="PleasanterSsoAdminSettings.RevalidateInterval"/> の分（1〜60）。Core.Web と同じ名前。</summary>
    public string RevalidateMinutesKey => Prefix + "REVALIDATEMINUTES";

    /// <summary><see cref="PleasanterSsoAdminSettings.UnknownUser"/>（<see cref="PleasanterSsoUnknownUserPolicy"/> の名前）。Core.Web と同じ名前。</summary>
    public string UnknownUserKey => Prefix + "UNKNOWNUSER";

    /// <summary><see cref="PleasanterSsoAdminSettings.RegisterRole"/>。Core.Web と同じ名前。</summary>
    public string RegisterRoleKey => Prefix + "REGISTERROLE";

    /// <summary><see cref="PleasanterSsoAdminSettings.AllowedDeptIds"/>（カンマか改行で区切る）。Core.Web と同じ名前。</summary>
    public string AllowedDeptIdsKey => Prefix + "ALLOWEDDEPTIDS";

    /// <summary><see cref="PleasanterSsoAdminSettings.AllowedGroupIds"/>（カンマか改行で区切る）。Core.Web と同じ名前。</summary>
    public string AllowedGroupIdsKey => Prefix + "ALLOWEDGROUPIDS";

    /// <summary><see cref="PleasanterSsoOptions.BaseUrl"/>（必須）。Core.Web と同じ名前。</summary>
    public string InternalBaseUrlKey => Prefix + "INTERNALBASEURL";

    /// <summary><see cref="PleasanterSsoOptions.AllowInternalHttp"/>（<c>true</c>／<c>false</c>）。</summary>
    public string AllowInternalHttpKey => Prefix + "ALLOWINTERNALHTTP";

    /// <summary>
    /// 転送する認証 Cookie の名前（カンマか改行で区切る）。先頭が <see cref="PleasanterSsoOptions.CookieName"/>、残りが
    /// <see cref="PleasanterSsoOptions.AdditionalCookieNames"/>。**名前の完全一致**（と分割の <c>C1</c>…）。Core.Web と同じ名前だが、前方一致ではない。
    /// </summary>
    public string CookieNamesKey => Prefix + "COOKIENAMES";

    /// <summary><see cref="PleasanterSsoOptions.MaxCookieValueLength"/>（1〜8192）。</summary>
    public string MaxCookieValueLengthKey => Prefix + "MAXCOOKIEVALUELENGTH";

    /// <summary><see cref="PleasanterSsoOptions.StrictVerification"/>（<c>true</c>／<c>false</c>）。</summary>
    public string StrictVerificationKey => Prefix + "STRICTVERIFICATION";

    /// <summary><see cref="PleasanterSsoOptions.Timeout"/> の秒（1〜30）。Core.Web と同じ名前。</summary>
    public string TimeoutSecondsKey => Prefix + "TIMEOUTSECONDS";

    /// <summary><see cref="PleasanterSsoOptions.RequireApiKey"/>（<c>true</c>／<c>false</c>）。</summary>
    public string RequireApiKeyKey => Prefix + "REQUIREAPIKEY";

    /// <summary><see cref="PleasanterApiKeyPolicy.MinimumLength"/>（0〜128）。</summary>
    public string ApiKeyMinimumLengthKey => Prefix + "APIKEYMINIMUMLENGTH";

    /// <summary><see cref="PleasanterApiKeyPolicy.RequirePleasanterFormat"/>（<c>true</c>／<c>false</c>）。</summary>
    public string ApiKeyRequirePleasanterFormatKey => Prefix + "APIKEYREQUIREPLEASANTERFORMAT";
}

/// <summary>設定の誤りの種類。アプリが自分の文言（多言語など）に置き換えるために使う。</summary>
public enum PleasanterSsoSettingError
{
    /// <summary>必須の値が無い。</summary>
    Required,
    /// <summary>URL の形が不正（絶対 URL でない・http(s) でない・問い合わせ文字列・断片・資格情報を含む）。</summary>
    UrlInvalid,
    /// <summary>http の URL だが、内部の http を許可していない。</summary>
    HttpNotAllowed,
    /// <summary><c>true</c>／<c>false</c> でない。</summary>
    BooleanInvalid,
    /// <summary>整数でない、または範囲の外。</summary>
    IntegerRangeInvalid,
    /// <summary>Cookie の名前に使えない文字がある。</summary>
    CookieNameInvalid,
    /// <summary>アプリ自身の Cookie と重なる名前がある。</summary>
    CookieNameOverlapsOwn,
    /// <summary>転送する Cookie の名前が 1 つも無い。</summary>
    CookieNamesEmpty,
    /// <summary>有効にしたのに、必須の値（<c>INTERNALBASEURL</c>・<c>LOGINURL</c>）が無い。<see cref="PleasanterSsoSettingException.Key"/> は欠けている鍵。</summary>
    RequiredWhenEnabled,
    /// <summary>一覧（列挙の名前・役割）に無い値。数値で書いた列挙も含む。</summary>
    UnknownValue,
    /// <summary>ブラウザへ返す URL の形が不正（<c>/</c> で始まる同じホストのパスでも、http(s) の絶対 URL でもない）。</summary>
    BrowserUrlInvalid,
    /// <summary>ID の一覧が長すぎる（64 件・1024 文字を超える）。</summary>
    IdListTooLong,
    /// <summary>ID の一覧に、正の整数でない値がある（空の項目だけの指定も含む）。</summary>
    IdListInvalid
}

/// <summary>
/// 設定の誤り。<see cref="Key"/> に誤った鍵、<see cref="Error"/> に種類が入る。
/// 文言には値を含めない（URL に資格情報を書いた誤りなどを、記録に残さないため）。
/// </summary>
public sealed class PleasanterSsoSettingException : FormatException
{
    public PleasanterSsoSettingException(PleasanterSsoSettingError error, string key, string message)
        : base(message)
    {
        Error = error;
        Key = key;
    }

    public PleasanterSsoSettingError Error { get; }

    public string Key { get; }
}

public sealed partial record PleasanterSsoOptions
{
    /// <summary><see cref="CookieName"/> の既定値。<c>Pleasanter_SessionGuid</c> は既定で送らない。</summary>
    public const string DefaultCookieName = ".AspNetCore.Cookies";

    /// <summary><see cref="Timeout"/> の既定値（秒）。</summary>
    public const int DefaultTimeoutSeconds = 10;

    /// <summary>設定の値から読むときの、時間切れの秒の下限。</summary>
    public const int MinimumTimeoutSeconds = 1;

    /// <summary>設定の値から読むときの、時間切れの秒の上限。</summary>
    public const int MaximumTimeoutSeconds = 30;

    /// <summary>設定の値から読むときの、Cookie の値の上限（文字数）の上限。転送する Cookie 全体の上限と同じ。</summary>
    public const int MaximumCookieValueLength = 8192;

    /// <summary>
    /// 設定の値（環境変数・設定ファイルなど）から読む。鍵は <see cref="PleasanterSsoOptionKeys"/>。値が空（空白だけを含む）なら既定値。
    /// <c>Microsoft.Extensions.Configuration</c> には依存しない。<c>IConfiguration</c> からは <c>key =&gt; configuration[key]</c>、
    /// 環境変数からは <c>Environment.GetEnvironmentVariable</c> を渡す。
    /// </summary>
    /// <param name="valueOf">鍵から値を返す関数。無ければ <c>null</c> を返す。</param>
    /// <param name="prefix">アプリの設定の接頭辞。末尾の下線も含める（例: <c>ATOMFEED_</c>）。</param>
    /// <param name="ownCookiePrefix">
    /// アプリ自身の Cookie の名前の接頭辞（例: <c>__Host-PortalApp</c>）。指定すると、これと重なる Cookie の名前（どちらかがもう一方で始まる。大文字小文字を区別しない）を拒否する。
    /// </param>
    /// <exception cref="PleasanterSsoSettingException">設定の誤り。</exception>
    public static PleasanterSsoOptions FromValues(Func<string, string?> valueOf, string prefix, string? ownCookiePrefix = null)
    {
        ArgumentNullException.ThrowIfNull(valueOf);
        var keys = new PleasanterSsoOptionKeys(prefix);
        string Value(string key) => valueOf(key)?.Trim() ?? string.Empty;

        var allowHttp = ParseBoolean(Value(keys.AllowInternalHttpKey), keys.AllowInternalHttpKey);
        var baseUrl = ParseBaseUrl(Value(keys.InternalBaseUrlKey), keys.InternalBaseUrlKey, allowHttp, keys.AllowInternalHttpKey);
        var cookieNames = ParseCookieNames(Value(keys.CookieNamesKey), keys.CookieNamesKey, ownCookiePrefix);
        var maxCookieValueLength = ParseInteger(Value(keys.MaxCookieValueLengthKey), keys.MaxCookieValueLengthKey,
            PleasanterSessionCookies.DefaultMaxValueLength, 1, MaximumCookieValueLength);
        var timeoutSeconds = ParseInteger(Value(keys.TimeoutSecondsKey), keys.TimeoutSecondsKey,
            DefaultTimeoutSeconds, MinimumTimeoutSeconds, MaximumTimeoutSeconds);
        var apiKeyMinimumLength = ParseInteger(Value(keys.ApiKeyMinimumLengthKey), keys.ApiKeyMinimumLengthKey, 0, 0, 128);

        return new PleasanterSsoOptions
        {
            BaseUrl = baseUrl,
            AllowInternalHttp = allowHttp,
            CookieName = cookieNames[0],
            AdditionalCookieNames = cookieNames[1..],
            MaxCookieValueLength = maxCookieValueLength,
            StrictVerification = ParseBoolean(Value(keys.StrictVerificationKey), keys.StrictVerificationKey),
            Timeout = TimeSpan.FromSeconds(timeoutSeconds),
            RequireApiKey = ParseBoolean(Value(keys.RequireApiKeyKey), keys.RequireApiKeyKey),
            ApiKeyPolicy = new PleasanterApiKeyPolicy
            {
                MinimumLength = apiKeyMinimumLength,
                RequirePleasanterFormat = ParseBoolean(Value(keys.ApiKeyRequirePleasanterFormatKey), keys.ApiKeyRequirePleasanterFormatKey)
            }
        };
    }

    /// <summary>設定の値を辞書から読む（<see cref="FromValues(Func{string, string?}, string, string?)"/> と同じ）。</summary>
    /// <exception cref="PleasanterSsoSettingException">設定の誤り。</exception>
    public static PleasanterSsoOptions FromValues(IReadOnlyDictionary<string, string?> values, string prefix, string? ownCookiePrefix = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        return FromValues(key => values.TryGetValue(key, out var value) ? value : null, prefix, ownCookiePrefix);
    }

    private static Uri ParseBaseUrl(string value, string key, bool allowHttp, string allowHttpKey)
    {
        if (value.Length == 0)
        {
            throw new PleasanterSsoSettingException(PleasanterSsoSettingError.Required, key, $"{key} を指定してください。");
        }
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            || uri.Query.Length > 0 || uri.Fragment.Length > 0 || uri.UserInfo.Length > 0)
        {
            throw new PleasanterSsoSettingException(PleasanterSsoSettingError.UrlInvalid, key,
                $"{key} は http(s) の絶対 URL で書いてください（問い合わせ文字列・断片・資格情報は不可）。");
        }
        if (uri.Scheme == Uri.UriSchemeHttp && !allowHttp)
        {
            throw new PleasanterSsoSettingException(PleasanterSsoSettingError.HttpNotAllowed, key,
                $"{key} が http です。内部の http で接続する場合は {allowHttpKey} を true にしてください。");
        }
        return uri.AbsolutePath.EndsWith('/') ? uri : new Uri(uri.GetLeftPart(UriPartial.Path) + "/");
    }

    private static string[] ParseCookieNames(string raw, string key, string? ownCookiePrefix)
    {
        if (raw.Length == 0)
        {
            return [DefaultCookieName];
        }
        var names = new List<string>();
        foreach (var part in raw.Split([',', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!part.All(IsCookieNameCharacter))
            {
                throw new PleasanterSsoSettingException(PleasanterSsoSettingError.CookieNameInvalid, key,
                    $"{key} に Cookie の名前として使えない文字があります。");
            }
            if (!string.IsNullOrWhiteSpace(ownCookiePrefix)
                && (part.StartsWith(ownCookiePrefix, StringComparison.OrdinalIgnoreCase)
                    || ownCookiePrefix.StartsWith(part, StringComparison.OrdinalIgnoreCase)))
            {
                throw new PleasanterSsoSettingException(PleasanterSsoSettingError.CookieNameOverlapsOwn, key,
                    $"{key} に、アプリ自身の Cookie（{ownCookiePrefix} で始まる名前）と重なる指定があります。");
            }
            if (!names.Contains(part, StringComparer.Ordinal))
            {
                names.Add(part);
            }
        }
        if (names.Count == 0)
        {
            throw new PleasanterSsoSettingException(PleasanterSsoSettingError.CookieNamesEmpty, key,
                $"{key} に転送する Cookie の名前がありません。");
        }
        return [.. names];
    }

    // RFC 6265 の cookie-name（token）に使える文字だけを許す。
    private static bool IsCookieNameCharacter(char character) =>
        character is > ' ' and < (char)0x7F
        && "()<>@,;:\\\"/[]?={}".IndexOf(character, StringComparison.Ordinal) < 0;

    internal static bool ParseBoolean(string value, string key)
    {
        if (value.Length == 0)
        {
            return false;
        }
        if (!bool.TryParse(value, out var parsed))
        {
            throw new PleasanterSsoSettingException(PleasanterSsoSettingError.BooleanInvalid, key,
                $"{key} は true か false で指定してください。");
        }
        return parsed;
    }

    internal static int ParseInteger(string value, string key, int defaultValue, int minimum, int maximum)
    {
        if (value.Length == 0)
        {
            return defaultValue;
        }
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) || parsed < minimum || parsed > maximum)
        {
            throw new PleasanterSsoSettingException(PleasanterSsoSettingError.IntegerRangeInvalid, key,
                $"{key} は {minimum} 以上 {maximum} 以下の整数で指定してください。");
        }
        return parsed;
    }
}
