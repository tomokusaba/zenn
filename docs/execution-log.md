# 実行ログ

検証日: 2026-12-03

秘密値、access token、connection string の password、ローカルのユーザー名、絶対パスは出力しません。

## 環境と CLI

```text
$ aspire --version
13.6.0-preview.1.26418.3

$ aspire doctor
Aspire CLI 13.6 daily: out of date
Latest stable: 17.0.0
Podman 6.0.2: running
HTTPS development certificate: older / not trusted warning
```

```text
$ aspire update --self --channel stable --yes
Updated to 17.0.0

$ aspire doctor
Aspire CLI 17.0.0 stable
Podman 6.0.2 running
5 checks succeeded, 2 warnings, 0 failures
```

```text
$ python -m pip install --user podman-compose
Successfully installed podman-compose-1.6.0

$ podman compose version
podman-compose 1.6.0
podman 6.0.2
```

導入済み runtime:

```text
.NET SDK 11.0.100
Node.js 22.18.0
npm 11.10.0
Python 3.12.10
Docker CLI: missing
Go: host missing
PHP: host missing
```

## 公式 CLI help

```text
$ aspire agent mcp --help
Start the MCP server.
Options include --dashboard-url and --api-key.

$ aspire mcp --help
Deprecated. Use 'agent'.
Subcommands remain: tools, call.

$ aspire publish --help
Preview.
Options: --output-path, --environment, --list-steps.
```

## AppHost 基礎 Resource

```text
$ aspire new aspire-empty --language csharp --channel stable
Created C# AppHost with Aspire packages 17.0.0.
```

初期 AppHost で PostgreSQL と Redis を起動しました。

```text
$ aspire wait postgres --status Healthy
postgres is healthy. 18.8s

$ aspire wait redis --status Healthy
redis is healthy. 0.0s

$ aspire describe --format Json
postgres: Running / Healthy / tcp://localhost:<dynamic-port>
redis: Running / Healthy / rediss://localhost:<dynamic-port>
```

`POSTGRES_PASSWORD` と `REDIS_PASSWORD` の値は `describe` では `null` としてマスクされました。Resource の停止後、`aspire ps` は空になりました。

## Python / FastAPI

主要な失敗と修正:

1. `pyproject.toml` を lint 設定に使うと、Aspire の Python installer が project package と判断し、multiple top-level modules error になりました。
2. `pytest.ini` と `ruff.toml` に分離すると installer は成功しました。
3. `typing.NoReturn` を FastAPI response annotation に使うと Pydantic が失敗しました。
4. response annotation を `dict[str, str]` に変更すると起動しました。

最終コマンド:

```text
$ ruff check .
All checks passed!

$ ruff format --check .
3 files already formatted

$ pytest -q
3 passed
```

実行結果:

```text
GET /records/alpha -> {"key":"alpha","visits":1}
POST /faults/requests/true
GET /records/beta -> 503
GET /health -> {"status":"ok"}
GET /fail -> 500
```

固定 trace ID を渡した CLI 結果:

```text
trace: 11111111111111111111111111111111
FastAPI server span: 200
manual span: postgres.upsert_record
asyncpg spans: INSERT / SELECT
structured logs: record request completed / intentional Python API failure
```

## ASP.NET Core と多言語 trace

```text
$ dotnet format --verify-no-changes
$ dotnet build
Build succeeded, 0 warnings, 0 errors
```

固定 trace ID:

```text
33333333333333333333333333333333
frontend なし
dotnet-api checkout
  -> python-api
    -> PostgreSQL INSERT
  -> redis.increment
```

response:

```json
{"python":{"key":"order-1","visits":1},"cacheVisits":1}
```

## Node.js / TypeScript

初回 install では package の peer dependency が競合しました。

```text
@opentelemetry/api 1.10.0
@opentelemetry/auto-instrumentations-node 0.83.1
@opentelemetry/sdk-node 0.302.0
@opentelemetry/sdk-metrics 2.2.0
```

`sdk-metrics 2.2.0` は API `<1.10`、auto instrumentation は API `^1.10` を要求しました。SDK node と同じ generation の `sdk-metrics 3.1.2`、`sdk-logs 3.1.2` に揃えました。

最終:

```text
$ npm run typecheck
$ npm run build
$ npm test
2 tests passed
```

固定 trace ID:

```text
55555555555555555555555555555555
frontend -> dotnet-api -> python-api -> PostgreSQL
frontend structured log -> same trace ID
```

## Go

```text
base image:
golang:alpine resolved to Go 1.27.4
digest: 70bd7ddea8b6cbe5d6943cde279d6b67feb10cc924fb9100d1d8757c1575b280
```

```text
$ gofmt
$ go test ./...
ok
$ go build ./...
```

初回は Go service が HTTP と Redis を処理しても trace が Dashboard に出ませんでした。container Resource に `OTEL_*` が自動注入されなかったため、`.WithOtlpExporter()` を追加すると、Go server span と `go.redis.increment` が同じ trace に入りました。

## PHP

```text
PHP 8.5.13
Composer 2.11.3
open-telemetry/sdk 1.18.0
open-telemetry/exporter-otlp 1.6.0
```

gRPC extension の PECL build は `zconf.h` で一度失敗し、`zlib1g-dev` 追加後も30分超で終わらなかったため停止しました。公式 HTTP/protobuf exporter と OpenTelemetry Collector に切り替えました。

```text
$ php -l
3 files: no syntax errors

$ phpunit
1 test, 3 assertions passed
```

PHP は trace と metric を Collector へ送り、structured logs は意図的に `OTEL_LOGS_EXPORTER=none` にしました。

## 5 言語の end-to-end

trace ID:

```text
bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb
```

Dashboard trace:

