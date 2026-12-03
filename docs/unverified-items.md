# 未検証項目

## TypeScript AppHost

同等の TypeScript AppHost は実装していません。公式情報では C# の Hosting Integration を ATS で生成した typed TypeScript SDK を使用すると確認しましたが、今回の全 Resource graph、Resource Command、PostgreSQL MCP を TypeScript AppHost で再実行していません。そのため、補完、型安全性、記述量、Integration coverage の数値比較は記事で断定しません。

## MCP server を開発システムとしてホストする用途

Aspire 自身の Observability MCP とは別に、custom MCP server、MCP Inspector、test target API、PostgreSQL を1つの Aspire graph で起動する例は実装していません。今回は Resource MCP の PostgreSQL server と、Observability MCP だけを実測しました。

## GitHub Copilot の3条件比較

ユーザー判断により、リポジトリへ Aspire MCP 設定ファイルを追加しませんでした。そのため、次の同一シナリオ 3 回比較は未実施です。

1. source code のみ
2. console logs 付き
3. Aspire MCP server tool を有効化

代わりに、`aspire agent mcp` を STDIO child process として実行し、実際の tool 呼び出し、Resource state、logs、traces、command result は確認しました。GitHub Copilot がどの tool を自動選択するか、推測をしないか、質問するか、修正を再実行するかは未検証です。

## MCP のセキュリティ監査

公式ドキュメントと MCP output から、source code、environment values、secret values、raw network traffic、host-wide access は公開 schema に含まれないことを確認しました。一方、次は独立した security audit として未検証です。

- Agent process 以外の local process から STDIO pipe を読めないことの OS-level 検証
- AI provider / extension の data retention policy
- console / structured log に秘密が混入した場合の downstream filtering
- MCP tool result の prompt injection 対策

`STDIO だから安全` とは結論づけません。

## Docker Compose

実行したのは Podman 6.0.2 の Docker Compose-compatible provider `podman-compose 1.6.0` です。Docker Engine と Docker Compose v2 そのものの実行ではありません。

Compose spec の `healthcheck`、`depends_on: service_healthy`、service DNS、secrets bind、dynamic host port は動作しましたが、次の組み合わせは未確認です。

- Docker Desktop / Docker Engine
- Swarm mode / deploy attributes
- Docker Build Cloud / registry push
- Windows container

## Production Grafana stack

次は実際に動かして確認しました。

- OpenTelemetry Collector
- Prometheus
- Grafana
- Loki
- Tempo

ただし、検証 stack は local filesystem、anonymous Grafana、single instance です。次は未検証です。

- Alertmanager と alert rule の通知
- Grafana 認証 / RBAC / SSO
- multi-user tenancy
- high availability
- object storage へ長期保存
- backup / restore
- production retention / cardinality tuning

## Resource MCP の書き込み制御

PostgreSQL Resource MCP の `execute_sql` schema と read-only `SELECT` は確認しました。`UPDATE`、`INSERT`、`DELETE`、`DROP`、`TRUNCATE` の安全制御は未実行です。実行前に read-only DB role と破棄可能な専用 DB が必要です。

## 反復回数

大半の障害は 1 回だけ再現しました。統合テストだけ、正常系、意図的失敗、修正後再実行を行いました。障害診断の再現性を3回ずつ計測したものではありません。

## Deploy

`aspire publish` は Docker Compose target の成果物生成のみ実行しました。Azure など有料 / 認証必須環境、registry push、actual cloud deployment は実行していません。料金や利用規約はデプロイ先と規模に依存します。

## 言語環境

Go と PHP は host runtime ではなく、digest 固定 container 内で build / lint / test しました。host IDE 補完、native debugger、OS package manager の挙動は未検証です。

## Dashboard スクリーンショット

`docs/screenshots.md` に撮影箇所を定義しましたが、成果物として画像ファイルは添付していません。trace ID と CLI / API output を主証拠としています。

## Publish artifact

`publish-output` は `.env` に秘密値を含み得るため gitignore しました。生成結果は execution log に key と service 名だけを残しています。
