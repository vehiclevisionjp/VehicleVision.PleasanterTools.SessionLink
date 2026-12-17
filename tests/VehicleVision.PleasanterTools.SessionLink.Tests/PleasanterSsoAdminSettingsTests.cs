namespace VehicleVision.PleasanterTools.SessionLink.Tests;

// 管理画面の項目を設定の値から読む（#77）。Core.Web の PleasanterSsoOptions（管理画面の項目）と同じ名前・既定・検証。
public sealed class PleasanterSsoAdminSettingsTests
{
    private const string Prefix = "APP_";
    private static readonly string[] Roles = ["Editor", "Administrator", "Manager"];

    private static PleasanterSsoAdminSettings Read(Dictionary<string, string?> values) =>
        PleasanterSsoAdminSettings.FromValues(values, Prefix, Roles, "Editor");

    private static Dictionary<string, string?> Enabled() => new()
    {
        ["APP_PLEASANTERSSO_ENABLED"] = "true",
        ["APP_PLEASANTERSSO_INTERNALBASEURL"] = "http://pleasanter:8080",
        ["APP_PLEASANTERSSO_LOGINURL"] = "/users/login"
    };

    [Fact]
    public void 鍵の名前はCore_Webの_PleasanterSsoSettingKeys_と同じ()
    {
        var keys = new PleasanterSsoOptionKeys("ATOMFEED_");
        Assert.Equal("ATOMFEED_PLEASANTERSSO_ENABLED", keys.EnabledKey);
        Assert.Equal("ATOMFEED_PLEASANTERSSO_LOGINURL", keys.LoginUrlKey);
        Assert.Equal("ATOMFEED_PLEASANTERSSO_LOGOUTURL", keys.LogoutUrlKey);
        Assert.Equal("ATOMFEED_PLEASANTERSSO_BUTTONLABEL", keys.ButtonLabelKey);
        Assert.Equal("ATOMFEED_PLEASANTERSSO_REVALIDATEMINUTES", keys.RevalidateMinutesKey);
        Assert.Equal("ATOMFEED_PLEASANTERSSO_UNKNOWNUSER", keys.UnknownUserKey);
        Assert.Equal("ATOMFEED_PLEASANTERSSO_REGISTERROLE", keys.RegisterRoleKey);
        Assert.Equal("ATOMFEED_PLEASANTERSSO_ALLOWEDDEPTIDS", keys.AllowedDeptIdsKey);
        Assert.Equal("ATOMFEED_PLEASANTERSSO_ALLOWEDGROUPIDS", keys.AllowedGroupIdsKey);
        Assert.Equal("ATOMFEED_PLEASANTERSSO_INTERNALBASEURL", keys.InternalBaseUrlKey);
    }

    [Fact]
    public void 列挙の値はCore_Webと同じ()
    {
        Assert.Equal(0, (int)PleasanterSsoUnknownUserPolicy.Reject);
        Assert.Equal(1, (int)PleasanterSsoUnknownUserPolicy.Register);
    }

    [Fact]
    public void 未設定は無効と既定値()
    {
        var settings = Read([]);
        Assert.False(settings.Enabled);
        Assert.Equal(string.Empty, settings.LoginUrl);
        Assert.Equal(string.Empty, settings.LogoutUrl);
        Assert.Equal(string.Empty, settings.ButtonLabel);
        Assert.Equal(PleasanterSsoUnknownUserPolicy.Reject, settings.UnknownUser);
        Assert.Equal("Editor", settings.RegisterRole);
        Assert.Equal(TimeSpan.FromMinutes(5), settings.RevalidateInterval);
        Assert.Empty(settings.AllowedDeptIds);
        Assert.Empty(settings.AllowedGroupIds);
        Assert.False(settings.HasMembershipRestriction);
        Assert.True(settings.ToLoginAccessRules().IsEmpty);
    }

