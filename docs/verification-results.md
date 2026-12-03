# Aspire Polyglot 検証結果

検証日: 2026-12-03

## 結論

中心となる問いに対する結論は、**「特定条件では有効」**です。

Aspire は、.NET application を持たないチームでも、ローカルの多言語 Resource、dynamic endpoint、OpenTelemetry 収集、health、resource command、統合テストを1つの application model にまとめる用途では価値がありました。一方、C# AppHost の学習、Hosting Integration の maturity、非 .NET 言語ごとの環境変数解析、PostgreSQL MCP の Experimental 性は導入コストです。

既に Docker Compose と本番相当の observability stack を運用しており、ローカル開発の統合 UI や統合テストが不要なチームでは、Compose だけで十分な場合があります。Aspire Dashboard は Resource snapshot と telemetry をローカル SQLite に保存し、AppHost の過去 run を比較できます。ただし local development / short-term diagnostics 向けです。本番では durable telemetry backend へ送信し、Azure-hosted app では Azure Monitor / Application Insights が Aspire 公式の推奨です。Grafana 系も OTLP backend の選択肢ですが、本記事では Azure Monitor ではなくローカル Grafana stack を比較しました。

## 1. Resource 管理

- 仮説: Aspire は .NET プロセスだけでなく、Node.js、Python、コンテナー Resource を同じ画面で扱える
- 期待した結果: state、health、endpoint、console logs を共通 CLI / Dashboard から確認できる
- 検証手順: TypeScript frontend、Python、2 種の container、PostgreSQL、Redis を C# AppHost に追加
- 実行コマンド: `aspire run -- UseVolumes=false`、`aspire ps`、`aspire describe --format Json`、`aspire logs`
- 実際の結果: すべて Resource として表示され、Running / Healthy / Unhealthy / Exited / NotStarted を区別できた
- 証拠: `docs/execution-log.md`「Resource 管理」「Health / 障害」
- 成功または失敗: 成功
- 予想外だったこと: コンテナー Resource は `.WithOtlpExporter()` を明示するまで `OTEL_*` が渡されなかった
- Aspire 固有の価値: Resource graph、endpoint、dependency、lifecycle、command を同じ model で扱える
- 標準技術で実現している部分: process / container の起動、OTLP、health check、HTTP endpoint
- Docker Compose/Grafana等でも可能か: 可能。Compose は service state / logs / health を持つが、AppHost graph や resource command は別途実装が必要
- 制約: standalone Dashboard は process lifecycle を操作できない
- 再現手順: `samples/aspire-polyglot/README.md`
- 公式情報: Aspire Dashboard overview、Languages & runtimes
- 記事に採用するか: 採用

## 2. 動的ポートと Service Discovery

- 仮説: `.NET` 以外でも hard-coded port を避けられる
- 期待した結果: `WithReference` が service URL を注入し、全言語で読める
- 検証手順: .NET は `https+http://name` と `Microsoft.Extensions.ServiceDiscovery`、Node.js は `services__dotnet-api__http__0`、Python は `ConnectionStrings__polyglot`、Go は `REDIS_*` / connection string を読んだ
- 実行コマンド: `aspire run -- UseVolumes=false`、dynamic endpoint へ HTTP request、再起動時の port 比較
- 実際の結果: 各言語で動作した。Node.js には `DOTNET_API_HTTP` と `services__dotnet-api__http__0` の両方が渡った
- 証拠: frontend endpoint は実行ごとに変化。trace の destination も実際の dynamic port に変わった
- 成功または失敗: 成功
- 予想外だったこと: `WithReference` は言語共通 SDK ではなく、どの環境変数を読むかは言語 / framework 側で決める必要がある
- Aspire 固有の価値: .NET は logical URI を resolver で解決し、AppHost model から endpoint が派生する
- 標準技術で実現している部分: 環境変数、DNS、HTTP client、W3C service endpoint の考え方
- Docker Compose/Grafana等でも可能か: Compose は service DNS が固定で簡潔。外部公開 port は `0.0.0.0:<ephemeral>` で動的にした
- 制約: TypeScript / Python / Go / PHP に Aspire client SDK は不要だが、resource-specific 変数の parse は必要
- 再現手順: `frontend/src/service-discovery.ts`、`python-api/connection.py`、`go-api/redis_config.go`
- 公式情報: Aspire Service discovery、JavaScript / Python integration
- 記事に採用するか: 採用

