using System.Text.Json;
using System.Text.Json.Serialization;

namespace VehicleVision.PleasanterTools.SessionLink;

/// <summary>規則の 1 ノードの指定。</summary>
public enum LoginPolicyEffect
{
    Unspecified,
    Allow,
    Deny
}

/// <summary>判定の決め手になった階層。<see cref="None"/> は、どの階層にも指定がなかったこと。</summary>
public enum LoginPolicyLevel
{
    None,
    Tenant,
    Department,
    Group,
    User,
    TenantManagerRequirement,
    TenantManagerGrant,
    PrivilegedUser
}

/// <summary>
/// アプリが保持する規則の木。テナント ＞ 組織（並列）＞ グループ（並列）＞ ユーザー。
/// 保存・読み込みはアプリの仕事で、ここは値の入れ物だけ。キーは Pleasanter の ID。
/// </summary>
public sealed record LoginPolicyRules
{
    private static readonly JsonSerializerOptions Settings = new()
    {
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        Converters = { new JsonStringEnumConverter<LoginPolicyEffect>(allowIntegerValues: false) }
    };

    public LoginPolicyEffect Tenant { get; init; }
    public IReadOnlyDictionary<int, LoginPolicyEffect> Departments { get; init; } = new Dictionary<int, LoginPolicyEffect>();
    public IReadOnlyDictionary<int, LoginPolicyEffect> Groups { get; init; } = new Dictionary<int, LoginPolicyEffect>();
    public IReadOnlyDictionary<int, LoginPolicyEffect> Users { get; init; } = new Dictionary<int, LoginPolicyEffect>();

    /// <summary>権限ツリーの許可に加え、本人確認で <c>TenantManager=true</c> が得られた場合だけ通す。</summary>
    public bool RequireTenantManager { get; init; }

    /// <summary>ツリーの許可と確認済みテナント管理者のいずれかを通す。</summary>
    public bool TenantManagerOrLoginPolicy { get; init; }

    /// <summary>特権ユーザーの照合対象となるテナント。</summary>
    public int? PrivilegedTenantId { get; init; }

    /// <summary>管理者が Pleasanter の Security.PrivilegedUsers と同期するログイン ID。</summary>
    public IReadOnlyList<string> PrivilegedUsers { get; init; } = [];

    /// <summary>アプリの設定から規則を読む。未設定は null、不正な設定は例外として返す。</summary>
    public static LoginPolicyRules? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        LoginPolicyRules? rules;
        try
        {
            rules = JsonSerializer.Deserialize<LoginPolicyRules>(json, Settings);
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("The login policy must be a JSON object with recognized settings and policy effects.");
        }

        if (rules is null || !HasValidIds(rules.Departments) || !HasValidIds(rules.Groups) || !HasValidIds(rules.Users))
        {
            throw new InvalidOperationException("The login policy must contain positive IDs in its department, group and user rules.");
        }

        if (rules.RequireTenantManager && rules.TenantManagerOrLoginPolicy
            || rules.PrivilegedUsers is null
            || rules.PrivilegedUsers.Count > 0 && (rules.PrivilegedTenantId is not > 0
                || rules.PrivilegedUsers.Any(string.IsNullOrWhiteSpace)))
        {
            throw new InvalidOperationException("The login policy has conflicting tenant administrator settings or an invalid privileged user list.");
        }

        return rules;
    }

    private static bool HasValidIds(IReadOnlyDictionary<int, LoginPolicyEffect>? rules) =>
        rules is not null && rules.Keys.All(id => id > 0);
}

/// <summary>判定（許可／拒否）と、決め手になった階層・対象（<see cref="TargetId"/>。テナントと該当なしは null）。</summary>
public sealed record LoginPolicyDecision(bool Allowed, LoginPolicyLevel Level, int? TargetId, string Reason);

/// <summary>
/// まとめた口（<see cref="PleasanterSsoClient.EvaluateLoginPolicyAsync"/>）の結果。<see cref="Decision"/> に判定と理由、
/// <see cref="Membership"/> に所属の取得結果を持つ（規則を取れなかった場合など、所属を取っていないときは null）。
/// </summary>
public sealed record LoginPolicyOutcome(LoginPolicyDecision Decision, MembershipCheck? Membership = null)
{
    public bool Allowed => Decision.Allowed;

    /// <summary>評価できなかった場合の拒否。</summary>
    public static LoginPolicyOutcome Denied(string reason, MembershipCheck? membership = null) =>
        new(new LoginPolicyDecision(false, LoginPolicyLevel.None, null, reason), membership);
}

