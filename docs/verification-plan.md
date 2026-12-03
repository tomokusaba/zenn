# Aspire Polyglot 検証計画

## 目的

中心となる問いを、次の実測で評価します。

> .NET アプリを作っていないチームでも、Aspire を使う理由はあるのか？

「Aspire が優れている」という結論を先に置かず、次の反対仮説も検証します。

- Docker Compose だけで十分ではないか
- Grafana 系スタックを既に持つチームには不要ではないか
- C# AppHost の学習コストが非 .NET チームの負担を上回らないか
- .NET 以外では Resource Reference の設定がかえって複雑ではないか
- Aspire Dashboard は開発用途に限定されるのではないか
- Aspire MCP は通常のログ確認より速くなるとは限らないのではないか
- TypeScript AppHost でも必要十分ではないか

検証日は 2026-12-03 です。バージョンや API の状態が変わった場合は、成功・失敗を現在の結果として記録し、将来の動作を保証しません。

## 実施状況

- [x] 必須: C# AppHost、5 言語、PostgreSQL、Redis、OpenTelemetry
- [x] 必須: Service Discovery、connection / secret masking、dynamic port
- [x] 必須: WaitFor / health / 6 種の障害
- [x] 必須: Resource Commands、MCP、PostgreSQL Resource MCP
- [x] 必須: AppHost integration test と意図的失敗
- [x] 必須: Podman Compose、Collector、Prometheus、Grafana、Loki、Tempo
- [x] 必須: local publish artifact、README、docs、Zenn 記事
- [ ] 余力: TypeScript AppHost の同一構成実測
- [ ] 保留: Docker Engine 上の Docker Compose v2
- [ ] 保留: GitHub Copilot の3条件比較
- [ ] 保留: 有料 / 認証必須環境への deploy

## 現在の環境

| 項目 | 実測結果 |
| --- | --- |
| OS | Windows 10.0.26340.0 |
| .NET SDK | 9.0.321、10.0.202、11.0.100 ほかプレビューを含む複数版 |
| Aspire CLI | 17.0.0 stable（開始時は13.6.0 preview） |
| コンテナーランタイム | Podman 6.0.2、DCP 接続確認済み |
| Docker CLI | 未導入 |
| Compose provider | Podman Compose 1.6.0 |
| Node.js / npm | 22.18.0 / 11.10.0 |
| Python / pip | 3.12.10 / 利用可能 |
| Go | 未導入 |
| PHP | 未導入 |

Go と PHP はホストに導入せず、固定タグのコンテナーイメージを使う案を第一候補とします。これにより、C#、TypeScript、Python をローカルプロセス、Go、PHP、PostgreSQL、Redis をコンテナーとして比較できます。

## 検証対象の最小構成

```text
TypeScript frontend
  └─> ASP.NET Core API
        ├─> Python / FastAPI API ─> PostgreSQL
        ├─> Redis
        ├─> Go API
        └─> PHP legacy API
```

各サービスには次を実装します。

- `frontend`: TypeScript / Node.js。入口となる `/checkout` を公開
- `dotnet-api`: ASP.NET Core。下流呼び出しを集約し、障害注入と health endpoint を提供
- `python-api`: FastAPI。PostgreSQL 読み書きと HTTP 500 注入
- `go-api`: 軽量 HTTP API。Redis を利用
- `php-legacy`: 最小 PHP API。メトリクスと trace は送るが、構造化ログは意図的に不足させる比較対象
- `postgres`: PostgreSQL。Aspire Hosting Integration
- `redis`: Redis。Aspire Hosting Integration
- `dashboard`: Aspire Dashboard。OTLP と Resource Service を利用

同一 trace を複数言語で継続させるため、受信した W3C Trace Context を下流 HTTP リクエストへ渡します。1 サービスだけ header を転送しない障害を用意して、Aspire Dashboard 上で trace が分断されることも確認します。

## 予定するディレクトリ

```text
docs/
  execution-log.md
  screenshots.md
  sources.md
  unverified-items.md
  verification-plan.md
  verification-results.md
samples/aspire-polyglot/
  AppHost/
  compose/
    compose.yaml
    observability/
  frontend/
  dotnet-api/
  python-api/
  go-api/
  php-legacy/
  tests/
    integration/
  scripts/
    exercise.ps1
  README.md
articles/
  0274ba0136892a.md
```

余力がある場合だけ、`samples/aspire-polyglot/apphost-ts/` に同じ Resource graph の TypeScript AppHost を追加します。C# AppHost を正とし、生成される TypeScript SDK を含めて差分を測ります。

## 必須

### フェーズ 1: 基礎配線

1. C# AppHost に Node.js、.NET、Python のローカルプロセスと、Go、PHP、PostgreSQL、Redis のコンテナーを定義する
2. 動的ポートを `WithReference` で渡し、各言語が読む環境変数を実測・マスクして記録する
3. PostgreSQL connection string、Redis connection 情報、Parameter / Secret Parameter の公開箇所を確認する
4. 1 回の HTTP 要求で `frontend -> dotnet-api -> python-api -> postgres` を通す
5. 別経路で `dotnet-api -> redis`、`dotnet-api -> go-api`、`dotnet-api -> php-legacy` を通す

### フェーズ 2: 健全性と障害

1. `WaitFor` なしとあり、Resource の Running / Healthy の差を確認する
2. PostgreSQL に接続直後の失敗と readiness 後の成功を比較する
3. 意図的に health endpoint を失敗させ、Dashboard と CLI の表示を記録する
4. 次の必須障害を一度ずつ再現し、検出できる証拠を保存する
   - Python API の HTTP 500
   - PostgreSQL 利用不能
   - Redis 接続先誤り
   - 1 サービスで trace context 非伝播
   - Health は成功するが実リクエストが失敗
   - PHP の structured logs 欠落

