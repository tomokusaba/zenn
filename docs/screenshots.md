# スクリーンショット撮影箇所

撮影時は、dashboard login token、password、API key、absolute path、localhost 以外の個人情報をマスクします。

## 1. Aspire Resources

- 画面: Aspire Dashboard > Resources
- 状態: 全 Resource が Running / Healthy
- 含める Resource: frontend、dotnet-api、python-api、go-api、php-legacy、postgres、polyglot、redis、otel-collector、polyglot-mcp
- 証明すること: .NET 以外も同じ Resource model と health UI で管理できる
- 推奨ファイル名: `images/aspire-polyglot-resources.png`

## 2. Distributed Trace

- 画面: Aspire Dashboard > Traces
- trace ID: 固定した検証 trace のうち secrets を含まないもの
- 含める span: frontend、dotnet-api、python-api、PostgreSQL、go-api、Redis
- 証明すること: OpenTelemetry によって複数言語と DB / cache operation が1 trace に入る
- 推奨ファイル名: `images/aspire-polyglot-trace.png`

## 2A. Dashboardのローカルrun履歴

- 画面: Aspire Dashboard > Recordings
- 状態: live runと過去runが並び、past runはread-only
- 証明すること: DashboardがSQLiteへResource snapshot / telemetryを保存し、AppHost停止後も開発用履歴を比較できる
- 注意: login token、resource property、log本文のsecretをマスクする
- 推奨ファイル名: `images/aspire-polyglot-recordings.png`

## 3. Python HTTP 500

- 画面: Aspire Dashboard > Traces > `GET /fail`
- 状態: Error
- 証明すること: Python 側の 500 と error span が Dashboard で特定できる
- 推奨ファイル名: `images/aspire-polyglot-python-500.png`

## 4. Health は失敗、state は Running

- 画面: Resources
- Resource: python-api
- 状態: State = Running、Health = Unhealthy
- 証明すること: process の Running と readiness の Healthy が別概念
- 推奨ファイル名: `images/aspire-polyglot-unhealthy.png`

## 5. PostgreSQL 停止

- 画面: Resources
- 状態: PostgreSQL = Exited / Unhealthy。dependent Resource の trace または log
- 証明すること: dependency stop を Resource state と関連 log で追跡できる
- 推奨ファイル名: `images/aspire-polyglot-postgres-stopped.png`

## 6. Resource Commands

- 画面: Resources > Actions
- command: Seed sample data、Clear sample cache keys、Send sample request
- 証明すること: Dashboard から metadata と confirmation / result を確認できる
- 推奨ファイル名: `images/aspire-polyglot-resource-commands.png`

## 7. Grafana Tempo

- 画面: `http://localhost:3000` > Explore > Tempo
- trace ID: Compose 実行で使用した固定 ID
- 証明すること: Collector から Tempo へ同じ多言語 trace が保存される
- 推奨ファイル名: `images/aspire-polyglot-grafana-tempo.png`

## 8. Prometheus Target / Metrics

- 画面: `http://localhost:9090/targets` と query
- query 例: `go_work_requests_total`
- 証明すること: Collector が Prometheus format を公開し、scrape target が up
- 推奨ファイル名: `images/aspire-polyglot-prometheus.png`

## 9. Loki Logs

- 画面: Grafana > Explore > Loki
- filter 例: `{service_name="python-api"}`
- 証明すること: structured log に同じ trace ID が入り、PHP service の structured log は無い
- 推奨ファイル名: `images/aspire-polyglot-loki.png`

## 10. MCP Tool Response

- 画面: GitHub Copilot / terminal の MCP response
- 含めるもの: 呼び出し tool name と要約だけ
- 除外するもの: dashboard login URL、OTLP header、absolute path、secret parameter
- 証明すること: source code だけでなく runtime Resource / trace を tool から取得した
- 推奨ファイル名: `images/aspire-polyglot-mcp.png`
