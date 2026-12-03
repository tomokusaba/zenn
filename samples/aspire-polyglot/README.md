# Aspire Polyglot Verification

.NET 以外の言語から Aspire を利用したときの Resource 管理、Service Discovery、OpenTelemetry、MCP、統合テストを再現する検証用リポジトリです。

```mermaid
flowchart LR
    A[TypeScript / Node.js] --> B[ASP.NET Core]
    B --> C[Python / FastAPI]
    C --> D[(PostgreSQL)]
    B --> E[Go API] --> F[(Redis)]
    B --> F
    B --> G[PHP legacy]
```

## 検証済み環境

- Aspire CLI 17.0.0
- .NET SDK 11.0.100 / API target `net10.0`
- Node.js 22.18.0
- Python 3.12.10
- Podman 6.0.2
- Podman Compose 1.6.0
- Go / PHP はホストに入れず、公式 digest 固定コンテナー内で実行

Windows PowerShell を想定します。

## ローカル開発の準備

この検証では、ホストに必要な開発ツールを最小限にしています。

| ツール | 用途 | ホストに必要か |
| --- | --- | --- |
| .NET SDK 11.0.100 | C# AppHost と ASP.NET Core API | 必要 |
| Aspire CLI 17.0.0 | AppHost、Dashboard、CLI、MCP | 必要 |
| Node.js 22 / npm | TypeScript frontend | 必要 |
| Python 3.12 | FastAPI と pytest / ruff | 必要 |
| Podman | Go / PHP の build、PostgreSQL、Redis | 必要 |
| Go | Go の format / test / build | 不要。digest 固定コンテナーで実行 |
| PHP / Composer | PHP の lint / test、依存解決 | 不要。Composer / PHP イメージで実行 |

`global.json` で .NET SDK を `11.0.100` に固定しています。初回だけ、依存関係、Python `.venv`、Compose secretをまとめて準備します。

```powershell
powershell -File .\scripts\bootstrap.ps1
```

このscriptは、必要コマンドの存在確認、`dotnet restore`、`npm ci`、Python依存のinstall、Podman Compose provider、Composer依存のcontainer install、Compose secret生成まで行います。既にローカルのPHP依存を準備済みなら、`-SkipComposer`を付けられます。

## 日常の開発サイクル

開発用AppHostは1コマンドで起動します。既定では古いvolume passwordとの競合を避けるため、永続volumeを使いません。

```powershell
powershell -File .\scripts\dev.ps1
```

`dev.ps1`はPostgreSQLとRedisに一時volumeを使います。これにより、AppHostが起動ごとに生成する開発用passwordと旧volumeが競合することを避けます。DashboardのSQLite run historyは別途ローカル保存されます。

AppHostはResource間のdependencyも定義します。たとえばPython APIはPostgreSQL databaseへのReferenceを持ち、databaseがHealthyになるまで起動を待ちます。

```csharp
pythonApi
    .WithReference(database)
    .WaitFor(database);
```

接続情報は`WithReference`、起動順序は`WaitFor`が担当します。両者は同じ処理ではありません。

停止は通常の`Ctrl+C`、または別terminalから次のコマンドです。

```powershell
aspire stop --apphost .\AppHost\AspirePolyglot.AppHost.csproj
```

変更後の軽量チェックは次の1コマンドです。AppHostを起動しないため、各言語のformat / build / unit testとCompose構文確認だけを実行します。

```powershell
powershell -File .\scripts\check.ps1
```

AppHost全体とResource cleanupまで確認する場合は、明示的にintegration testを追加します。

```powershell
powershell -File .\scripts\check.ps1 -Integration
```

## Aspire AppHost

`bootstrap.ps1`を使わない場合だけ、最初に依存を復元します。

```powershell
aspire restore --apphost .\AppHost\AspirePolyglot.AppHost.csproj
dotnet restore .\tests\IntegrationTests\AspirePolyglot.IntegrationTests.csproj
```

共有の PostgreSQL volume と旧 password の不一致を避ける再現手順として、永続 volume を無効化して起動します。

```powershell
aspire run `
  --apphost .\AppHost\AspirePolyglot.AppHost.csproj `
  -- UseVolumes=false
```

起動後の動的 endpoint は CLI で取得します。

```powershell
aspire wait frontend --status Healthy
aspire describe frontend --format Json
```

`frontend` の `http` endpoint から、全言語を通る要求を実行します。

```powershell
Invoke-RestMethod "http://localhost:<frontend-port>/checkout/example"
```

停止と後片付けは次のコマンドです。