### フェーズ 3: OpenTelemetry と Dashboard

1. .NET、Node.js、Python、Go、PHP の traces / metrics / logs の送信可能範囲を測る
2. OpenTelemetry の自動計装と手動計装の差、必要パッケージ、設定量、失敗を言語別に記録する
3. 複数言語にまたがる同一 trace ID と span parent-child 関係を確認する
4. Aspire 固有の値注入と、標準の `OTEL_*` 環境変数・OTLP exporter の境界を分ける

### フェーズ 4: リソース操作と CLI

1. Dashboard と `aspire` CLI で resource 一覧、logs、state、endpoint を確認する
2. `seed` と `cache-clear` の Resource Command を実装し、Dashboard / CLI の両方から実行する
3. `sample-request` Command も実装し、コマンドの冪等性と誤操作対策を評価する
4. `aspire run`、`ps`、`describe`、`logs`、`otel`、`resource`、`wait`、`publish` のローカル help と実行結果を記録する

### フェーズ 5: MCP

1. 現行手順の `aspire agent mcp` を構成する
2. resource、state、health、console logs、structured logs、trace、commands、integration docs を確認する
3. Python 500 と PostgreSQL / Redis 停止時の、Copilot による原因調査を観察する
4. ソースだけ、console logs 付き、MCP 付きの条件を比較する
5. MCP がアクセスできないとされる、ソース、環境変数値、raw network traffic、AppHost 外ホスト情報にアクセスしないことをツール仕様と観察から確認する
6. ログ自体への機密混入、AI アシスタント側のデータポリシー、STDIO の境界を分けて評価する
7. `WithPostgresMcp` を読み取り専用で試し、`aspire mcp tools` / `aspire mcp call` の input schema と安全上の制約を記録する

### フェーズ 6: 統合テストと Publish

1. AppHost Testing を使い、healthy endpoint 待機、動的 endpoint、PostgreSQL、Redis を検証する
2. PostgreSQL / Redis を停止した場合にテストが失敗する異常系を実行する
3. テスト終了後に Resource が残らないことを確認する
4. `aspire publish` の成果物をローカル出力し、生成物と対象別の制約を調べる
5. Azure やその他の有料 / 認証必須先へはデプロイしない

### フェーズ 7: 比較と成果物

1. 同じサービスを Compose file でも定義し、設定項目数、サービス数、起動順序、秘密情報、動的 endpoint の差を測る
2. Grafana 系はまず 1 コンテナーの公式 `grafana/otel-lgtm` を開発比較対象にする。Collector / Grafana / Loki / Tempo の役割と、これは dev/demo/test 向けという制約を明示する
3. 実行結果を `docs/verification-results.md`、全文ログを `docs/execution-log.md`、未検証項目を `docs/unverified-items.md` に分離する
4. スクリーンショット候補と「何を証明する画像か」を `docs/screenshots.md` に記録する
5. 証拠に基づき Zenn 記事を `articles/0274ba0136892a.md` に作成する

## 余力があれば

- TypeScript AppHost で同一構成を再現し、記述量、生成された型、利用可能 Integration、補完、Refactor 体験を比較する
- OpenTelemetry Collector + Prometheus + Grafana + Loki + Tempo を個別コンテナー構成し、公式 LGTM 一体イメージとの差も確認する
- 各必須障害を 3 回反復して再現率を測る。時間不足の場合は 1 回であることを制約として明記する
- 読み取り専用の PostgreSQL MCP を用いた後、破棄可能な専用 DB に限定した安全な INSERT を明示確認の上で行う
- Aspire 上で小規模な MCP server、MCP Inspector、テスト対象 API を起動し、「MCP をホストする用途」を Observability MCP と分離して記録する

## 環境不足で保留

以下は現時点では実行環境が不足しています。設定ファイルを作れることと、実際の Compose 実行を混同しません。

- Docker CLI / Docker Engine による厳密な Docker Compose 実行
- ホスト OS 上での Go / PHP の lint・format・test
- 有料クラウドへの deploy
- 認証済みクラウド環境に依存する publish 先の動作確認
- GitHub Copilot の MCP ツールがセッションに再読込されない場合の、同一セッション内での対話型 MCP 評価

## 証拠のルール

各機能は次の形で記録します。

1. 仮説
2. 期待した結果
3. 検証手順
4. 実行コマンド
5. 実際の結果
6. 証拠
7. 成功または失敗
8. 予想外だったこと
9. Aspire 固有の価値
10. 標準技術で実現している部分
11. Docker Compose / Grafana 等でも可能か
12. 制約
13. 再現手順
14. 公式情報
15. 記事に採用するか

秘密情報、絶対パス、個人ユーザー名は出力しません。Connection string はキー名と形式だけを残し、password は常に `***` に置換します。破壊的 Resource Command は専用の検証 DB に限定し、確認なしでは実行できない構造にします。

## 停止点

以下を確認した後に実装を開始します。

- Aspire CLI 13.6 preview から stable 17.0.0 へ更新してよいか
- Docker Compose を Podman 向け provider として導入してよいか。それとも Compose は設定検証に留めるか
- Aspire Agent / MCP 設定ファイルをこのリポジトリへ追加してよいか
- PostgreSQL MCP の読み取り専用検証を進めてよいか

確認結果:

- Aspire CLI を stable 17.0.0 に更新
- Podman Compose provider を導入して実行
- MCP 設定ファイルはリポジトリに追加せず、STDIO probe で検証
- PostgreSQL MCP は read-only query のみ実行
