# ライセンスについて（3 層の提供）

対象ソフトウェアは **VehicleVision.PleasanterTools.SessionLink**

Copyright (C) PMC Co., Ltd. IT Solution Div.

本書で「当社」とは、株式会社ピー・エム・シー ITソリューション事業部を指します。

本ソフトウェアは、利用者に応じた **3 層** で提供されます。利用者は、自分が当てはまる層のライセンスを選択できます。

| | ライセンス | 全文 | 想定する利用者・利用 |
| --- | --- | --- | --- |
| A | **GNU LGPL v3 以降**（LGPL-3.0-or-later） | [`LICENSE`](LICENSE)（LGPL が参照する GPL は [`COPYING`](COPYING)） | **個人・非営利団体・教育機関**が、**営利事業に使わない**場合 |
| B | **GNU AGPL v3 以降**（AGPL-3.0-or-later） | [`LICENSE-AGPL`](LICENSE-AGPL) | **営利事業に使う**場合（企業・営利団体・個人の営利利用・公的機関）に、AGPL の義務を守って利用するとき |
| C | **株式会社ピー・エム・シー ITソリューション事業部の商用ライセンス**（LicenseRef-PMC-Commercial） | [`LICENSE-COMMERCIAL.md`](LICENSE-COMMERCIAL.md) | AGPL の義務を負わずに利用したいとき（個別契約。法人に限らず、誰でも契約できます） |

SPDX 表記： `LGPL-3.0-or-later OR AGPL-3.0-or-later OR LicenseRef-PMC-Commercial`

SPDX の式は「いずれかを選べる」ことしか表せません。**A を選べる範囲は、本書が定めます。** 法人の種類ではなく、**利用の目的**で決めます。

## どれを選ぶべきか

次の順に確認してください。

1. **個人・非営利団体・教育機関が、営利事業に使わずに利用する** → **A（LGPL）**。追加の契約や費用は不要です
2. **営利事業に使う**（企業・営利団体・個人の営利利用）、または**公的機関**が利用する → **B（AGPL）か C（商用）** を選びます
3. **A の対象かどうか迷う** → 利用を始める前に、当社へ問い合わせてください
   （連絡先は [`LICENSE-COMMERCIAL.md`](LICENSE-COMMERCIAL.md) を参照）

### 判断の目安

A かどうかは、**誰が使うか**ではなく、**利用が営利事業に使われるか**で判断します。

- 個人が**仕事・業務（営利事業）で使う**なら、個人事業主・フリーランスを含めて**営利側**です（A ではなく B か C）
- 個人が**趣味・学習など、営利事業に使わない**目的で使うなら A です
- 学校法人・大学などの教育機関が**授業・研究**で使うのは非営利で、A です。営利事業に使うなら A ではありません
- 非営利団体が**営利事業に使わず**に使うなら A です
- **官公庁・自治体・独立行政法人などの公的機関は、A に入れません**（B か C）
- 判断に迷う場合は、上のとおり問い合わせてください。本書は法的な助言ではありません

### A. LGPL v3 を選ぶ場合（営利事業に使わない個人・非営利団体・教育機関）

追加の契約や費用は不要です。LGPL の義務が生じます。

- 本ソフトウェアを**改変して配布する場合、その改変部分を LGPL で提供する**必要があります
- 本ソフトウェアを使うアプリは、アプリ自体のライセンスを LGPL に縛られません
  （LGPL の条件を守ることが前提です）
- **利用者が本ソフトウェアの改変版へ差し替えられる**状態を保つ必要があります（LGPL 第 4 条）。
  .NET では、本ソフトウェアをアセンブリ（NuGet パッケージ）として参照し、
  利用者がそのアセンブリを差し替えられるなら、通常この条件に沿う構成です。
  静的にまとめて差し替えられなくする場合などは、LGPL の条文を確認してください
- LGPL の条文の解釈は、本書の範囲ではありません。本書は法的な助言ではありません

### B. AGPL v3 を選ぶ場合（営利事業に使う場合・公的機関）

追加の契約や費用は不要です。ただし AGPL の義務が生じます。

- 本ソフトウェアを改変して**配布する場合、その改変版のソースコードを提供する義務**が生じます
- 本ソフトウェアを改変して**ネットワーク経由で他者に提供する場合（第 13 条）、
  その利用者に対して改変版のソースコードを提供する義務**が生じます
- 本ソフトウェアと結合した著作物を配布する場合、その全体を AGPL で提供する必要があります

<!-- license:begin usage=library -->
**本ソフトウェアは、各アプリケーションへ組み込んで使う共通部品（ライブラリ）です。
組み込んだアプリケーションをネットワーク越しにサービスとして提供する場合は、
その全体が AGPL の対象になり得る**点に注意してください。
<!-- license:end usage -->

組織の内部での利用や受託での提供など、義務の有無が分かりにくい場面は確認してください。

### C. 商用ライセンスを選ぶ場合

AGPL の義務（ソースコード開示・コピーレフト）を負わずに利用できます。
条件は個別契約で定めます。契約できる相手は法人に限りません。次のような場合はこちらを検討してください。

- 改変版のソースコードを公開したくない（ネットワーク経由で提供する場合を含む）
- 自社の proprietary な製品・システムに組み込みたい
- AGPL の義務範囲について社内の法務判断が難しい
- 保守・サポート・SLA を契約に含めたい

**お問い合わせ：** 株式会社ピー・エム・シー ITソリューション事業部
（連絡先は [`LICENSE-COMMERCIAL.md`](LICENSE-COMMERCIAL.md) を参照）

