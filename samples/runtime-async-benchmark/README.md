# .NET 11 Runtime Async Minimal API Benchmark

Reproducible benchmark comparing .NET 11 C# Minimal API with Runtime Async **OFF** (`<UseRuntimeAsync>false</UseRuntimeAsync>`) and **ON** (`<Features>$(Features);runtime-async=on</Features>`) using identical application source code.

The asynchronous workloads live in the separate `BenchmarkWorkloads` class
library. Both the API project and this library receive the same
`RuntimeAsyncMode`, and `metadata-check.txt` verifies that the library changes
from seven compiler-generated state-machine types to seven Runtime Async methods.

To avoid benchmarking only the caller side of the database path, the Dockerfile
also clones Npgsql 10.0.0 at pinned commit
`a18021849f244716d3b68eefd705677f131f9ace`, builds `src/Npgsql/Npgsql.csproj`
for `net11.0` with the same `RuntimeAsyncMode`, and replaces the NuGet DLL in
the final API image. Metadata verification shows:

| Assembly | OFF state-machine candidates / Runtime Async methods | ON state-machine candidates / Runtime Async methods |
|---|---:|---:|
| `BenchmarkWorkloads.dll` | 7 / 0 | 0 / 7 |
| `Npgsql.dll` | 270 / 0 | 85 / 239 |

The state-machine column is a name-based heuristic (`d__` in the generated
metadata name), not a proof that every counted type is semantically identical.
The Runtime Async method column comes from the `MethodImpl` async bit (`0x2000`).

## Endpoints

| Route | Pattern |
|---|---|
| `GET /` | Minimal synchronous baseline returning `Hello World!` |
| `GET /file-read` | Asynchronous file read via `File.ReadAllTextAsync` |
| `GET /async-fastpath` | 16-iteration loop awaiting synchronously completing `Task.FromResult` |
| `GET /async-suspend` | 8-level recursive async call chain with `await Task.Yield()` |
| `GET /db-read` | Single PostgreSQL 19 query via `NpgsqlDataSource` |
| `GET /db-multi` | 5 sequential PostgreSQL 19 queries via `NpgsqlDataSource` |
| `GET /health` | Readiness probe |

## Prerequisites

- PowerShell 7 (`pwsh`)
- Podman 6.x with a running Linux machine
- Python 3 (for `scripts/summarize.py`)

## Run

From the repository root:

```powershell
pwsh -File .\samples\runtime-async-benchmark\scripts\run-benchmark.ps1 `
  -Threads 20 -RampSeconds 3 -DurationSeconds 15 -WarmupSeconds 5 -Repetitions 3
```

The script builds both `localhost/ra-bench-off:latest` and
`localhost/ra-bench-on:latest` from the same `src/`, extracts
`BenchmarkApi.dll`, `BenchmarkWorkloads.dll`, and `Npgsql.dll` for metadata
inspection, starts a dedicated PostgreSQL 19 container, warms up each route,
and measures OFF and ON in alternating order across 3 repetitions.