## 2A. 開発用DB / cache containerの準備量

- 仮説: AppHostのHosting Integrationは、開発用DB / cacheを短いmodelだけで起動できる
- 期待した結果: image、database、volume、credential、health checkをIntegrationへ任せられる
- 検証手順: `AddPostgres` / `AddDatabase` / `AddRedis` と、ComposeのPostgreSQL / Redis service定義を比較
- 実行コマンド: `aspire run`、`podman compose up -d`
- 実際の結果: AppHostはPostgreSQL + database + Redisを数行で定義。Composeは同じ2 Resourceへimage、environment、secret、volume、healthcheckを明記し約30行になった
- 証拠: `AppHost/Program.cs` と `compose/compose.yaml`
- 成功または失敗: 両方成功
- 予想外だったこと: AppHostの既定credentialと永続volumeを再利用すると、以前のvolumeと新しいgenerated passwordが不一致になる場合がある
- Aspire固有の価値: Hosting Integrationの既定値、connection reference、health checkを共通modelで利用
- 標準技術で実現している部分: container image、PostgreSQL / Redis process、Docker volume、secret file
- Docker Compose/Grafana等でも可能か: Composeも同じ構成を実現。設定を1 YAMLで一覧できる
- 制約: AppHostはIntegration versionが使う既定image versionに依存。Composeはtag / digestを直接固定
- 再現手順: README「開発用DB / cacheの手軽さ」
- 公式情報: Aspire PostgreSQL / Redis integration
- 記事に採用するか: 採用

## 3. Connection 情報と Secrets

- 仮説: connection string と secret は Resource から渡り、表示では値が隠れる
- 期待した結果: password をコードやログへ出さず、command の secret も共有できる
- 検証手順: PostgreSQL / Redis Reference、Generated Secret Parameter、MCP resource 一覧、CLI describe、unauthorized request
- 実行コマンド: `aspire describe`、MCP `list_resources`、secret なしの POST command
- 実際の結果: password / URI / parameter value は CLI `describe` と MCP resource data で `null` にマスクされた。secret なしの resource command endpoint は 401
- 証拠: Resource Command 実行と 401、MCP list_resources
- 成功または失敗: 成功。ただし次の例外あり
- 予想外だったこと: console logs は起動コマンドの絶対パスを含み、OTLP header などは `describe` の raw environment に現れた実行もあった。秘密値は文書へ記録しなかったが、出力物をそのまま共有するのは危険
- Aspire 固有の価値: Secret Parameter の sensitivity と command input masking
- 標準技術で実現している部分: environment injection、CLI secret store、Compose secrets
- Docker Compose/Grafana等でも可能か: Compose secrets は `/run/secrets` に file mount。今回の Compose 実装はこちらを採用
- 制約: publish の `.env` は password を含む生成物だった。gitignore と配布後のアクセス制御が必要
- 再現手順: `AppHost/Program.cs`、`compose/setup-secrets.ps1`
- 公式情報: Aspire HTTP commands、Docker Compose secrets
- 記事に採用するか: 採用し、MCP / Dashboard も logs の機密混入リスクは除去しないと明示

## 4. WaitFor、Running、Healthy

