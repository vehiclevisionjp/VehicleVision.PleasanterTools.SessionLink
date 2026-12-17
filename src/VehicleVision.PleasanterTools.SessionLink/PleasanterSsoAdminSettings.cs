using System.Collections.Immutable;
using System.Globalization;

namespace VehicleVision.PleasanterTools.SessionLink;

/// <summary>本アプリに居ない利用者が Pleasanter から来たときの扱い。Core.Web の同名の型と、名前・値・既定が同じ。</summary>
public enum PleasanterSsoUnknownUserPolicy
{
    /// <summary>登録せず、拒否する（既定）。</summary>
    Reject = 0,

    /// <summary>本アプリへ登録する（登録時の役割は <see cref="PleasanterSsoAdminSettings.RegisterRole"/>）。</summary>
    Register = 1
}

/// <summary>
/// 管理画面（アプリの設定）で決める、Pleasanter のログイン（SSO）の項目。
/// 本人確認の項目（内部 URL・Cookie の名前・時間切れなど）は <see cref="PleasanterSsoOptions"/> が持ち、ここには含めない。
/// </summary>
/// <remarks>
/// 鍵は <see cref="PleasanterSsoOptionKeys"/>。値が空（空白だけを含む）なら既定値。API キーによる代行の経路は持たない。
/// </remarks>
public sealed record PleasanterSsoAdminSettings
{
    /// <summary><see cref="RevalidateInterval"/> の既定値（分）。</summary>
    public const int DefaultRevalidateMinutes = 5;

    /// <summary>設定の値から読むときの、再検証の間隔の下限（分）。</summary>
    public const int MinimumRevalidateMinutes = 1;

    /// <summary>設定の値から読むときの、再検証の間隔の上限（分）。</summary>
    public const int MaximumRevalidateMinutes = 60;

    /// <summary>許可する組織（グループ）の ID の件数の上限。</summary>
    public const int MaximumIdCount = 64;

    /// <summary>許可する組織（グループ）の ID の一覧を書いた文字列の長さの上限。</summary>
    public const int MaximumIdListLength = 1024;

    /// <summary>Pleasanter のログインを使うか。使わないなら問い合わせない。</summary>
    public bool Enabled { get; init; }

    /// <summary>ログインへ進むためのブラウザの URL。<c>/</c> で始まる同じホストのパスか、http(s) の絶対 URL。</summary>
    public string LoginUrl { get; init; } = string.Empty;

    /// <summary>ログアウトのブラウザの URL（形は <see cref="LoginUrl"/> と同じ）。空なら無い。</summary>
    public string LogoutUrl { get; init; } = string.Empty;

    /// <summary>ログインのボタンの文言。空ならアプリの既定の文言。</summary>
    public string ButtonLabel { get; init; } = string.Empty;

    /// <summary>ログイン後に、Pleasanter に本人を聞き直す間隔。</summary>
    public TimeSpan RevalidateInterval { get; init; } = TimeSpan.FromMinutes(DefaultRevalidateMinutes);

    /// <summary>アプリに居ない利用者の扱い。</summary>
    public PleasanterSsoUnknownUserPolicy UnknownUser { get; init; }

    /// <summary><see cref="PleasanterSsoUnknownUserPolicy.Register"/> で登録するときの役割。</summary>
    public string RegisterRole { get; init; } = string.Empty;

    /// <summary>許可する組織の ID。組織・グループのどちらにも指定が無ければ、所属は確かめない。</summary>
    public ImmutableArray<int> AllowedDeptIds { get; init; } = [];

    /// <summary>許可するグループの ID（子グループも含めてたどるかは、判定する側が決める）。</summary>
    public ImmutableArray<int> AllowedGroupIds { get; init; } = [];

    /// <summary>許可する組織・グループの指定がある（所属を確かめる）。</summary>
    public bool HasMembershipRestriction => !AllowedDeptIds.IsDefaultOrEmpty || !AllowedGroupIds.IsDefaultOrEmpty;