```text
frontend -> dotnet-api -> python-api -> PostgreSQL
          -> dotnet-api -> go-api -> Redis
          -> dotnet-api -> PHP client span
```

PHP server span は Dashboard 直送ではなく Collector console に入り、同じ trace ID を確認しました。PHP structured log は Dashboard / Loki に存在しません。

## Health / 障害

```text
Redis wrong endpoint -> .NET API 500
Python request fault -> 503
Python health during request fault -> 200
Python /fail -> 500
Trace context drop -> Python span が元 trace から分離
PostgreSQL stop -> Python request 500
PostgreSQL start -> healthy / request recovered
Redis stop -> frontend 502
Redis start -> request recovered
Python health fault -> state Running / healthStatus Unhealthy / health 503
```

`WaitForDependencies=false` と `ExplicitPostgresStart=true`:

```text
postgres: NotStarted
python-api process: Running
python-api health: Unhealthy
Uvicorn log: Waiting for application startup
```

通常設定では Python の console log に `Waiting for resource 'polyglot' to become healthy` が入りました。

## Resource Commands

```text
seed -> {"seeded":3}
cache-clear -> {"deleted":7}
sample request -> full polyglot JSON
direct command endpoint without secret -> 401
```

Dashboard と CLI は同じ command ID を表示し、CLI から実行できました。

## Aspire MCP / Resource MCP

STDIO MCP で確認した tool:

```text
list_resources
wait_for_resources
list_console_logs
execute_resource_command
list_structured_logs
list_traces
list_trace_structured_logs
select_apphost
list_apphosts
list_integrations
doctor
refresh_tools
list_docs
search_docs
get_doc
```

加えて、PostgreSQL Resource MCP の 9 tools が proxy されました。

Resource command を MCP から実行:

```text
Command executed successfully on resource frontend.
response: full polyglot JSON
```

Python 500:

```text
MCP list_traces -> trace ID matched, GET /fail, hasError=true
```

PostgreSQL stop:

```text
MCP list_resources -> postgres state Exited
MCP execute_resource_command -> BadGateway / isError=true
```

Resource MCP read-only:

```text
list_schemas -> information_schema, pg_catalog, pg_toast, public
list_objects(public, table) -> request_records
execute_sql SELECT COUNT(*) -> row_count 0
```

`execute_sql` の schema は「any SQL query」を許可していたため、UPDATE / DELETE / DROP は実行せず、read-only role と tool 制限が必要と判断しました。

## Aspire integration test

```text
$ dotnet test
Passed: 1
Failed: 0
Duration: 1m31s
```

意図的な誤 assert:

```text
Expected: OK
Actual: BadGateway
Failed: 1
```

修正後:

```text
Passed: 1
Failed: 0
```

終了後:

```text
aspire ps -> []
podman ps -> []
```

## Docker Compose / Grafana

```text
$ podman compose config -> success
$ podman compose build -> 5 app images built
$ podman compose up -d -> 12 containers
PostgreSQL / Redis: healthy
Python / Go / PHP / .NET / frontend: healthy
```

frontend の host port は `33853`、再作成後 `41861` と変化しました。

fixed trace:

```text
eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee
```

結果:

```text
Tempo: 5 resource batches
Prometheus: target up / 25 metric names
  go_work_requests_total
  php_legacy_requests_total
  python_data_requests_total
Loki: logs with the same trace ID for frontend, dotnet-api, python-api, go-api
Grafana: Prometheus / Tempo / Loki data sources provisioned
```

Redis stop:

```text
frontend -> 502
```

Redis start 後:

```text
full response -> 200
```

cleanup:

```text
podman compose down -v
12 containers / network / postgres volume removed
```

## Publish

```text
$ aspire publish --list-steps
publish-compose
validate-javascript-dockerfile-run-script-frontend
validate-python-dockerfile-entrypoint-python-api
publish

$ aspire publish --output-path samples/aspire-polyglot/publish-output
9/9 steps succeeded
generated:
  docker-compose.yaml
  .env
```

警告:

```text
otel-collector bind mount source is host-specific
replaced with OTEL_COLLECTOR_BINDMOUNT_0
```

## ローカル開発準備の再検証

```text
$ powershell -File scripts/bootstrap.ps1 -SkipComposer
.NET 11.0.100
Aspire CLI 17.0.0
Node.js 22.18.0
npm 11.10.0
Python 3.12.10
Podman 6.0.2
dotnet restore: success
npm ci: success
Python requirements install: success
podman-compose 1.6.0: success
Compose secrets: generated without outputting values
Local development is ready.
```

初回実行ではWindows固有の失敗を2件確認しました。

1. `Set-StrictMode`が`npm.ps1`へ伝播し、`MyInvocation.Statement`参照で失敗した
2. `podman-compose`のuser script pathが`...\Python\Scripts`ではなく`...\Python\Python312\Scripts`だった

修正:

```text
npm -> npm.cmd
Python user scripts -> sysconfig.get_path('scripts', scheme='nt_user')
```

軽量チェック:

```text
$ powershell -File scripts/check.ps1
.NET format/build: success
TypeScript typecheck/build/test: 2 passed
Python ruff/format/pytest: 3 passed
Go gofmt/test/build in container: passed
PHP lint/PHPUnit in container: 1 test, 3 assertions passed
Compose config: parsed successfully
Integration test: skipped because -Integration was not supplied
```

日常起動:

```text
$ powershell -File scripts/dev.ps1
frontend became Healthy in 19.2s
aspire stop completed normally
```

`aspire stop`を別terminalから実行したとき、foregroundの`aspire run` processは停止後にexit code 1を返しました。Dashboard、Resource、containerの停止自体は正常に完了し、実行時Resourceの残存はありません。
