# Pleasanter 参照ソース

Pleasanter 本体の API、スキーマ、動作の確認用に、`bash scripts/sync-reference.sh` を実行します。
既定の取得先はこのディレクトリの `Implem.Pleasanter` です。共有先は `PLEASANTER_REFERENCE_DIR` で指定できます。

参照した箇所は完全なコミット SHA と参照日を記録します。本体のソースは Git、ビルド、パッケージに含めません。
CI は参照元の取得を必要としません。