- 仮説: port が開くだけでは利用可能にならず、`WaitFor` は ready 差を吸収する
- 期待した結果: `WaitFor` ありでは dependent を未起動 / waiting、なしでは startup failure または unhealthy
- 検証手順: PostgreSQL を `WithExplicitStart`、`WaitForDependencies=false` で起動。別途 Python health endpoint を 503 にして Resource state を観察
- 実行コマンド: `aspire run -- UseVolumes=false WaitForDependencies=false ExplicitPostgresStart=true`
- 実際の結果: PostgreSQL は NotStarted。Python process は Running になったが Uvicorn が `Waiting for application startup` のままで health timeout / Unhealthy になった。通常は `Waiting for resource 'polyglot' to become healthy` と表示
- 証拠: `docs/execution-log.md`「Health / 障害」
- 成功または失敗: 成功
- 予想外だったこと: Running は process 起動を示すだけで、HTTP ready を保証しない
- Aspire 固有の価値: `WithReference` と `WaitFor` を分けて、前提Resourceの接続情報と「Healthyになるまで起動を待つ」依存関係をmodelへ明示し、Dashboard / CLI / tests へ同じ状態を伝えられる
- 標準技術で実現している部分: health endpoint、readiness check
- Docker Compose/Grafana等でも可能か: `depends_on.condition: service_healthy` で可能。今回も実際に12 service を起動
- 制約: startup 時の wait と、その後 resource 停止時の自動再起動は同じではない
- 再現手順: README の AppHost 起動後に config args を変更
- 公式情報: Docker Compose startup order、Aspire Dashboard
- 記事に採用するか: 採用

## 5. OpenTelemetry と Dashboard

- 仮説: OpenTelemetry を各言語に入れれば、Aspire Dashboard は .NET 専用ではなく複数言語を表示できる
- 期待した結果: 1 trace ID で全言語と DB / cache operation が繋がる
- 検証手順: Node / .NET / Python / Go / PHP を OTLP で計装し、固定 `traceparent` を入口に渡した
- 実行コマンド: frontend `/checkout/order`、`aspire otel traces --trace-id`、`aspire otel logs`
- 実際の結果: Node.js、ASP.NET Core、Python、PostgreSQL、Go、Redis は Dashboard の同一 trace に入った。PHP は Collector に同じ trace の server span を送り、response の trace ID も一致した
- 証拠: trace `bbbb...`、PHP collector log / `ResourceSpans`
- 成功または失敗: 言語横断 trace は成功。PHP の Dashboard 直送は別 Collector 経由
- 予想外だったこと: JavaScript SDK は同じ release 群でも metric / log package と auto instrumentation の peer dependency 世代を揃える必要があった。PHP gRPC extension の build cost が高く、HTTP/protobuf + Collector に切り替えた
- Aspire 固有の価値: Dashboard への endpoint / TLS / header injection、Resource と trace の関連表示
- 標準技術で実現している部分: 全 telemetry は OpenTelemetry SDK / W3C Trace Context / OTLP
- Docker Compose/Grafana等でも可能か: Compose では Collector -> Tempo / Loki / Prometheus を検証し、同じ trace / logs / metrics を取得
- 制約: Aspire Dashboard に telemetry が見えることは automatic instrumentation を意味しない。各 SDK と package が必要
- 再現手順: 各 service の `requirements.txt`、package.json、go.mod、composer.json
- 公式情報: OpenTelemetry language status、各 exporter docs
- 記事に採用するか: 中心的に採用

## 6. Grafana 系との比較

