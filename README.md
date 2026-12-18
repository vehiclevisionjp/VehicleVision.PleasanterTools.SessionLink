# VehicleVision.PleasanterTools.SessionLink

**プリザンターのログインを、別のアプリでも。**

[利用マニュアル](https://github.com/vehiclevisionjp/VehicleVision.PleasanterTools.SessionLink/blob/develop/_documents/利用マニュアル.md) · [NuGet](https://www.nuget.org/packages/VehicleVision.PleasanterTools.SessionLink)

同じホストに配置した .NET アプリから、Pleasanter にログイン済みの利用者を認証 Cookie で確認できます。

## Cookie で本人確認する条件

- アプリの URL に、有効な Pleasanter の認証 Cookie が届く構成が必要です。同じ HTTPS ホストに配置し、Cookie の `Path` にアプリのパスを含める構成が一例です。
- `VerifyAsync` は本人の Cookie で `POST /api/users/get` を `UserId: Own` に絞って呼び、本人情報を読み取ります。本人の API キーは不要です。
- Pleasanter で本人の API 呼び出しが許可されている必要があります。すでに API を使える利用者に個別の「API の利用を許可」を追加する必要はありません。
  Pleasanter が `403` で拒否した場合は `SessionCheck.ApiUnavailable` になります。API キーによる代わりの本人確認は行いません。

`VerifyAsync` に受信した Cookie ヘッダーを渡します。信頼済みプロキシで確認した IP があれば併せて渡せます。
管理画面の設定（ログイン・ログアウトの URL、ボタンの文言、再検証の間隔、未登録の利用者の扱い、許可する組織・グループ）は、
`PleasanterSsoAdminSettings.FromValues` で読み込めます。

## API キーが必要になるケース

- **Cookie が使えない API 処理**。利用者のリクエストから独立したバックグラウンド処理や定期実行で Pleasanter API を呼ぶ場合は、その処理で使うアカウントの API キーと、操作に必要な権限を用意します。
- **アプリが API キーの保有を利用条件にする場合**。`PleasanterSsoOptions.RequireApiKey` の既定は `false` です。
  有効にする場合は、本人確認とは別に、対象機能を許可する前にアプリが `EnsureApiKeyAsync` の結果を確認します。

`EnsureApiKeyAsync` は、キーがない利用者に `ConfirmationRequired` を返します。
呼び出し側は確認画面を表示し、CSRF を検証した POST で確認時の利用者 ID を渡します。
既存キーが基準を満たせば `Ready` を返します。

`PleasanterApiKeyStatusStore` に SQL Server、PostgreSQL、MySQL 用の `DbConnection` を生成する関数を渡します。
DB では `Users` のテナント、本人、無効・ロックアウト、キーの状態を照合します。
発行は本人の Cookie で Pleasanter に依頼します。

アプリ内では `PleasanterSsoClient` を共有してください。発行処理は同じクライアント内で直列化します。
アプリを複数のインスタンスで動かす場合は、呼び出し側でも同一利用者の発行処理を直列化してください。

## アプリへの自動ログイン

Pleasanter の認証 Cookie がアプリの URL に届く構成で、`PleasanterSessionHandoff` をアプリの入口から呼び出します。
たとえば Pleasanter とアプリを同じ HTTPS ホストで公開し、Cookie の `Path` にアプリのパスが含まれる場合です。
アプリにログイン済みか、自動ログインを抑止している場合は、Pleasanter への問い合わせを省きます。

ASP.NET Core で `AppCookie` スキームを登録済みの場合、入口のハンドラーには次のように組み込めます。

```csharp
var existing = await context.AuthenticateAsync("AppCookie");
var result = await handoff.TrySignInAsync(
    context.Request.Headers.Cookie.OfType<string>(),
    appIsAuthenticated: existing.Succeeded,
    suppressAutomaticSignIn: context.Request.Cookies.ContainsKey("__Host-MyApp.NoAutoSignIn"),
    authorizeAsync: ResolveAllowedPrincipalAsync,
    signInAsync: (principal, _) => context.SignInAsync("AppCookie", principal),
    cancellationToken: context.RequestAborted);
```

`ResolveAllowedPrincipalAsync` は確認済みの `SessionResult` を受け取り、テナントとユーザー ID をアプリ側の利用者に照合します。
許可された場合は認証済みの `ClaimsPrincipal` を組み立て、未登録・無効・権限外の場合は `null` を返します。
`SignedIn` が返ったらアプリ内の固定パスへリダイレクトし、次のリクエストからアプリの Cookie で認証します。
`PleasanterSignInRequired` が返ったら、利用者を Pleasanter のログインへ案内できます。

明示ログアウトは CSRF を検証した POST で行います。`AppCookie` からサインアウトし、
例の抑止 Cookie を `Secure`、`HttpOnly`、`SameSite=Lax`、`Path=/`、`Domain` 指定なしでセットします。
利用者がアプリで「Pleasanter でログイン」を再度選んだときに抑止 Cookie を削除します。
入口の応答は `Cache-Control: no-store` を指定し、Front Door などでキャッシュを無効にしてください。
アプリと Pleasanter のログイン Cookie は別の名前を使います。
アプリに Pleasanter の Cookie が届かないホスト間の遷移には、OAuth/OIDC などの認証連携が必要です。
[ASP.NET Core の Cookie 認証][aspnet-cookie]（参照日 2026-12-03）。

## ログイン規則で、ログインできる人を絞る

テナント・組織・グループ・ユーザーの規則（許可／拒否）で、ログインを許す人を決められます。規則の保存はアプリの仕事で、毎回渡します。
いちばん簡単なのは、`TrySignInAsync` に規則を返す関数 `policyAsync` を渡す方法です。
本人確認の後、`authorizeAsync` の前に、所属の取得と評価を行い、拒否なら `AccessDenied` で終わります。所属を取れない場合も拒否です。
渡さない従来の呼び出しは変わりません。

```csharp
var result = await handoff.TrySignInAsync(cookies, appIsAuthenticated, suppress,
    authorizeAsync: ResolveAllowedPrincipalAsync,
    signInAsync: (principal, _) => context.SignInAsync("AppCookie", principal),
    policyAsync: (session, token) => LoadRulesAsync(session.TenantId, token));
```

ログインの流れの外で判定したい場合は `PleasanterSsoClient.EvaluateLoginPolicyAsync`（まとめた口）、
自分で組み立てる場合は `GetMembershipAsync` と `LoginPolicyEvaluator`（独立した部品）を使います。
詳しくは [利用マニュアル](_documents/利用マニュアル.md) の第 7 章を参照してください。

## Cookie を転送して API を呼ぶ

ログイン済みの利用者の要求の中なら、API キーなしで、その本人として Pleasanter の API を呼べます。
`PleasanterSsoClient.GetForwardingCookie` に受信した Cookie ヘッダーを渡すと、転送する `Cookie` ヘッダーの値
（認証 Cookie と分割だけ。なければ `null`）を返します。
`Pleasanter_SessionGuid` とアプリ自身の Cookie は転送しません。
Pleasanter 1.5.11.0 の実機で確認した方式です（[#17][issue17]）。
CSRF 対策はアプリの責任で、利用者ごとの API キーの IP 制限は Cookie 経由では効きません。
`SecureCookies=true`・リバースプロキシ・SAML/LDAP・他の版は未確認です。
詳細は [利用マニュアル](_documents/利用マニュアル.md) の第 5 章を参照してください。

## API キーの強度設定

API キー必須化が有効な場合は、`ApiKeyPolicy.MinimumLength`（0～128、既定 0）と
`ApiKeyPolicy.RequirePleasanterFormat`（既定 `false`）を指定できます。
本体形式は128桁の16進文字です。DB から返すのは照合結果のみです。
基準未達のキーは `InsufficientStrength` を返し、既存キーを上書きしません。
文字数と形式の照合で、キーの乱数品質は判定できません。[Pleasanter のキー生成処理][generator]（参照日 2026-12-03）

## ライセンス

提供条件は DotNetClient と同じ 3 層です。[ライセンス案内](LICENSING.md)

| 層 | 提供条件 |
| --- | --- |
| A | LGPL-3.0-or-later。個人・非営利団体・教育機関が営利事業に使わない場合 |
| B | AGPL-3.0-or-later。営利事業や公的機関での利用で AGPL の条件に従う場合 |
| C | 商用ライセンス。個別契約で利用する場合 |

[貢献のしかた][contributing] · [開発文書][development]

[generator]: https://github.com/Implem/Implem.Pleasanter/blob/c6d8974df84ab5ba6029aaf394f9613b3a4211cb/Implem.Pleasanter/Models/Users/UserModel.cs#L6118
[issue17]: https://github.com/vehiclevisionjp/VehicleVision.PleasanterTools.SessionLink/issues/17
[aspnet-cookie]: https://learn.microsoft.com/aspnet/core/security/authentication/cookie?view=aspnetcore-10.0
[contributing]: https://github.com/vehiclevisionjp/VehicleVision.PleasanterTools.SessionLink/blob/develop/CONTRIBUTING.md
[development]: https://github.com/vehiclevisionjp/VehicleVision.PleasanterTools.SessionLink/tree/develop/_documents
