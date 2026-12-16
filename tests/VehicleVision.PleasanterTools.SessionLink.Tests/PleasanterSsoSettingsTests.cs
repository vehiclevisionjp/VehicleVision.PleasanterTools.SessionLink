namespace VehicleVision.PleasanterTools.SessionLink.Tests;

// 設定の値から PleasanterSsoOptions を読む（#51）。
public sealed class PleasanterSsoSettingsTests
{
    private const string Prefix = "APP_";
    private const string BaseUrlKey = "APP_PLEASANTERSSO_INTERNALBASEURL";

    private static PleasanterSsoOptions Read(params (string Key, string? Value)[] values) =>
        PleasanterSsoOptions.FromValues(values.ToDictionary(pair => pair.Key, pair => pair.Value), Prefix);

    private static PleasanterSsoSettingException ReadError(params (string Key, string? Value)[] values) =>
        Assert.Throws<PleasanterSsoSettingException>(() => Read(values));

    [Fact]
    public void 鍵の名前は接頭辞にPLEASANTERSSOを続ける()
    {
        var keys = new PleasanterSsoOptionKeys("ATOMFEED_");
        Assert.Equal("ATOMFEED_PLEASANTERSSO_INTERNALBASEURL", keys.InternalBaseUrlKey);
        Assert.Equal("ATOMFEED_PLEASANTERSSO_COOKIENAMES", keys.CookieNamesKey);
        Assert.Equal("ATOMFEED_PLEASANTERSSO_TIMEOUTSECONDS", keys.TimeoutSecondsKey);
    }

    [Fact]
    public void URLだけなら既定値で読み_コードで組み立てた既定と同じになる()
    {
        var options = Read((BaseUrlKey, " https://portal.example.com/ "));
        Assert.Equal(new Uri("https://portal.example.com/"), options.BaseUrl);
        Assert.Equal(".AspNetCore.Cookies", options.CookieName);
        Assert.Empty(options.AdditionalCookieNames);
        Assert.Equal(TimeSpan.FromSeconds(10), options.Timeout);
        Assert.Equal(4096, options.MaxCookieValueLength);
        Assert.False(options.StrictVerification);
        Assert.False(options.AllowInternalHttp);
        Assert.False(options.RequireApiKey);
        Assert.Equal(0, options.ApiKeyPolicy.MinimumLength);
    }

    [Fact]
    public void 既定ではPleasanter_SessionGuidを送らない()
    {
        using var sso = new PleasanterSsoClient(Read((BaseUrlKey, "https://portal.example.com/")));
        Assert.Equal(".AspNetCore.Cookies=a; .AspNetCore.CookiesC1=b",
            sso.GetForwardingCookie([".AspNetCore.Cookies=a; Pleasanter_SessionGuid=g; .AspNetCore.CookiesC1=b; .AspNetCore.CookiesX=c"]));
    }

    [Fact]
    public void 全ての項目を読める()
    {
        var options = Read(
            (BaseUrlKey, "http://pleasanter:8080/sub"),
            ("APP_PLEASANTERSSO_ALLOWINTERNALHTTP", "TRUE"),
            ("APP_PLEASANTERSSO_COOKIENAMES", ".Custom.Auth, Extra\n.Custom.Auth"),
            ("APP_PLEASANTERSSO_MAXCOOKIEVALUELENGTH", "8192"),
            ("APP_PLEASANTERSSO_STRICTVERIFICATION", "true"),
            ("APP_PLEASANTERSSO_TIMEOUTSECONDS", "30"),
            ("APP_PLEASANTERSSO_REQUIREAPIKEY", "true"),
            ("APP_PLEASANTERSSO_APIKEYMINIMUMLENGTH", "128"),
            ("APP_PLEASANTERSSO_APIKEYREQUIREPLEASANTERFORMAT", "true"));
        Assert.Equal(new Uri("http://pleasanter:8080/sub/"), options.BaseUrl);
        Assert.True(options.AllowInternalHttp);
        Assert.Equal(".Custom.Auth", options.CookieName);
        Assert.Equal(["Extra"], options.AdditionalCookieNames);
        Assert.Equal(8192, options.MaxCookieValueLength);
        Assert.True(options.StrictVerification);
        Assert.Equal(TimeSpan.FromSeconds(30), options.Timeout);
        Assert.True(options.RequireApiKey);
        Assert.Equal(128, options.ApiKeyPolicy.MinimumLength);
        Assert.True(options.ApiKeyPolicy.RequirePleasanterFormat);
        using var sso = new PleasanterSsoClient(options);
    }