- 仮説: Aspire Dashboard はローカルでOTelを確認できるようにするまでの作業量がGrafana一式より少なく、本番ではdurable backendが必要
- 期待した結果: 用途別の差が出る。単純な優劣にはしない
- 検証手順: 12-service Podman Compose に Collector、Prometheus、Grafana、Loki、Tempo を定義
- 実行コマンド: `podman compose up -d`、frontend request、Tempo / Prometheus / Loki / Grafana API query
- 実際の結果: すべて healthy または running。Tempo 5 batches、Prometheus 25 metric names、Loki same-trace logs、Grafana 3 data sources を確認。公式情報では Dashboard の AppHost mode は `Run` persistence を既定にし、最大10件の unpinned run を SQLite で保持する
- 構築量の比較: Aspire Dashboard は AppHost から自動起動し observability 専用 container 0、viewer 専用設定 file 0。Grafana 系は observability 5 container と5設定 file を要した
- 日常起動: `dev.ps1` で Dashboard URL が表示され、frontend は19.2秒で Healthy。Compose は secret生成、5 app image build、12 service起動、OTLP / datasource接続確認が必要
- 証拠: `docs/execution-log.md`「Docker Compose / Grafana」
- 成功または失敗: 開発用 stack は成功
- 予想外だったこと: `podman-compose` は Docker Compose spec の多くを処理したが、Docker Engine 上の公式 Docker Compose 実行ではない
- Aspire 固有の価値: Dashboard と Resource lifecycle / command / test model が統合される
- 標準技術で実現している部分: Collector、OTLP、Prometheus scrape、Tempo、Loki、Grafana
- Docker Compose/Grafana等でも可能か: 可能。設定ファイル数と container 数は増える
- 制約: この検証は anonymous Grafana と local storage。Aspire Dashboard の local SQLite persistence も production auth、HA、Alertmanager、backup を提供しない。本番の Azure Monitor 送信は未実行
- 再現手順: `compose/compose.yaml`、`compose/setup-secrets.ps1`
- 公式情報: Aspire telemetry after deployment、Azure Monitor / Application Insights、Prometheus overview、Loki storage、Tempo configuration、Grafana OTel LGTM
- 記事に採用するか: 採用

## 7. Resource Commands

- 仮説: Database seed / cache clear / sample request を Dashboard と CLI の両方から操作できる
- 期待した結果: command が列挙され、same action を CLI で実行、unauthorized direct request は拒否される
- 検証手順: `WithHttpCommand` と Secret Parameter、idempotent seed、限定 prefix cache delete、sample request
- 実行コマンド: `aspire resource ...`
- 実際の結果: seed 3件、cache delete 7件、sample full request が成功。header なしは 401
- 証拠: execution log
- 成功または失敗: 成功
- 予想外だったこと: Project AppHost では Aspire secret file の自動 load が file-based run と違い、generated Secret Parameter に変更した
- Aspire 固有の価値: Dashboard / CLI / MCP の共通 command 一覧
- 標準技術で実現している部分: HTTP POST / GET endpoint、shared secret validation、idempotency
- Docker Compose/Grafana等でも可能か: `docker compose exec` や API endpoint を作れば可能だが、command metadata は別途必要
- 制約: command endpoint の安全性はアプリ側の auth に依存
- 再現手順: README Resource Commands
- 公式情報: Custom HTTP commands
- 記事に採用するか: 採用

## 8. Aspire CLI

- 仮説: CLI から run / resource / logs / telemetry / command / publish / MCP を一貫操作できる
- 期待した結果: 各 operation の `--help` と実行結果が対応する
- 検証手順: stable 17 CLI で run、ps、wait、describe、logs、otel、resource、mcp、publish
- 実行コマンド: `aspire --help` と各 `--help`
- 実際の結果: すべて実行できた。`aspire mcp` は Deprecated、`aspire agent mcp` が現在の server 起動
- 証拠: execution log
- 成功または失敗: 成功
- 予想外だったこと: `aspire mcp tools/call` は resource MCP 用として残る一方、Observability MCP 起動は `agent mcp`
- Aspire 固有の価値: Resource、telemetry、command、docs を1 CLI の model で扱う
- 標準技術で実現している部分: stdout/stderr、OTLP、JSON-RPC MCP
- Docker Compose/Grafana等でも可能か: `docker compose`、`curl`、Grafana API の組み合わせで可能
- 制約: CLI version と package version は一致させる必要があり、preview / daily は挙動が変わる
- 再現手順: README
- 公式情報: Aspire CLI help / Aspire MCP server
- 記事に採用するか: 採用

