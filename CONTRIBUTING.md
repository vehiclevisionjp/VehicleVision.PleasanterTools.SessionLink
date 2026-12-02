# 貢献ガイド

変更の背景と範囲を Issue に記録し、`develop` を起点に作業ブランチを作成してください。
Pull Request の向け先も `develop` です。本文に対象 Issue と検証結果を記載してください。

## CLA へ署名する

貢献の取り込みには [CLA](CLA.md) の同意が必要です。個人用・法人用の区分を確認し、
Pull Request でメンテナーへ署名手続きを確認してください。

## 検証

```sh
dotnet restore --locked-mode
dotnet test -c Release --no-restore
dotnet pack -c Release --no-build --no-restore -o artifacts
```

認証 Cookie や API キーの値を Issue、Pull Request、ログ、テストデータに含めないでください。
Pleasanter 本体のコードは、挙動を確認するための参照に使ってください。
