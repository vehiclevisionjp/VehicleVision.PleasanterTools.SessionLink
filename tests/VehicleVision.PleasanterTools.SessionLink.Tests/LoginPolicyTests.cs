namespace VehicleVision.PleasanterTools.SessionLink.Tests;

public sealed class LoginPolicyTests
{
    private const LoginPolicyEffect Allow = LoginPolicyEffect.Allow;
    private const LoginPolicyEffect Deny = LoginPolicyEffect.Deny;

    private static LoginPolicyRules Rules(LoginPolicyEffect tenant = default, Dictionary<int, LoginPolicyEffect>? departments = null,
        Dictionary<int, LoginPolicyEffect>? groups = null, Dictionary<int, LoginPolicyEffect>? users = null) =>
        new() { Tenant = tenant, Departments = departments ?? [], Groups = groups ?? [], Users = users ?? [] };

    [Fact]
    public void どこにも指定がなければ拒否する()
    {
        var result = LoginPolicyEvaluator.Evaluate(Rules(), 1, [2], [3]);
        Assert.Equal(new LoginPolicyDecision(false, LoginPolicyLevel.None, null, result.Reason), result);
        Assert.NotEmpty(result.Reason);
    }

    [Theory]
    [InlineData(LoginPolicyEffect.Allow, true)]
    [InlineData(LoginPolicyEffect.Deny, false)]
    public void テナントの指定は下位へ継承される(LoginPolicyEffect tenant, bool allowed)
    {
        var result = LoginPolicyEvaluator.Evaluate(Rules(tenant), 1, [2], [3]);
        Assert.Equal((allowed, LoginPolicyLevel.Tenant, (int?)null), (result.Allowed, result.Level, result.TargetId));
    }

    [Fact]
    public void 組織はテナントを上書きしグループは組織を上書きしユーザーはグループを上書きする()
    {
        Assert.Equal((false, LoginPolicyLevel.Department, 2),
            Of(LoginPolicyEvaluator.Evaluate(Rules(Allow, departments: new() { [2] = Deny }), 1, [2], [])));
        Assert.Equal((true, LoginPolicyLevel.Group, 3),
            Of(LoginPolicyEvaluator.Evaluate(Rules(Deny, new() { [2] = Deny }, new() { [3] = Allow }), 1, [2], [3])));
        Assert.Equal((false, LoginPolicyLevel.User, 1),
            Of(LoginPolicyEvaluator.Evaluate(Rules(Allow, groups: new() { [3] = Allow }, users: new() { [1] = Deny }), 1, [], [3])));
    }

    [Fact]
    public void 未指定のノードは上位を引き継ぐ()
    {
        var rules = Rules(Allow, new() { [2] = LoginPolicyEffect.Unspecified }, new() { [3] = LoginPolicyEffect.Unspecified },
            new() { [1] = LoginPolicyEffect.Unspecified });
        Assert.Equal((true, LoginPolicyLevel.Tenant, (int?)null), Of(LoginPolicyEvaluator.Evaluate(rules, 1, [2], [3])));
    }

    [Fact]
    public void 同じ階層の複数の所属では拒否を優先する()
    {
        var groups = new Dictionary<int, LoginPolicyEffect> { [3] = Allow, [4] = Deny, [5] = Allow };
        Assert.Equal((false, LoginPolicyLevel.Group, 4), Of(LoginPolicyEvaluator.Evaluate(Rules(groups: groups), 1, [], [5, 3, 4])));
        var departments = new Dictionary<int, LoginPolicyEffect> { [7] = Allow, [8] = Deny };
        Assert.Equal((false, LoginPolicyLevel.Department, 8), Of(LoginPolicyEvaluator.Evaluate(Rules(departments: departments), 1, [7, 8], [])));
    }

    [Fact]
    public void 許可だけの複数の所属ではIDが最小のものを理由にする()
    {
        var groups = new Dictionary<int, LoginPolicyEffect> { [3] = Allow, [5] = Allow };
        Assert.Equal((true, LoginPolicyLevel.Group, 3), Of(LoginPolicyEvaluator.Evaluate(Rules(groups: groups), 1, [], [5, 3, 3])));
    }

    [Fact]
    public void 所属しない対象の規則は効かない()
    {
        var rules = Rules(Allow, new() { [2] = Deny }, new() { [3] = Deny }, new() { [9] = Deny });
        Assert.Equal((true, LoginPolicyLevel.Tenant, (int?)null), Of(LoginPolicyEvaluator.Evaluate(rules, 1, [20], [30])));
    }

    [Fact]
    public void 取得した所属をそのまま評価できる()
    {
        var membership = new PleasanterMembership([new(2, "d", "部")], [new(3, "g")]);
        var rules = Rules(Allow, groups: new() { [3] = Deny });
        var result = LoginPolicyEvaluator.Evaluate(rules, 1, membership);
        Assert.Equal((false, LoginPolicyLevel.Group, 3), Of(result));
        Assert.Contains("グループ 3", result.Reason);
    }

    private static (bool, LoginPolicyLevel, int?) Of(LoginPolicyDecision d) => (d.Allowed, d.Level, d.TargetId);

    [Theory]
    [InlineData(null, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void 追加条件は確認済みテナント管理者とツリーの許可を求める(bool? tenantManager, bool allowed)
    {
        var rules = Rules(Allow, users: new() { [9] = Deny }) with { RequireTenantManager = true };
        Assert.Equal(allowed, LoginPolicyEvaluator.Evaluate(rules, 1, [], [], tenantManager).Allowed);
        Assert.False(LoginPolicyEvaluator.Evaluate(rules, 9, [], [], tenantManager).Allowed);
        Assert.Equal(LoginPolicyLevel.TenantManagerRequirement, LoginPolicyEvaluator.Evaluate(rules, 1, [], []).Level);
    }

    [Fact]
    public void JSON設定に権限ツリーと追加条件を指定できる()
    {
        Assert.Null(LoginPolicyRules.FromJson(null));
        var rules = LoginPolicyRules.FromJson("""{"tenant":"Allow","groups":{"9":"Deny"},"requireTenantManager":true}""");
        Assert.NotNull(rules);
        Assert.True(rules.RequireTenantManager);
        Assert.Equal(Allow, rules.Tenant);
        Assert.Equal(Deny, rules.Groups[9]);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{"tenant":1}""")]
    [InlineData("""{"tenant":"Allow","requireTenantManger":true}""")]
    [InlineData("""{"groups":{"0":"Allow"}}""")]
    [InlineData("""{"users":null}""")]
    [InlineData("""{"tenant":"Allow","tenant":"Deny"}""")]
    public void 不正なJSON設定を拒否する(string json) =>
        Assert.Throws<InvalidOperationException>(() => LoginPolicyRules.FromJson(json));
}
