# PolicyTreeSample

権限ツリー（テナント ＞ 組織 ＞ グループ ＞ ユーザー）の編集画面と、ログインの確認までを通して示す、SessionLink の使用例です（[SessionLink#33][issue33]）。
ツリーで「許可・拒否・未指定」を選んで保存すると、その規則が `PleasanterSessionHandoff.TrySignInAsync` の「規則を返す関数」へ渡り、Pleasanter でログインした利用者の可否が決まります。拒否のときは、決め手の階層と理由を画面に出します。

手元で試すための**サンプル**です。NuGet パッケージ・テスト・`dotnet pack` には含まれず、ソリューション（`.slnx`）にも入れていません。

> 編集画面には認証がありません（サンプルのため）。実アプリでは、管理者だけに限定してください。`localhost` だけで待ち受けます。

## 構成

| 場所 | 内容 |
| --- | --- |
| `Program.cs` | アプリの Cookie 認証と、`PleasanterSsoClient`・`PleasanterSessionHandoff` の登録。テナントと接続先は設定から取る |
| `Pages/Index.cshtml(.cs)` | ログインの確認。`TrySignInDetailedAsync` に、保存した規則を返す関数を渡す。許可・拒否と理由の表示 |
| `Pages/Policy.cshtml(.cs)` | 権限ツリーの編集（許可／拒否／未指定の切り替え、候補の追加・削除、保存） |
| `PolicyStore.cs` | 規則の保存（JSON ファイル）と、SessionLink の `LoginPolicyRules` への変換 |
| `wwwroot/` | UIkit 3.25.31（版を固定）・DesignReference の `uikit-theme-explicit.css`・書体・アイコン（同梱。外部の CDN は使わない） |
| `docker-compose.yml` | 確認用の Pleasanter（1.5.11.0）と PostgreSQL。使い捨て |

## 動かす

前提は、.NET SDK 10 と Docker です。以下は、リポジトリのルートで実行します。

### 1. Pleasanter を立てる

パスワードは、ファイルに書かず、環境変数で渡します（使い捨ての値にします）。

```sh
export PG_PASSWORD='...' OWNER_PASSWORD='...' USER_PASSWORD='...'
docker compose -f samples/PolicyTreeSample/docker-compose.yml up -d
```

`http://localhost:8080/` で Pleasanter が開きます（ポートは `PLEASANTER_PORT` で変えられます。変えたら、サンプルの `Pleasanter__BaseUrl` も合わせます）。
初回は、既定の管理者（`Administrator`）でログインし、パスワードの変更を求められます。次の確認用に、組織・グループ・ユーザーを作っておきます（Pleasanter の画面で作れます）。

### 2. サンプルを起動する

```sh
dotnet run --project samples/PolicyTreeSample
```

既定は、`appsettings.json` の `Pleasanter:BaseUrl`（`http://localhost:8080/`）と `Pleasanter:TenantId`（`1`）です。環境変数で上書きできます（`Pleasanter__BaseUrl`・`Pleasanter__TenantId`）。待ち受けの URL は、起動時のログに出ます。

### 3. 規則を編集して保存する

`/Policy`（権限ツリー）を開きます。

1. 各ノードの「許可・拒否・未指定」を選びます（アイコンと文言で区別します。色だけには頼りません）。
2. 組織・グループ・ユーザーは、Pleasanter の ID と、表示用の名前を入れて「追加」します。名前は表示だけに使い、判定には使いません。
3. 「保存する」で、`App_Data/policy.json` に保存します（Git の管理外です）。

### 4. ログインを確認する

1. Pleasanter（`http://localhost:8080/`）で、確認したい利用者としてログインします。
2. サンプルの `/` を開き、「Pleasanter のログインを引き継ぐ」を押します。
3. 許可なら、サンプルのログイン状態になります（許可の理由も出ます）。拒否なら、決め手の階層・対象の ID・理由が出ます。

Pleasanter とサンプルは、ホスト名が同じ `localhost` で、ポートだけが違います。Cookie はポートを区別しないため、ブラウザーは Pleasanter の Cookie をサンプルにも送ります（本番では、[利用マニュアル第 2 章](../../_documents/利用マニュアル.md) のとおり、同じホストか、Cookie が届く構成にします）。

### 5. 片付ける

```sh
docker compose -f samples/PolicyTreeSample/docker-compose.yml down -v
```

## 規則の判定

- 指定のある最も下位の階層で決まります。未指定は、上位を引き継ぎます。
- 同じ階層に複数の所属があるときは、拒否を優先します。
- どの階層にも指定がなければ、拒否します。
- 所属を取れない場合、規則を返す関数が `null` を返す場合（サンプルでは、Pleasanter のテナントが設定と違う場合）は、拒否です。

詳しくは [利用マニュアル第 7 章](../../_documents/利用マニュアル.md) を参照してください。

## 規則の組み込み方（抜粋）

`Pages/Index.cshtml.cs` の中心は、次の部分です。

```csharp
var outcome = await handoff.TrySignInDetailedAsync(
    Request.Headers.Cookie.OfType<string>(),
    appIsAuthenticated: existing.Succeeded,
    suppressAutomaticSignIn: false,
    authorizeAsync: AuthorizeAsync,
    signInAsync: (principal, _) => HttpContext.SignInAsync(SampleAuth.Scheme, principal),
    policyAsync: (session, _) => Task.FromResult(
        session.TenantId == trustedTenantId ? store.Load().ToRules() : null),
    cancellationToken: cancellationToken);
```

- `store.Load().ToRules()` が、保存した JSON から `LoginPolicyRules` を作ります。ログインのたびに読むので、保存すれば次のログインから効きます。
- `authorizeAsync` は、アプリの利用者台帳の代わりです。サンプルでは、規則で許可された本人をそのまま通します。実アプリでは、台帳に照合して、未登録・無効なら `null` を返します（規則との AND になります）。
- 拒否の理由は `outcome.Policy.Decision`（`Level`・`TargetId`・`Reason`）です。サンプルは動作を見せるために画面へ出しますが、実アプリでは、利用者向けの画面に出さず、ログなどに記録することを勧めます（[利用マニュアル](../../_documents/利用マニュアル.md) のとおり）。
- 既にログイン済みのアプリのセッションは、規則を変えても切れません。

## 候補（組織・グループ・ユーザー）を Pleasanter から取る

サンプルは、候補を手入力します。実際の Pleasanter から一覧を取るには、管理者の API キー（または管理者でログインした Cookie）で、`api/depts/get`・`api/groups/get`・`api/users/get` を呼びます。キーは環境変数から渡し、ファイルやコマンド履歴に残さないでください。

```sh
curl -s -H 'Content-Type: application/json' \
  -d "{\"ApiVersion\":1.1,\"ApiKey\":\"$PLEASANTER_API_KEY\"}" \
  http://localhost:8080/api/depts/get
```

応答の `Response.Data` に、`DeptId`・`DeptName`（グループは `GroupId`・`GroupName`、ユーザーは `UserId`・`Name`）が入ります。1 回の応答に収まらない場合は、`Response.TotalCount` と `PageSize` を見て、`Offset` を進めて取ります。

## 確認できていないこと

- 動作の確認は、Pleasanter 1.5.11.0（PostgreSQL・1 テナント）と、同じホスト名（`localhost`）の構成だけです。別ホスト・サブパス・複数テナント・LDAP などは未確認です。
- 候補の取得は、管理者の Cookie での `api/depts/get` だけ試しました。API キー（`ApiKey`）での呼び出しは未確認です。
- 編集画面の認証・同時編集の排他・監査ログは、サンプルには持たせていません。

## 同梱物とライセンス

UIkit は MIT、書体（Zen Kaku Gothic New・Zen Maru Gothic）は SIL Open Font License 1.1、アイコン（Material Symbols）は Apache-2.0 です。出どころと表記は、リポジトリの [NOTICE](../../NOTICE) と、各フォルダーのライセンスファイル（`wwwroot/lib/uikit/`・`wwwroot/fonts/`）にあります。
UIkit・DesignReference の CSS は、版を固定して複写しています。手で直さず、同じ版で差し替えます。

[issue33]: https://github.com/vehiclevisionjp/VehicleVision.PleasanterTools.SessionLink/issues/33
