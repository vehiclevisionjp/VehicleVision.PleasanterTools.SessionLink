namespace VehicleVision.PleasanterTools.SessionLink.Tests;

public sealed class LoginAccessListTests
{
    private static LoginAccessDecision Run(LoginAccessRules rules, long tenant = 1, long user = 42, long dept = 0, params long[] groups) =>
        LoginAccessEvaluator.Evaluate(rules, tenant, user, dept, groups);

    [Fact]
    public void 規則が全て空なら通す()
    {
        var d = Run(new());
        Assert.True(d.Allowed);
        Assert.Null(d.Reason);
        Assert.True(new LoginAccessRules().IsEmpty);
    }

    [Fact]
    public void 許可が空なら_拒否以外は通す()
    {
        var rules = new LoginAccessRules { Deny = new() { Users = [7] } };
        Assert.True(Run(rules, user: 42).Allowed);
        var denied = Run(rules, user: 7);
        Assert.False(denied.Allowed);
        Assert.Equal(LoginAccessEvaluator.DeniedReason, denied.Reason);
    }

    [Fact]
    public void 許可に指定があれば_当てはまる人だけ通す()
    {
        var rules = new LoginAccessRules { Allow = new() { Users = [42] } };
        Assert.True(Run(rules, user: 42).Allowed);
        var other = Run(rules, user: 43);
        Assert.False(other.Allowed);
        Assert.Equal(LoginAccessEvaluator.NotAllowedReason, other.Reason);
    }

    [Fact]
    public void 拒否が許可に勝つ()
    {
        var rules = new LoginAccessRules { Allow = new() { Tenants = [1] }, Deny = new() { Users = [42] } };
        var d = Run(rules, tenant: 1, user: 42);
        Assert.False(d.Allowed);
        Assert.Equal(LoginAccessEvaluator.DeniedReason, d.Reason);
        Assert.True(Run(rules, tenant: 1, user: 43).Allowed);
    }

    [Fact]
    public void 許可はテナント_部署_グループ_ユーザーのどれかに当てはまればよい()
    {
        Assert.True(Run(new() { Allow = new() { Tenants = [1] } }).Allowed);
        Assert.True(Run(new() { Allow = new() { Depts = [5] } }, dept: 5).Allowed);
        Assert.True(Run(new() { Allow = new() { Groups = [9] } }, groups: [3, 9]).Allowed);
        Assert.False(Run(new() { Allow = new() { Groups = [9] } }, groups: [3]).Allowed);
        Assert.False(Run(new() { Allow = new() { Tenants = [2], Users = [1] } }).Allowed);
    }

    [Fact]
    public void 部署は完全一致で_部署が無い利用者は部署の規則に当てはまらない()
    {
        var allow = new LoginAccessRules { Allow = new() { Depts = [5] } };
        Assert.False(Run(allow, dept: 50).Allowed);
        Assert.False(Run(allow, dept: 0).Allowed);
        // 部署の拒否も、部署が無ければ当てはまらない
        Assert.True(Run(new() { Deny = new() { Depts = [5] } }, dept: 0).Allowed);
        Assert.False(Run(new() { Deny = new() { Depts = [5] } }, dept: 5).Allowed);
    }

    [Fact]
    public void グループの指定があるときだけ所属の取得が要る()
    {
        Assert.False(new LoginAccessRules { Allow = new() { Users = [1] } }.NeedsGroups);
        Assert.True(new LoginAccessRules { Allow = new() { Groups = [1] } }.NeedsGroups);
        Assert.True(new LoginAccessRules { Deny = new() { Groups = [1] } }.NeedsGroups);
    }

    [Fact]
    public void 取得した所属でも評価できる()
    {
        var membership = new PleasanterMembership([new(5, "D", "部署")], [new(9, "G")]);
        Assert.True(LoginAccessEvaluator.Evaluate(new() { Allow = new() { Groups = [9] } }, 1, 42, membership).Allowed);
        Assert.False(LoginAccessEvaluator.Evaluate(new() { Deny = new() { Depts = [5] } }, 1, 42, membership).Allowed);
        Assert.True(LoginAccessEvaluator.Evaluate(new() { Allow = new() { Users = [42] } }, 1, 42, new PleasanterMembership([], [])).Allowed);
    }
}