## 9. Aspire MCP server

- 仮説: MCP は source code の推測を runtime evidence へ置き換えられる
- 期待した結果: Resource、console logs、structured logs、traces、commands が取得でき、障害原因を識別できる
- 検証手順: `aspire agent mcp` を STDIO child process として initialize、tools/list、tools/call。Python 500 と PostgreSQL stop を注入
- 実行コマンド: `python scripts/mcp-probe.py`
- 実際の結果: 15 core tools と 9 PostgreSQL Resource tools を列挙。Python 500 trace / `hasError`、PostgreSQL Exited、MCP command 502 failure を取得
- 証拠: MCP tool name と response の要約は execution log
- 成功または失敗: MCP data access は成功
- 予想外だったこと: MCP は magic diagnosis ではなく、agent が query すべき tool を選ぶ必要がある。console log には絶対 path が含まれ得る
- Aspire 固有の価値: runtime graph と Dashboard telemetry を AI tool として公開
- 標準技術で実現している部分: MCP JSON-RPC、STDIO、OTLP data
- Docker Compose/Grafana等でも可能か: Grafana API や log API を tool 化すれば可能
- 制約: STDIO に network listener がないことは source / file system / env value へのアクセス禁止や AI provider の data policy を保証しない。output log 自体も機密を含み得る
- 再現手順: `scripts/mcp-probe.py`
- 公式情報: Aspire MCP server
- 記事に採用するか: 採用。ただし GitHub Copilot 3 条件の比較は未検証

## 10. PostgreSQL Resource MCP

- 仮説: Resource MCP により DB schema と read-only query を agent から確認できる
- 期待した結果: schema / object / input schema が CLI と Aspire MCP の双方に現れる
- 検証手順: `database.WithPostgresMcp()`、`aspire mcp tools`、`aspire mcp call`
- 実行コマンド: list_schemas、list_objects、execute_sql `SELECT COUNT(*)`
- 実際の結果: 成功。public schema の request_records を読めた
- 証拠: MCP tools list と SELECT result
- 成功または失敗: read-only operation は成功
- 予想外だったこと: `execute_sql` schema は「any SQL」で、MCP layer 自体は destructive SQL を制限しない
- Aspire 固有の価値: resource-specific tool の discovery / proxy
- 標準技術で実現している部分: PostgreSQL MCP container、MCP transport、SQL
- Docker Compose/Grafana等でも可能か: 可能。MCP server を別 container として起動すれば同じ
- 制約: `WithPostgresMcp` は Experimental、`ASPIREPOSTGRES001` suppress が必要。実 DB では read-only role / DB 分離 / allowlist が必要
- 再現手順: README PostgreSQL Resource MCP
- 公式情報: Resource MCP servers
- 記事に採用するか: Experimental 注記付きで採用

## 11. 統合テスト

- 仮説: application model から動的 endpoint を得て、全 flow と dependency outage をテストできる
- 期待した結果: healthy 待機、success path、Redis stopped 時の failure、再起動 recovery、cleanup
- 検証手順: `DistributedApplicationTestingBuilder`、`CreateHttpClient`、`ResourceCommands`
- 実行コマンド: `dotnet test`
- 実際の結果: 1 test、1m31s、合格。誤った expected OK では BadGateway として1 test が失敗
- 証拠: execution log
- 成功または失敗: 成功
- 予想外だったこと: PostgreSQL volume を共有すると project migration 後に generated password と data directory が不一致になったため、test は `UseVolumes=false`
- Aspire 固有の価値: AppHost graph と test が同じ resource model / health / dynamic endpoint を使う
- 標準技術で実現している部分: test framework、HTTP assertion、container lifecycle
- Docker Compose/Grafana等でも可能か: Compose + script / testcontainers でも可能
- 制約: full 5-language startup は1分以上。小さな unit test との使い分けが必要
- 再現手順: `tests/IntegrationTests`
- 公式情報: Aspire Testing
- 記事に採用するか: 採用