    /// <summary>
    /// 許可する組織・グループを、許可の一覧（<see cref="LoginAccessRules"/>）へ写す。拒否の一覧は空。
    /// 評価は <see cref="LoginAccessEvaluator"/>。指定が無ければ <see cref="LoginAccessRules.IsEmpty"/> になる。
    /// </summary>
    public LoginAccessRules ToLoginAccessRules() => new()
    {
        Allow = new LoginAccessRule
        {
            Depts = AllowedDeptIds.IsDefault ? [] : [.. AllowedDeptIds.Select(id => (long)id)],
            Groups = AllowedGroupIds.IsDefault ? [] : [.. AllowedGroupIds.Select(id => (long)id)]
        }
    };

    /// <summary>
    /// 設定の値（環境変数・設定ファイルなど）から読む。無効のときも、真偽・整数・列挙・役割・URL・ID の一覧の誤記は拒否する。
    /// <c>Microsoft.Extensions.Configuration</c> には依存しない（<c>key =&gt; configuration[key]</c> を渡す）。
    /// </summary>
    /// <param name="valueOf">鍵から値を返す関数。無ければ <c>null</c> を返す。</param>
    /// <param name="prefix">アプリの設定の接頭辞。末尾の下線も含める（例: <c>ATOMFEED_</c>）。</param>
    /// <param name="registerRoles">登録時の役割に使える名前の一覧。</param>
    /// <param name="defaultRegisterRole">役割が空のときの既定。<paramref name="registerRoles"/> に含まれていること。</param>
    /// <exception cref="PleasanterSsoSettingException">設定の誤り。</exception>
    /// <exception cref="ArgumentException">役割の一覧が空・空の名前を含む、または既定の役割が一覧に無い。</exception>
    public static PleasanterSsoAdminSettings FromValues(
        Func<string, string?> valueOf, string prefix, IReadOnlyList<string> registerRoles, string defaultRegisterRole)
    {
        ArgumentNullException.ThrowIfNull(valueOf);
        ArgumentNullException.ThrowIfNull(registerRoles);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultRegisterRole);
        if (registerRoles.Count == 0 || registerRoles.Any(string.IsNullOrWhiteSpace)
            || !registerRoles.Contains(defaultRegisterRole, StringComparer.Ordinal))
        {
            throw new ArgumentException("役割の一覧と、その一覧に含まれる既定の役割を指定してください。", nameof(registerRoles));
        }

        var keys = new PleasanterSsoOptionKeys(prefix);
        string Value(string key) => valueOf(key)?.Trim() ?? string.Empty;

        var enabled = PleasanterSsoOptions.ParseBoolean(Value(keys.EnabledKey), keys.EnabledKey);
        var loginUrl = Value(keys.LoginUrlKey);
        var logoutUrl = Value(keys.LogoutUrlKey);
        var unknownUser = ParseUnknownUser(Value(keys.UnknownUserKey), keys.UnknownUserKey);
        var registerRole = ParseRole(Value(keys.RegisterRoleKey), keys.RegisterRoleKey, registerRoles, defaultRegisterRole);
        var revalidateMinutes = PleasanterSsoOptions.ParseInteger(Value(keys.RevalidateMinutesKey), keys.RevalidateMinutesKey,
            DefaultRevalidateMinutes, MinimumRevalidateMinutes, MaximumRevalidateMinutes);
        var allowedDeptIds = ParseIdList(Value(keys.AllowedDeptIdsKey), keys.AllowedDeptIdsKey);
        var allowedGroupIds = ParseIdList(Value(keys.AllowedGroupIdsKey), keys.AllowedGroupIdsKey);
        if (loginUrl.Length > 0)
        {
            ValidateBrowserUrl(loginUrl, keys.LoginUrlKey);
        }
        if (logoutUrl.Length > 0)
        {
            ValidateBrowserUrl(logoutUrl, keys.LogoutUrlKey);
        }
        if (enabled)
        {
            RequireWhenEnabled(Value(keys.InternalBaseUrlKey), keys.InternalBaseUrlKey, keys.EnabledKey);
            RequireWhenEnabled(loginUrl, keys.LoginUrlKey, keys.EnabledKey);
        }