/// <summary>
/// ログインの可否を規則の木から決める純粋な評価器。通信も保存も持たない。
/// 下位が上位を上書きする（ユーザー ＞ グループ ＞ 組織 ＞ テナント）。指定のある最も下位の階層で決め、
/// 同じ階層の複数の所属では拒否を優先する。どこにも指定がなければ拒否する。
/// </summary>
public static class LoginPolicyEvaluator
{
    public static LoginPolicyDecision Evaluate(LoginPolicyRules rules, int userId,
        IEnumerable<int> departmentIds, IEnumerable<int> groupIds) =>
        Evaluate(rules, userId, departmentIds, groupIds, tenantManager: null);

    /// <summary>本人確認で得たテナント管理者の情報も含めて規則を評価する。</summary>
    public static LoginPolicyDecision Evaluate(LoginPolicyRules rules, int userId,
        IEnumerable<int> departmentIds, IEnumerable<int> groupIds, bool? tenantManager)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(departmentIds);
        ArgumentNullException.ThrowIfNull(groupIds);

        if (TenantManagerDecision(rules, tenantManager) is { } decision)
        {
            return decision;
        }

        if (rules.Users is { } users && users.TryGetValue(userId, out var own) && own != LoginPolicyEffect.Unspecified)
        {
            return Decide(own, LoginPolicyLevel.User, userId, "ユーザー");
        }
        if (Pick(rules.Groups, groupIds) is { } group)
        {
            return Decide(group.Effect, LoginPolicyLevel.Group, group.Id, "グループ");
        }
        if (Pick(rules.Departments, departmentIds) is { } department)
        {
            return Decide(department.Effect, LoginPolicyLevel.Department, department.Id, "組織");
        }
        if (rules.Tenant != LoginPolicyEffect.Unspecified)
        {
            return Decide(rules.Tenant, LoginPolicyLevel.Tenant, null, "テナント");
        }
        return new(false, LoginPolicyLevel.None, null, "どの階層にも指定がないため拒否");
    }

    /// <summary>取得した所属をそのまま評価する。</summary>
    public static LoginPolicyDecision Evaluate(LoginPolicyRules rules, int userId, PleasanterMembership membership) =>
        Evaluate(rules, userId, membership, tenantManager: null);

    /// <summary>取得した所属と本人確認で得たテナント管理者の情報を評価する。</summary>
    public static LoginPolicyDecision Evaluate(LoginPolicyRules rules, int userId, PleasanterMembership membership, bool? tenantManager)
    {
        ArgumentNullException.ThrowIfNull(membership);
        return Evaluate(rules, userId, membership.Departments.Select(d => d.DeptId), membership.Groups.Select(g => g.GroupId), tenantManager);
    }

    internal static LoginPolicyDecision? TenantManagerDecision(LoginPolicyRules rules, bool? tenantManager)
    {
        if (rules.RequireTenantManager && (tenantManager != true || rules.TenantManagerOrLoginPolicy))
        {
            return new(false, LoginPolicyLevel.TenantManagerRequirement, null, "テナント管理者の追加条件を満たさないため拒否");
        }

        return rules.TenantManagerOrLoginPolicy && tenantManager == true
            ? new(true, LoginPolicyLevel.TenantManagerGrant, null, "確認済みのテナント管理者のため許可")
            : null;
    }

    // 指定のある所属のうち、拒否があれば拒否（ID が最小のもの）、なければ許可（同）。
    private static (int Id, LoginPolicyEffect Effect)? Pick(IReadOnlyDictionary<int, LoginPolicyEffect>? table, IEnumerable<int> ids)
    {
        if (table is null)
        {
            return null;
        }
        (int Id, LoginPolicyEffect Effect)? allow = null;
        (int Id, LoginPolicyEffect Effect)? deny = null;
        foreach (var id in ids.Distinct().Order())
        {
            if (!table.TryGetValue(id, out var effect))
            {
                continue;
            }
            if (effect == LoginPolicyEffect.Deny)
            {
                deny ??= (id, effect);
            }
            else if (effect == LoginPolicyEffect.Allow)
            {
                allow ??= (id, effect);
            }
        }
        return deny ?? allow;
    }

    private static LoginPolicyDecision Decide(LoginPolicyEffect effect, LoginPolicyLevel level, int? id, string label)
    {
        var allowed = effect == LoginPolicyEffect.Allow;
        var target = id is { } value ? $"{label} {value}" : label;
        return new(allowed, level, id, $"{target} の指定により{(allowed ? "許可" : "拒否")}");
    }
}