    [Fact]
    public void 空白だけの値は既定値_関数からも辞書からも同じ()
    {
        var values = new Dictionary<string, string?> { ["APP_PLEASANTERSSO_REVALIDATEMINUTES"] = "  ", ["APP_PLEASANTERSSO_UNKNOWNUSER"] = " " };
        Assert.Equal(Read(values), PleasanterSsoAdminSettings.FromValues(values.GetValueOrDefault, Prefix, Roles, "Editor"));
        Assert.Equal(TimeSpan.FromMinutes(5), Read(values).RevalidateInterval);
    }

    [Fact]
    public void 全ての項目を読める()
    {
        var values = Enabled();
        values["APP_PLEASANTERSSO_LOGOUTURL"] = "https://www.example.jp/users/logout";
        values["APP_PLEASANTERSSO_BUTTONLABEL"] = " Pleasanter でログイン ";
        values["APP_PLEASANTERSSO_REVALIDATEMINUTES"] = "60";
        values["APP_PLEASANTERSSO_UNKNOWNUSER"] = "register";
        values["APP_PLEASANTERSSO_REGISTERROLE"] = "manager";
        values["APP_PLEASANTERSSO_ALLOWEDDEPTIDS"] = "3, 1\n3";
        values["APP_PLEASANTERSSO_ALLOWEDGROUPIDS"] = "7";
        var settings = Read(values);
        Assert.True(settings.Enabled);
        Assert.Equal("/users/login", settings.LoginUrl);
        Assert.Equal("https://www.example.jp/users/logout", settings.LogoutUrl);
        Assert.Equal("Pleasanter でログイン", settings.ButtonLabel);
        Assert.Equal(TimeSpan.FromMinutes(60), settings.RevalidateInterval);
        Assert.Equal(PleasanterSsoUnknownUserPolicy.Register, settings.UnknownUser);
        Assert.Equal("Manager", settings.RegisterRole);
        Assert.Equal([3, 1], settings.AllowedDeptIds.ToArray());
        Assert.Equal([7], settings.AllowedGroupIds.ToArray());
        Assert.True(settings.HasMembershipRestriction);
    }

    [Fact]
    public void 組織だけでもグループだけでも所属の制限になる()
    {
        Assert.True(Read(new() { ["APP_PLEASANTERSSO_ALLOWEDDEPTIDS"] = "1" }).HasMembershipRestriction);
        Assert.True(Read(new() { ["APP_PLEASANTERSSO_ALLOWEDGROUPIDS"] = "1" }).HasMembershipRestriction);
    }

    [Fact]
    public void 許可する組織とグループを許可の一覧へ写せる()
    {
        var values = Enabled();
        values["APP_PLEASANTERSSO_ALLOWEDDEPTIDS"] = "2,5";
        values["APP_PLEASANTERSSO_ALLOWEDGROUPIDS"] = "9";
        var rules = Read(values).ToLoginAccessRules();
        Assert.Equal([2L, 5L], rules.Allow.Depts);
        Assert.Equal([9L], rules.Allow.Groups);
        Assert.True(rules.Deny.IsEmpty);
        Assert.True(rules.NeedsGroups);
        Assert.True(LoginAccessEvaluator.Evaluate(rules, 1, 10, 5, []).Allowed);
        Assert.True(LoginAccessEvaluator.Evaluate(rules, 1, 10, 0, [9]).Allowed);
        Assert.False(LoginAccessEvaluator.Evaluate(rules, 1, 10, 4, [8]).Allowed);
    }

    [Fact]
    public void 組織だけならグループの所属は要らない()
    {
        var rules = Read(new() { ["APP_PLEASANTERSSO_ALLOWEDDEPTIDS"] = "2" }).ToLoginAccessRules();
        Assert.False(rules.NeedsGroups);
    }

    [Fact]
    public void 既定のインスタンスでも許可の一覧に写せる()
    {
        Assert.True(new PleasanterSsoAdminSettings().ToLoginAccessRules().IsEmpty);
        Assert.False(new PleasanterSsoAdminSettings().HasMembershipRestriction);
    }

