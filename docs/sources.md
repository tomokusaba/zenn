# 一次情報と安定性

確認日: 2026-12-03

検索結果ではなく、公式ドキュメント本文、公式 CLI の `--help`、公式リポジトリまたはそこから明示された公式配布物を根拠にします。

## Aspire

| ページ / 確認物 | URL | 確認した内容 | 機能の状態 |
| --- | --- | --- | --- |
| Aspire MCP server for application observability | https://aspire.dev/get-started/aspire-mcp-server/ | Dashboard に以前組み込まれていた MCP server は削除済み。現行起動方法は `aspire agent mcp`。提供 tool、STDIO、データ境界を記載 | 現行 / Dashboard 内蔵 MCP は Removed |
| Aspire skills | https://aspire.dev/get-started/aspire-skills/ | Skills は CLI、workflow、AppHost の作法を agent に教える。MCP は live resource / telemetry を使いたい場合の任意構成 | Stable guidance |
| Resource MCP servers | https://aspire.dev/get-started/resource-mcp-servers/ | `WithMcpServer` は既存 endpoint に metadata を付けるだけ。`aspire mcp tools` と `call` で resource tool を利用 | `WithMcpServer`: Stable、PostgreSQL MCP: Experimental |
| Languages & runtimes | https://aspire.dev/languages-and-runtimes/ | AppHost は C# / TypeScript / Go。workload は C#、JavaScript、Python、Go ほかを組み合わせ可能 | Official |
| TypeScript AppHost project structure | https://aspire.dev/app-host/typescript-apphost/ | `apphost.mts`、`aspire.config.json`、生成された `.aspire/modules`。17.0.0 の package 例。Integration は typed SDK として生成 | Official |
| Multi-language integrations | https://aspire.dev/extensibility/multi-language-integration-authoring/ | Hosting Integration は C# library が基礎。ATS 属性で TypeScript SDK を生成。promise-heavy API、export 制約、analyzer を記載 | Official |
| Aspire dashboard overview | https://aspire.dev/dashboard/overview/ | Dashboard は local OpenTelemetry viewer。AppHost 接続時は state / health / console / actions も扱い、standalone では lifecycle control なし | 開発用途として Current |
| Aspire dashboard data persistence | https://aspire.dev/dashboard/data-persistence/ | AppHost 起動時の `Run` mode は Resource snapshot / telemetry を SQLite に保存し、最大10件の unpinned run を保持。`Resume` は同一 DB を再利用。production backend ではない | 開発 / short-term diagnostics |
| Telemetry after deployment | https://aspire.dev/dashboard/telemetry-after-deployment/ | Dashboard は local development / short-term diagnostics 向け。本番では durable telemetry backend を構成。Azure-hosted app では Azure Monitor / Application Insights を推奨 | Current |
| Use Application Insights for Aspire telemetry | https://learn.microsoft.com/dotnet/aspire/troubleshooting/application-insights?WT.mc_id=DT-MVP-5004827 | Aspire は既定で OTLP を使い、Azure Monitor OpenTelemetry Distro / Application Insights へ追加 exporter として送信できる | Microsoft Learn |
| Service discovery | https://aspire.dev/fundamentals/service-discovery/ | `WithReference` が `services__<resource>__<scheme>__0` と resource-specific variables を注入。`https+http://name` の解決を説明 | Stable guidance |
| Custom HTTP commands | https://aspire.dev/fundamentals/http-commands/ | `WithHttpCommand`、secret Parameter、`PrepareRequest`、command result mode | Current |
| Write your first test | https://aspire.dev/testing/write-your-first-test/ | `Aspire.Hosting.Testing` と `DistributedApplicationTestingBuilder`、healthy 待機、cleanup | Current |
| Access resources in tests | https://aspire.dev/testing/accessing-resources/ | `CreateHttpClient`、`ResourceNotifications`、`ResourceCommands` の start / stop | Current |
| Deploy to Docker Compose | https://aspire.dev/deployment/docker-compose/ | `AddDockerComposeEnvironment`、`aspire publish`、生成 Compose / `.env`、image push の境界 | Current / publish 機能は Preview の可能性があるため CLI 表示も併記 |
| Python integration | https://aspire.dev/integrations/frameworks/python/ | `AddUvicornApp`、`.venv` 管理、`PORT` endpoint、health / reference | Official |
| JavaScript integration | https://aspire.dev/integrations/frameworks/javascript/ | `AddJavaScriptApp`、Node、Docker Compose publish の model | Official |
| Aspire CLI help in the test environment | `aspire --help`、`aspire agent mcp --help`、`aspire mcp --help`、`aspire publish --help` | 13.6.0-preview.1 環境で、`mcp` は `agent` への置換を示す Deprecated、publish は Preview と表示 | ローカル CLI の実測 |
| Aspire doctor in the test environment | `aspire doctor` | PATH の daily CLI は 13.6.0-preview.1。stable latest は 17.0.0 と診断。Podman 6.0.2 running を検出 | ローカル CLI の実測 |
| Aspire CLI 17.0.0 help | `aspire --help`、各 command の `--help` | stable 17.0.0。`publish`、`deploy`、`do` は Preview、`mcp` は Deprecated、`agent mcp` は Current | 安定 CLI 本体。個別 command 状態は help に従う |