<!-- license:begin nuget=on -->
## NuGet パッケージでの表示

NuGet の `PackageLicenseExpression` は `LicenseRef-*` を扱えず、利用者の範囲の限定も表せません。
そのため NuGet パッケージは、ライセンス表示として **本書（`LICENSING.md`）を指します**。
パッケージには、本書と上の全文（`LICENSE`・`COPYING`・`LICENSE-AGPL`・`LICENSE-COMMERCIAL.md`）、`NOTICE` を同梱します。
<!-- license:end nuget -->

## Pleasanter との関係（3 層の前提）

本ソフトウェアは Pleasanter（株式会社インプリム, AGPL v3）の
**独立した別のソフトウェア**です。

- 本体のソースコードを **複製・改変・リンク・プロジェクト参照していません**。Pleasanter のアセンブリも参照しません
- Pleasanter の派生著作物ではありません
  <!-- license:begin connection=api -->
- Pleasanter とは **HTTP 越しに通信**します（標準 Web API など、本体が公開するもの）
  <!-- license:end connection -->
  <!-- license:begin connection=db-read -->
- Pleasanter の DB へ **読み取り専用で接続**します。書き込みはしません。
  Pleasanter のコードは読み込まず、DB のスキーマ（テーブルと列）を事実として参照するだけです
  <!-- license:end connection -->
  <!-- license:begin reference=off -->
  <!-- license:end reference -->

本ソフトウェアは、Pleasanter 本体の AGPL の**汚染を受けておらず、受け入れるつもりもありません。**
そのため、本ソフトウェアのライセンスは Pleasanter のライセンスに拘束されず、
**著作権者である株式会社ピー・エム・シー ITソリューション事業部が自由に決定できます。
これが 3 層の提供を成立させている前提です。**

> **AGPL 側だけを見て「どうせ AGPL なのだから本体を取り込んでもよい」と考えないこと。**
> Pleasanter の著作権は当社にないため、**取り込んだ瞬間に A（LGPL）と C（商用ライセンス）を
> 提供できなくなります。** 3 層のうち、AGPL 以外の層が壊れます。

<!-- license:begin pleasanter-note=free -->
認証と発行依頼は Pleasanter の HTTP エンドポイントを使います。
発行状態の照合には呼び出し側が渡す読み取り専用 DB 接続を使います。
<!-- license:end pleasanter-note -->

## 依存ソフトウェアについて

本ソフトウェアが利用する OSS は **寛容ライセンス（MIT / BSD 系 / Apache-2.0）** に
限定します。一覧は [`NOTICE`](NOTICE) を参照してください。依存の宣言（パッケージ参照）は各 csproj にあり、
`packages.lock.json` を置いているリポジトリでは、推移的依存と実際の版もそこで確認できます。

<!-- license:begin deps-note=free -->
NuGet パッケージは .NET 標準ライブラリを使います。
DB ドライバーは呼び出し側が選択し、このパッケージには含まれません。
<!-- license:end deps-note -->

これは意図的な制約です。**コピーレフト系（GPL / AGPL / SSPL 等）の依存が 1 つでも入ると、
B・C の提供や、利用者が選ぶ層の自由が崩れます。** 依存を追加する際は必ずライセンスを確認してください。
（A の LGPL 自体は、本ソフトウェアの提供条件であり、依存ではありません。）

<!-- license:begin sni=off -->
<!-- license:end sni -->

<!-- license:begin core=off -->
<!-- license:end core -->

<!-- license:begin dotnetclient=off -->
<!-- license:end dotnetclient -->

<!-- license:begin sessionlink=library -->
### VehicleVision.PleasanterTools の各ツール・各共通部品に組み込まれた場合

本ソフトウェアは、VehicleVision.PleasanterTools の各ツール・各共通部品に組み込まれて使われます。
**組み込み先の利用条件に従って、組み込まれた本ソフトウェアを、組み込み先と一体として扱います。**
組み込み先の商用ライセンスの契約を結んだ方には、組み込まれた本ソフトウェアを、その組み込み先と同じ条件で提供します。
本ソフトウェアを単体で利用する場合と、VehicleVision.PleasanterTools 以外へ組み込む場合は、上の A・B・C の条件によります。
<!-- license:end sessionlink -->

## 当社の共通部品との組み合わせ

VehicleVision.PleasanterTools の各ツールと、当社の共通部品（Core・DotNetClient・SessionLink）を組み合わせて使う場合は、
**呼ぶ側のツールと、呼ばれる側の共通部品を、一体として扱います。**
共通部品は、呼ぶ側のツールの一部として、そのツールの利用条件（AGPL または商用ライセンス）で提供します。
当社のツール以外（外部のアプリケーション）が共通部品を使う場合と、共通部品を単体で使う場合は、
各共通部品の `LICENSING.md` の条件によります。

## 貢献を受け取るとき

**3 層で提供するには、貢献者からの許諾が要る。**
他人の著作物を AGPL・商用ライセンスで再頒布する権利は、その人から貰わない限り無い。

**署名のない貢献を 1 つでも取り込むと、その部分だけ 3 層で提供できなくなる。**
後から気付いても、当人全員から同意を集め直すか、該当コードを書き直すしかない。

手続きは [`CLA.md`](CLA.md) と [貢献ガイド][contributing]を参照してください。

[contributing]: https://github.com/vehiclevisionjp/VehicleVision.PleasanterTools.SessionLink/blob/develop/CONTRIBUTING.md