    [Fact]
    public void 関数からも読める()
    {
        var options = PleasanterSsoOptions.FromValues(key => key == BaseUrlKey ? "https://portal.example.com/" : null, Prefix);
        Assert.Equal(new Uri("https://portal.example.com/"), options.BaseUrl);
        // 環境変数の読み取りをそのまま渡せる（未設定なら必須の誤り）。
        var missing = Assert.Throws<PleasanterSsoSettingException>(() =>
            PleasanterSsoOptions.FromValues(Environment.GetEnvironmentVariable, "SESSIONLINK_TEST_UNSET_"));
        Assert.Equal(PleasanterSsoSettingError.Required, missing.Error);
    }

    [Theory]
    [InlineData(null, PleasanterSsoSettingError.Required)]
    [InlineData("  ", PleasanterSsoSettingError.Required)]
    [InlineData("portal.example.com", PleasanterSsoSettingError.UrlInvalid)]
    [InlineData("ftp://portal.example.com/", PleasanterSsoSettingError.UrlInvalid)]
    [InlineData("https://portal.example.com/?a=1", PleasanterSsoSettingError.UrlInvalid)]
    [InlineData("https://portal.example.com/#a", PleasanterSsoSettingError.UrlInvalid)]
    [InlineData("https://user:secret@portal.example.com/", PleasanterSsoSettingError.UrlInvalid)]
    [InlineData("http://pleasanter:8080/", PleasanterSsoSettingError.HttpNotAllowed)]
    public void URLの誤りを拒否し_値は文言に含めない(string? value, PleasanterSsoSettingError error)
    {
        var exception = ReadError((BaseUrlKey, value));
        Assert.Equal(error, exception.Error);
        Assert.Equal(BaseUrlKey, exception.Key);
        Assert.DoesNotContain("secret", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("APP_PLEASANTERSSO_ALLOWINTERNALHTTP", "yes", PleasanterSsoSettingError.BooleanInvalid)]
    [InlineData("APP_PLEASANTERSSO_STRICTVERIFICATION", "1", PleasanterSsoSettingError.BooleanInvalid)]
    [InlineData("APP_PLEASANTERSSO_TIMEOUTSECONDS", "0", PleasanterSsoSettingError.IntegerRangeInvalid)]
    [InlineData("APP_PLEASANTERSSO_TIMEOUTSECONDS", "31", PleasanterSsoSettingError.IntegerRangeInvalid)]
    [InlineData("APP_PLEASANTERSSO_TIMEOUTSECONDS", "5s", PleasanterSsoSettingError.IntegerRangeInvalid)]
    [InlineData("APP_PLEASANTERSSO_MAXCOOKIEVALUELENGTH", "0", PleasanterSsoSettingError.IntegerRangeInvalid)]
    [InlineData("APP_PLEASANTERSSO_MAXCOOKIEVALUELENGTH", "8193", PleasanterSsoSettingError.IntegerRangeInvalid)]
    [InlineData("APP_PLEASANTERSSO_APIKEYMINIMUMLENGTH", "129", PleasanterSsoSettingError.IntegerRangeInvalid)]
    [InlineData("APP_PLEASANTERSSO_COOKIENAMES", "bad name", PleasanterSsoSettingError.CookieNameInvalid)]
    [InlineData("APP_PLEASANTERSSO_COOKIENAMES", "a;b", PleasanterSsoSettingError.CookieNameInvalid)]
    [InlineData("APP_PLEASANTERSSO_COOKIENAMES", ", ,", PleasanterSsoSettingError.CookieNamesEmpty)]
    public void 値の誤りを鍵と種類つきで拒否する(string key, string value, PleasanterSsoSettingError error)
    {
        var exception = ReadError((BaseUrlKey, "https://portal.example.com/"), (key, value));
        Assert.Equal(error, exception.Error);
        Assert.Equal(key, exception.Key);
    }

    [Theory]
    [InlineData("__Host-PortalApp.Session")]
    [InlineData("__host-portalapp")]
    [InlineData("__Host-")]
    public void アプリ自身のCookieと重なる名前を拒否する(string name)
    {
        var values = new Dictionary<string, string?>
        {
            [BaseUrlKey] = "https://portal.example.com/",
            ["APP_PLEASANTERSSO_COOKIENAMES"] = $".AspNetCore.Cookies,{name}"
        };
        var exception = Assert.Throws<PleasanterSsoSettingException>(() =>
            PleasanterSsoOptions.FromValues(values, Prefix, ownCookiePrefix: "__Host-PortalApp"));
        Assert.Equal(PleasanterSsoSettingError.CookieNameOverlapsOwn, exception.Error);
    }

    [Fact]
    public void 前方一致には読み替えない()
    {
        // Core.Web の前方一致の指定（.AspNetCore）をそのまま書いても、名前の完全一致としてだけ扱う。
        using var sso = new PleasanterSsoClient(Read((BaseUrlKey, "https://portal.example.com/"),
            ("APP_PLEASANTERSSO_COOKIENAMES", ".AspNetCore")));
        Assert.Null(sso.GetForwardingCookie([".AspNetCore.Cookies=a"]));
    }
}