    [Theory]
    [InlineData("INTERNALBASEURL")]
    [InlineData("LOGINURL")]
    public void 有効なのに必須の値が無ければ拒否(string suffix)
    {
        var key = "APP_PLEASANTERSSO_" + suffix;
        var values = Enabled();
        values[key] = "  ";
        var exception = Assert.Throws<PleasanterSsoSettingException>(() => Read(values));
        Assert.Equal(PleasanterSsoSettingError.RequiredWhenEnabled, exception.Error);
        Assert.Equal(key, exception.Key);
    }

    [Fact]
    public void 無効なら内部URLとログインURLが無くてもよい()
    {
        Assert.False(Read(new() { ["APP_PLEASANTERSSO_ENABLED"] = "false" }).Enabled);
    }

    [Theory]
    [InlineData("LOGINURL", "javascript:alert(1)", PleasanterSsoSettingError.BrowserUrlInvalid)]
    [InlineData("LOGINURL", "ftp://pleasanter/login", PleasanterSsoSettingError.BrowserUrlInvalid)]
    [InlineData("LOGINURL", "users/login", PleasanterSsoSettingError.BrowserUrlInvalid)]
    [InlineData("LOGINURL", "//evil.example.com/users/login", PleasanterSsoSettingError.BrowserUrlInvalid)]
    [InlineData("LOGINURL", "/\\evil.example.com", PleasanterSsoSettingError.BrowserUrlInvalid)]
    [InlineData("LOGINURL", "/login\nbad", PleasanterSsoSettingError.BrowserUrlInvalid)]
    [InlineData("LOGOUTURL", "javascript:alert(1)", PleasanterSsoSettingError.BrowserUrlInvalid)]
    [InlineData("ENABLED", "yes", PleasanterSsoSettingError.BooleanInvalid)]
    [InlineData("UNKNOWNUSER", "Allow", PleasanterSsoSettingError.UnknownValue)]
    [InlineData("UNKNOWNUSER", "1", PleasanterSsoSettingError.UnknownValue)]
    [InlineData("UNKNOWNUSER", "-1", PleasanterSsoSettingError.UnknownValue)]
    [InlineData("UNKNOWNUSER", "Reject,Register", PleasanterSsoSettingError.UnknownValue)]
    [InlineData("REGISTERROLE", "Root", PleasanterSsoSettingError.UnknownValue)]
    [InlineData("REGISTERROLE", "1", PleasanterSsoSettingError.UnknownValue)]
    [InlineData("REGISTERROLE", "Editor, Administrator", PleasanterSsoSettingError.UnknownValue)]
    [InlineData("REVALIDATEMINUTES", "0", PleasanterSsoSettingError.IntegerRangeInvalid)]
    [InlineData("REVALIDATEMINUTES", "61", PleasanterSsoSettingError.IntegerRangeInvalid)]
    [InlineData("REVALIDATEMINUTES", "five", PleasanterSsoSettingError.IntegerRangeInvalid)]
    [InlineData("ALLOWEDDEPTIDS", "0", PleasanterSsoSettingError.IdListInvalid)]
    [InlineData("ALLOWEDDEPTIDS", "-1", PleasanterSsoSettingError.IdListInvalid)]
    [InlineData("ALLOWEDDEPTIDS", "1,a", PleasanterSsoSettingError.IdListInvalid)]
    [InlineData("ALLOWEDDEPTIDS", "99999999999", PleasanterSsoSettingError.IdListInvalid)]
    [InlineData("ALLOWEDGROUPIDS", "+1", PleasanterSsoSettingError.IdListInvalid)]
    [InlineData("ALLOWEDGROUPIDS", ",", PleasanterSsoSettingError.IdListInvalid)]
    public void 誤記は有効でも無効でも拒否し_値を文言に含めない(string suffix, string value, PleasanterSsoSettingError error)
    {
        var key = "APP_PLEASANTERSSO_" + suffix;
        foreach (var values in new[] { Enabled(), [] })
        {
            values[key] = value;
            var exception = Assert.Throws<PleasanterSsoSettingException>(() => Read(values));
            Assert.Equal(error, exception.Error);
            Assert.Equal(key, exception.Key);
            Assert.Contains(key, exception.Message, StringComparison.Ordinal);
            if (value.Length > 2)
            {
                Assert.DoesNotContain(value, exception.Message, StringComparison.Ordinal);
            }
        }
    }