```powershell
aspire stop --apphost .\AppHost\AspirePolyglot.AppHost.csproj
```

## Resource Commands

Dashboard にも同名が表示されます。

```powershell
aspire resource dotnet-api "dotnet-api-http-http-post-/commands/seed"
aspire resource dotnet-api "dotnet-api-http-http-post-/commands/cache-clear"
aspire resource frontend "frontend-http-http-get-/checkout/resource-command"
```

`seed` と `cache clear` は AppHost が起動ごとに生成する Secret Parameter を HTTP header へ渡し、サービス側で照合します。秘密値は CLI 出力やログに表示しません。

## PostgreSQL Resource MCP

PostgreSQL MCP Integration は **Experimental** です。書き込みを伴う検証は行いません。

```powershell
aspire mcp tools --format Json
aspire mcp call polyglot-mcp list_schemas --input '{}'
aspire mcp call polyglot-mcp list_objects `
  --input '{"schema_name":"public","object_type":"table"}'
aspire mcp call polyglot-mcp execute_sql `
  --input '{"sql":"SELECT COUNT(*) AS row_count FROM request_records"}'
```

`execute_sql` は任意 SQL を受け取る schema を公開します。実運用では read-only role、専用 DB、`ExcludeFromMcp`、tool の許可制御を検討してください。

Aspire の Observability MCP を STDIO で列挙・呼び出す再現用 probe は次のコマンドです。

```powershell
python .\scripts\mcp-probe.py
```

## 統合テスト

Aspire AppHost をテスト内で起動し、正常系、動的 endpoint、Redis 停止時の 502、再起動後の復旧、終了時の Resource cleanup を確認します。

```powershell
dotnet test .\tests\IntegrationTests\AspirePolyglot.IntegrationTests.csproj
```

Redis 停止を検出する assert を一時的に誤らせて実行すると、期待どおり `BadGateway` と `OK` の差分で失敗することも検証済みです。

## 各言語の検証

個別コマンドは`check.ps1`へ集約しました。GoとPHPはdigest固定コンテナー内で実行するため、ホストへのGo / PHP installは不要です。

## Docker Compose / Grafana 系

### 開発用DB / cacheの手軽さ

AppHostでは、Hosting Integrationの既定imageとdevelopment設定を利用できます。

```csharp
var postgres = builder.AddPostgres("postgres");
var database = postgres.AddDatabase("polyglot");
var cache = builder.AddRedis("redis");
```

Composeでは同じ目的のために、image、environment、secret、volume、healthcheckをYAMLで明示します。AppHostは初回記述が短く、Composeは設定を1つのYAMLで一覧できる点が強みです。

`Aspire Dashboard`とGrafana系のローカル初動を比較する場合、前提を揃えてください。

| 観点 | Aspire Dashboard | Grafana系 |
| --- | --- | --- |
| observability container | AppHostがDashboardを自動起動。追加0 | Collector、Prometheus、Loki、Tempo、Grafanaの5 |
| 設定 | viewer用YAML 0 | Compose用設定5 file |
| 起動 | `dev.ps1` | secret生成 + Compose build / up |
| trace / logs / metrics | 同じDashboard | Tempo / Loki / Prometheus / Grafana |

ローカルでOTelを見るだけならDashboardが短い経路です。長期保存、独自Dashboard、alertingを含むbackend評価ではGrafana系を使います。

初回だけ secret file を生成します。値は出力せず、`compose/secrets/` は gitignore されます。

```powershell
& .\compose\setup-secrets.ps1
```

`podman-compose` を使って構成を検証します。これは Docker Engine 上の Docker Compose ではなく、Podman 互換実行です。

```powershell
podman compose -f .\compose\compose.yaml config
podman compose -f .\compose\compose.yaml up -d
podman compose -f .\compose\compose.yaml ps
```

公開先:

- frontend: `podman port aspire-polyglot_frontend_1 8080/tcp`
- Grafana: `http://localhost:3000`
- Prometheus: `http://localhost:9090`
- Loki: `http://localhost:3100`
- Tempo: `http://localhost:3200`

停止時は secret file を除いた volume と network も削除します。

```powershell
podman compose -f .\compose\compose.yaml down -v
```

## Publish

有料クラウドへはデプロイせず、Docker Compose 用のローカル成果物だけ生成します。

```powershell
aspire publish `
  --apphost .\AppHost\AspirePolyglot.AppHost.csproj `
  --output-path .\publish-output
```

生成物は `docker-compose.yaml` と `.env` です。`.env` は秘密値を含み得るため、gitignore されています。