## 重要な MCP 判断

- 以前の Dashboard 内蔵 MCP という手順は採用しません。
- 現行の observability MCP は `aspire agent mcp` で開始する STDIO MCP server です。
- `aspire mcp` は CLI help 上で非推奨です。ただし resource MCP の CLI 操作は現時点で `aspire mcp tools` / `aspire mcp call` と公式資料に記載されています。
- Aspire Skills と MCP は代替ではありません。Skills は agent の手順知識、MCP は実行中の Aspire AppHost の runtime evidence を tool として渡します。
- `WithMcpServer` 自体は Stable です。これは server を作る API ではなく、既に存在する MCP endpoint の発見情報を追加する宣言です。
- PostgreSQL MCP Integration は Experimental です。使用時は `ASPIREPOSTGRES001` の診断を明示的に抑止する必要があります。
- STDIO で network listener を開かないことと、Resource のログへ機密が混入しないこと、AI assistant へ渡るデータの社内ポリシーは別問題です。

## OpenTelemetry

| ページ | URL | 確認した内容 | 安定性 |
| --- | --- | --- | --- |
| Language APIs & SDKs | https://opentelemetry.io/docs/languages/ | 対象言語ごとの traces / metrics / logs maturity と zero-code の提供 | 言語別に下記 |
| .NET | https://opentelemetry.io/docs/languages/dotnet/ | traces、metrics、logs の API / SDK | すべて Stable |
| JavaScript | https://opentelemetry.io/docs/languages/js/ | Node.js の traces / metrics、browser は Experimental | traces / metrics: Stable、logs: Development |
| Python | https://opentelemetry.io/docs/languages/python/ | Python 3.10+、API / SDK / exporter / instrumentation packages | traces / metrics: Stable、logs: Development |
| Go | https://opentelemetry.io/docs/languages/go/ | traces、metrics、logs | すべて Stable |
| PHP | https://opentelemetry.io/docs/languages/php/ | PHP 8.0+ で auto-instrumentation、PSR-17 / async client など依存 | すべて Stable |
| Zero-code Instrumentation | https://opentelemetry.io/docs/zero-code/ | 対象言語の zero-code 入口。PHP は含まれるが、利用する runtime と extension を別に検証が必要 | 機能と package ごとに確認 |
| OpenTelemetry PHP getting started | https://opentelemetry.io/docs/languages/php/getting-started/ | zero-code は PECL extension、manual trace、Monolog logs を分離して説明 | Stable SDK / auto instrumentation は追加 extension |
| OpenTelemetry PHP exporters | https://opentelemetry.io/docs/languages/php/exporters/ | OTLP HTTP と gRPC の setup、gRPC extension の追加コスト | Stable |
| OpenTelemetry Go exporters | https://opentelemetry.io/docs/languages/go/exporters/ | autoexport が `OTEL_*` から traces / metrics / logs exporter を選択 | Stable API / log exporter の一部は Experimental とページに注記 |

## Docker Compose

| ページ | URL | 確認した内容 | 安定性 |
| --- | --- | --- | --- |
| Control startup and shutdown order in Compose | https://docs.docker.com/compose/how-tos/startup-order/ | `depends_on` は dependency 順を制御するが、既定では ready まで待たない。`service_healthy` は healthcheck と組み合わせる | Stable |
| Environment variables | https://docs.docker.com/compose/how-tos/environment-variables/set-environment-variables/ | `environment` と `env_file`、secret を環境変数に入れない推奨 | Stable |
| Secrets in Compose | https://docs.docker.com/compose/how-tos/use-secrets/ | Linux コンテナーでは `/run/secrets/<name>` に bind。service ごとに付与 | Stable |

## Grafana / OpenTelemetry backend

| ページ | URL | 確認した内容 | 安定性 |
| --- | --- | --- | --- |
| Docker OpenTelemetry LGTM | https://grafana.com/docs/opentelemetry/docker-lgtm/ | Collector、Grafana、Loki、Mimir、Tempo の 1 image。開発、demo、testing 向けで、本番では insights docs を参照。volume で `/data` 永続化可能 | Development / demo image。production stack を意味しない |
| Quick start for Tempo | https://grafana.com/docs/tempo/latest/docker-example/ | Tempo を Compose で動かし、Grafana Explore で trace を検索する公式例 | Current |
| Prometheus overview | https://prometheus.io/docs/introduction/overview/ | pull 型 time-series DB、PromQL、Alertmanager などの構成要素 | Stable |
| Tempo configuration | https://grafana.com/docs/tempo/latest/configuration/ | monolithic mode、OTLP receiver、local / remote storage、auth | Current |
| Loki storage | https://grafana.com/docs/loki/latest/configure/storage/ | TSDB + filesystem / object storage、local filesystem は単純だが replication されない | Current |

## まだ追加・確認する一次情報

実装時に次を追加し、記事で主張に使う部分だけを採用します。

- Docker Compose 以外の publish / deploy target と、Azure / AWS の target 固有制約
- Grafana、Loki、Tempo の production auth、multi-user、HA、retention の設計
- Prometheus / Alertmanager の alerting 実設定
- TypeScript AppHost の Integration をすべて同一機能で動作させた実測
