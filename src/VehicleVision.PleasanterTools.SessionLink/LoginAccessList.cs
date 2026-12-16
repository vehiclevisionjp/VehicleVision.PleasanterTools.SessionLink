namespace VehicleVision.PleasanterTools.SessionLink;

/// <summary>許可または拒否の対象（テナント・部署・グループ・利用者の ID の一覧）。</summary>
public sealed record LoginAccessRule
{
    public IReadOnlyList<long> Tenants { get; init; } = [];
    public IReadOnlyList<long> Depts { get; init; } = [];
    public IReadOnlyList<long> Groups { get; init; } = [];
    public IReadOnlyList<long> Users { get; init; } = [];

    /// <summary>1 つも指定がない。</summary>
    public bool IsEmpty => Tenants.Count == 0 && Depts.Count == 0 && Groups.Count == 0 && Users.Count == 0;

    /// <summary>グループの指定がある（判定にグループの所属が要る）。</summary>
    public bool UsesGroups => Groups.Count > 0;
}

/// <summary>許可の一覧と拒否の一覧。<see cref="LoginPolicyRules"/>（階層の木）とは評価の仕方が違う。</summary>
public sealed record LoginAccessRules
{
    public LoginAccessRule Allow { get; init; } = new();
    public LoginAccessRule Deny { get; init; } = new();

    /// <summary>許可・拒否のどちらにも指定がない（評価せず通す）。</summary>
    public bool IsEmpty => Allow.IsEmpty && Deny.IsEmpty;

    /// <summary>判定にグループの所属が要るか。要らなければ、グループの所属の取得を省ける。</summary>
    public bool NeedsGroups => Allow.UsesGroups || Deny.UsesGroups;
}

/// <summary>許可・拒否の一覧による判定の結果。<see cref="Reason"/> は監査用の固定の理由（利用者には見せない）。</summary>
public sealed record LoginAccessDecision(bool Allowed, string? Reason)
{
    public static LoginAccessDecision Allow { get; } = new(true, null);
}

/// <summary>
/// <see cref="PleasanterSsoClient.EvaluateLoginAccessAsync"/> の結果。<see cref="Membership"/> は所属の取得の結果（取得しなかったときは <c>null</c>）。
/// </summary>
public sealed record LoginAccessOutcome(LoginAccessDecision Decision, MembershipCheck? Membership = null)
{
    /// <summary>所属を取れなかった・本人確認が済んでいないため拒否したときの理由（監査用）。</summary>
    public const string MembershipUnavailableReason = "access_membership_unavailable";

    public bool Allowed => Decision.Allowed;
}

/// <summary>
/// 許可の一覧と拒否の一覧で、ログインを許すかを判定する（通信も保存もしない純粋な評価器）。
/// 意味：規則が全て空なら通す／<b>拒否のどれかに当てはまれば拒否（拒否が許可に勝つ）</b>／
/// 許可に 1 つでも指定があれば、どれかに当てはまる人だけ通す（当てはまらなければ拒否）／許可が空なら拒否以外は通す。
/// 部署は完全一致（階層なし）。階層で上書きする評価は <see cref="LoginPolicyEvaluator"/>。
/// </summary>
public static class LoginAccessEvaluator
{
    public const string DeniedReason = "access_denied_by_rule";
    public const string NotAllowedReason = "access_not_in_allow_list";

    /// <param name="deptId">利用者の部署。無いときは 0（部署の規則に当てはまらない）。</param>
    /// <param name="groupIds">利用者が所属するグループ（呼び出し側が決める。部署が直接のメンバーのグループを含めるかも呼び出し側の方針）。</param>
    public static LoginAccessDecision Evaluate(LoginAccessRules rules, long tenantId, long userId, long deptId,
        IReadOnlyCollection<long> groupIds)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(groupIds);
        if (rules.IsEmpty)
        {
            return LoginAccessDecision.Allow;
        }

        if (Matches(rules.Deny, tenantId, userId, deptId, groupIds))
        {
            return new(false, DeniedReason);
        }

        if (!rules.Allow.IsEmpty && !Matches(rules.Allow, tenantId, userId, deptId, groupIds))
        {
            return new(false, NotAllowedReason);
        }

        return LoginAccessDecision.Allow;
    }

    /// <summary>取得した所属（<see cref="PleasanterMembership"/>）で評価する。</summary>
    public static LoginAccessDecision Evaluate(LoginAccessRules rules, long tenantId, long userId, PleasanterMembership membership)
    {
        ArgumentNullException.ThrowIfNull(membership);
        var dept = membership.Departments.Count > 0 ? membership.Departments[0].DeptId : 0;
        return Evaluate(rules, tenantId, userId, dept, [.. membership.Groups.Select(g => (long)g.GroupId)]);
    }

    private static bool Matches(LoginAccessRule rule, long tenantId, long userId, long deptId, IReadOnlyCollection<long> groupIds) =>
        rule.Tenants.Contains(tenantId)
        || rule.Users.Contains(userId)
        || (deptId != 0 && rule.Depts.Contains(deptId))
        || (rule.Groups.Count > 0 && groupIds.Any(rule.Groups.Contains));
}