    [Theory]
    [InlineData("https://www.example.jp/users/login")]
    [InlineData("http://localhost:8080/users/login")]
    [InlineData("/users/login?ReturnUrl=%2F")]
    public void ログインURLは同じホストのパスか絶対URL(string loginUrl)
    {
        var values = Enabled();
        values["APP_PLEASANTERSSO_LOGINURL"] = loginUrl;
        Assert.Equal(loginUrl, Read(values).LoginUrl);
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("60", 60)]
    public void 再検証の間隔は1から60分(string value, int minutes) =>
        Assert.Equal(TimeSpan.FromMinutes(minutes), Read(new() { ["APP_PLEASANTERSSO_REVALIDATEMINUTES"] = value }).RevalidateInterval);

    [Fact]
    public void IDの一覧は64件までと1024文字まで()
    {
        const string key = "APP_PLEASANTERSSO_ALLOWEDDEPTIDS";
        Assert.Equal(64, Read(new() { [key] = string.Join(',', Enumerable.Range(1, 64)) }).AllowedDeptIds.Length);
        var tooMany = Assert.Throws<PleasanterSsoSettingException>(() =>
            Read(new() { [key] = string.Join(',', Enumerable.Range(1, 65)) }));
        Assert.Equal(PleasanterSsoSettingError.IdListTooLong, tooMany.Error);
        Assert.Equal(key, tooMany.Key);

        var padded = "1" + new string(' ', 1024) + ",2";
        var tooLong = Assert.Throws<PleasanterSsoSettingException>(() => Read(new() { [key] = padded }));
        Assert.Equal(PleasanterSsoSettingError.IdListTooLong, tooLong.Error);
        Assert.Single(Read(new() { [key] = new string('1', 9) }).AllowedDeptIds);
    }

    [Fact]
    public void 重複したIDは1つにする() =>
        Assert.Equal([2, 1], Read(new() { ["APP_PLEASANTERSSO_ALLOWEDGROUPIDS"] = "2,1,2,1" }).AllowedGroupIds.ToArray());

    [Fact]
    public void 役割の一覧が不正なら引数の誤り()
    {
        var empty = new Dictionary<string, string?>();
        Assert.Throws<ArgumentException>(() => PleasanterSsoAdminSettings.FromValues(empty, Prefix, [], "Editor"));
        Assert.Throws<ArgumentException>(() => PleasanterSsoAdminSettings.FromValues(empty, Prefix, ["Editor", " "], "Editor"));
        Assert.Throws<ArgumentException>(() => PleasanterSsoAdminSettings.FromValues(empty, Prefix, Roles, "Root"));
        Assert.Throws<ArgumentException>(() => PleasanterSsoAdminSettings.FromValues(empty, Prefix, Roles, " "));
        Assert.Throws<ArgumentNullException>(() => PleasanterSsoAdminSettings.FromValues(empty, Prefix, null!, "Editor"));
        Assert.Throws<ArgumentNullException>(() => PleasanterSsoAdminSettings.FromValues((Func<string, string?>)null!, Prefix, Roles, "Editor"));
        Assert.Throws<ArgumentNullException>(() => PleasanterSsoAdminSettings.FromValues((IReadOnlyDictionary<string, string?>)null!, Prefix, Roles, "Editor"));
    }

    [Fact]
    public void 本人確認の設定と同じ値の集まりから両方を読める()
    {
        var values = Enabled();
        values["APP_PLEASANTERSSO_INTERNALBASEURL"] = "https://pleasanter.example.com/";
        var admin = Read(values);
        var options = PleasanterSsoOptions.FromValues(values, Prefix);
        Assert.True(admin.Enabled);
        Assert.Equal(new Uri("https://pleasanter.example.com/"), options.BaseUrl);
    }
}