## 12. Publish と Deploy

- 仮説: AppHost model から Compose 成果物を生成できるが、deploy 先固有制約は残る
- 期待した結果: compose yaml と env を local に生成
- 検証手順: `AddDockerComposeEnvironment`、`aspire publish --list-steps`、publish
- 実行コマンド: `aspire publish --output-path publish-output`
- 実際の結果: 9/9 steps 成功。`docker-compose.yaml` と `.env` を生成。host bind mount は placeholder warning
- 証拠: generated `.env` keys（値は mask）、compose services
- 成功または失敗: publish は成功
- 予想外だったこと: `.env` には実値の secret parameter が入り得るため、output をそのまま commit / 共有できない
- Aspire 固有の価値: same model から image / env / dependencies の生成
- 標準技術で実現している部分: generated Docker Compose、container registry / `.env`
- Docker Compose/Grafana等でも可能か: generated output 自体が Compose
- 制約: Azure / AWS / Kubernetes へ同じ保証で deploy できるとは限らない。有料 deploy と認証付き push は未実行
- 再現手順: README Publish
- 公式情報: Deploy to Docker Compose
- 記事に採用するか: 採用

## 最終判断

## ローカル開発準備

- 仮説: Aspire の価値は feature だけでなく、複数言語の local onboarding を再現可能にできるかにも依存する
- 期待した結果: SDK、runtime、package manager、secret、lint / test の手順を数個の script に集約できる
- 検証手順: `bootstrap.ps1`、`dev.ps1`、`check.ps1`、`global.json` を追加
- 実行コマンド: `powershell -File scripts/bootstrap.ps1`、`check.ps1`、`check.ps1 -Integration`
- 実際の結果: host に必要な tool を .NET / Aspire / Node / Python / Podman に限定し、Go / PHP は digest 固定 container へ閉じ込めた
- 証拠: `samples/aspire-polyglot/scripts/` と `README.md`
- 成功または失敗: setup script の整備は成功
- 予想外だったこと: C# AppHost への採用費用は application code ではなく、.NET SDK と Aspire CLI の導入・version managementとして現れる
- Aspire 固有の価値: dev script 1 回で Dashboard、resource graph、dependency、telemetry endpoint を起動できる
- 標準技術で実現している部分: package restore、venv、npm ci、container build、Compose secret
- Docker Compose/Grafana等でも可能か: bootstrap と check script は Compose だけでも作れる
- 制約: C# AppHost を選ぶチームには .NET SDK が必要。TypeScript AppHostでこの費用がどこまで減るかは未検証
- 再現手順: `samples/aspire-polyglot/README.md`
- 公式情報: Aspire CLI / TypeScript AppHost / Languages & runtimes
- 記事に採用するか: 採用

## 最終判断（local development準備を含む）

非 .NET team でも有効な条件:

1. 複数 service と local dependency を毎日起動する
2. dynamic port や connection detail を各言語の shell script に散らしたくない
3. local OpenTelemetry を Resource lifecycle と一緒に見たい
4. full AppHost integration test を CI / dev で共有したい
5. AI agent へ runtime evidence を渡す value が、log / secret sharing の policy と合う
6. .NET SDK、Aspire CLI、各 runtime、container runtime の bootstrap を repository に固定できる

不要になりやすい条件:

1. Compose で既に十分な service model と onboarding を持つ
2. Grafana stack が本番含め整備済みで Dashboard の resource UI が不要
3. C# AppHost の保守要員を置けず、TypeScript AppHost の Integration coverage も未確認
4. MCP の Experimental Resource API や AI data policy を受け入れられない