        return new PleasanterSsoAdminSettings
        {
            Enabled = enabled,
            LoginUrl = loginUrl,
            LogoutUrl = logoutUrl,
            ButtonLabel = Value(keys.ButtonLabelKey),
            RevalidateInterval = TimeSpan.FromMinutes(revalidateMinutes),
            UnknownUser = unknownUser,
            RegisterRole = registerRole,
            AllowedDeptIds = allowedDeptIds,
            AllowedGroupIds = allowedGroupIds
        };
    }

    /// <summary>設定の値を辞書から読む（<see cref="FromValues(Func{string, string?}, string, IReadOnlyList{string}, string)"/> と同じ）。</summary>
    /// <exception cref="PleasanterSsoSettingException">設定の誤り。</exception>
    public static PleasanterSsoAdminSettings FromValues(
        IReadOnlyDictionary<string, string?> values, string prefix, IReadOnlyList<string> registerRoles, string defaultRegisterRole)
    {
        ArgumentNullException.ThrowIfNull(values);
        return FromValues(key => values.TryGetValue(key, out var value) ? value : null, prefix, registerRoles, defaultRegisterRole);
    }

    private static void RequireWhenEnabled(string value, string key, string enabledKey)
    {
        if (value.Length == 0)
        {
            throw new PleasanterSsoSettingException(PleasanterSsoSettingError.RequiredWhenEnabled, key,
                $"{enabledKey} を有効にしたときは {key} が要ります。");
        }
    }

    private static PleasanterSsoUnknownUserPolicy ParseUnknownUser(string value, string key)
    {
        if (value.Length == 0)
        {
            return PleasanterSsoUnknownUserPolicy.Reject;
        }
        // 名前だけを受け付ける。数値（"1"・"-1"）と、Enum.TryParse が受ける「Reject,Register」のような複数指定は拒否する
        var names = Enum.GetNames<PleasanterSsoUnknownUserPolicy>();
        var name = names.FirstOrDefault(candidate => string.Equals(candidate, value, StringComparison.OrdinalIgnoreCase))
            ?? throw UnknownValue(key, string.Join(" / ", names));
        return Enum.Parse<PleasanterSsoUnknownUserPolicy>(name);
    }

    private static string ParseRole(string value, string key, IReadOnlyList<string> roles, string defaultRole) =>
        value.Length == 0
            ? defaultRole
            : roles.FirstOrDefault(role => string.Equals(role, value, StringComparison.OrdinalIgnoreCase))
                ?? throw UnknownValue(key, string.Join(" / ", roles));

    private static PleasanterSsoSettingException UnknownValue(string key, string names) =>
        new(PleasanterSsoSettingError.UnknownValue, key, $"{key} に知らない値が入っています（使えるのは {names}）。");

    private static void ValidateBrowserUrl(string value, string key)
    {
        if (value.StartsWith('/'))
        {
            if (value.StartsWith("//", StringComparison.Ordinal)
                || value.StartsWith("/\\", StringComparison.Ordinal)
                || value.Any(char.IsControl))
            {
                throw BrowserUrlInvalid(key);
            }
            return;
        }
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            throw BrowserUrlInvalid(key);
        }
    }

    private static PleasanterSsoSettingException BrowserUrlInvalid(string key) =>
        new(PleasanterSsoSettingError.BrowserUrlInvalid, key,
            $"{key} は / で始まる同じホストのパスか、http(s) の絶対 URL で書いてください。");

    private static ImmutableArray<int> ParseIdList(string raw, string key)
    {
        if (raw.Length == 0)
        {
            return [];
        }
        var parts = raw.Split([',', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (raw.Length > MaximumIdListLength || parts.Length > MaximumIdCount)
        {
            throw new PleasanterSsoSettingException(PleasanterSsoSettingError.IdListTooLong, key,
                $"{key} は正の ID を {MaximumIdCount} 件以内、{MaximumIdListLength} 文字以内で指定してください。");
        }
        var ids = ImmutableArray.CreateBuilder<int>();
        foreach (var part in parts)
        {
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
            {
                throw new PleasanterSsoSettingException(PleasanterSsoSettingError.IdListInvalid, key,
                    $"{key} は正の ID をカンマか改行で区切って指定してください。");
            }
            if (!ids.Contains(id))
            {
                ids.Add(id);
            }
        }
        // 「,」だけのように、区切りしかない指定
        if (ids.Count == 0)
        {
            throw new PleasanterSsoSettingException(PleasanterSsoSettingError.IdListInvalid, key,
                $"{key} は正の ID をカンマか改行で区切って指定してください。");
        }
        return ids.ToImmutable();
    }
}
