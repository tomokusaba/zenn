# Aspire language benchmark

Reproducible, polyglot load-test fixture for observing C# JIT, C# Native AOT,
Go, Java, PHP, and Python behind Aspire.

This README preserves the Runtime Async OFF 6-language baseline and documents
a later C#-only Runtime Async ON rerun under the same JMeter conditions. The
script executes every case one at a time. The numbers are observations from
one specific host, not a universal ranking of language performance. Every
service implements the same contract:

| Route | Behavior |
|---|---|
| `GET /` | Returns exactly the UTF-8 text `Hello World!` |
| `GET /health` | Readiness probe |
| `GET /db-read` | Runs `SELECT 'Hello World!'::text` against the same Aspire-provisioned PostgreSQL database and returns the result |

The load test measures `/` and `/db-read`; `/health` is used for startup and
readiness checks, not as a measured route.

## Pinned stable stack

The current evidence was recorded on 2026-12-29 with the stable versions below.
The exact image tags and dependency files remain the implementation source of
truth; the links identify the corresponding official release/download sources.

| Component | Version | Official source |
|---|---|---|
| .NET runtime / C# JIT | 11.0.1 | [.NET 11 release](https://github.com/dotnet/core/blob/main/release-notes/11.0/11.0.1/11.0.1.md) |
| .NET SDK / Native AOT compiler | 11.0.101 | [.NET 11 download](https://dotnet.microsoft.com/download/dotnet/11.0?WT.mc_id=DT-MVP-5004827) |
| C# Native AOT runtime dependencies | 11.0.1 | [.NET 11 release](https://github.com/dotnet/core/blob/main/release-notes/11.0/11.0.1/11.0.1.md) |
| PHP | 8.6.1 | [PHP 8.6.1 release](https://www.php.net/releases/8_6_1.php) |
| Python | 3.15.3 | [Python 3.15.3](https://www.python.org/downloads/release/python-3153/) |
| Go | 1.27.5 | [Go downloads](https://go.dev/dl/) |
| Java | Eclipse Temurin 27.0.1.1+4 | [Temurin 27.0.1.1+4 release](https://github.com/adoptium/temurin27-binaries/releases/tag/jdk-27.0.1.1%2B4) |
| JMeter | 5.6.3 | [Apache JMeter downloads](https://jmeter.apache.org/download_jmeter.cgi) |
| Aspire | 17.0.0 | [Aspire 17.0 release notes](https://aspire.dev/whats-new/aspire-17/) |
| Podman | 6.0.2 | [Podman v6.0.2 release](https://github.com/containers/podman/releases/tag/v6.0.2) |
| PostgreSQL | 19.0-bookworm | [PostgreSQL 19 release notes](https://www.postgresql.org/docs/release/19.0/) |

JMeter is supplied by the third-party
`docker.io/alpine/jmeter` image, pinned by digest in
`scripts/run-benchmark.ps1`. It is not an Apache-published container image.

## Prerequisites

* PowerShell 7 (`pwsh`)
* .NET 11.0.101 SDK, as pinned by `global.json`
* Aspire CLI 17.0.0
* Podman 6.0.2 with a running Linux machine
* Python 3 on the host for `scripts/summarize.py`

Application runtimes, PostgreSQL, JMeter, and dependency compilation run in
containers. PHP, Go, Java, Maven, and JMeter do not need to be installed
on the host.

## Start the environment

From the repository root:

```powershell
pwsh -File .\samples\aspire-language-benchmark\scripts\bootstrap.ps1
aspire run --project .\samples\aspire-language-benchmark\AppHost
```

Wait for all eight resources to report `Running`: six API containers,
PostgreSQL, and `benchmarkdb`. The host ports are 5101 (C# JIT), 5102 (PHP),
5103 (Python), 5104 (Go), 5105 (Java), and 5106 (C# Native AOT).

Verify the response contract and fixture structure:

```powershell
pwsh -File .\samples\aspire-language-benchmark\scripts\smoke.ps1
pwsh -File .\samples\aspire-language-benchmark\tests\validate-structure.ps1
```

## Run the benchmark

```powershell
pwsh -File .\samples\aspire-language-benchmark\scripts\run-benchmark.ps1 `
  -HostName 127.0.0.1 -Threads 20 -RampSeconds 5 `
  -DurationSeconds 30 -WarmupSeconds 10 -Repetitions 3
```

The script loops through languages, routes, phases, and repetitions in that
order. Each language/route case is tested one at a time. For every case, the
script executes one 10-second warm-up followed by three sequential 30-second
measured runs. Each table value is an aggregate of those three sequential
measured repetitions for its case. Within one measured run, JMeter uses 20
threads to send concurrent requests. The JMeter plan uses 20 threads, a
5-second ramp, keep-alive, a 5-second
connect timeout, a 30-second scheduler during measured runs, and an exact
`Hello World!` response assertion.

The pinned JMeter 5.6.3 container joins the selected application's network
namespace and targets `127.0.0.1:8080`. Published host-port forwarding is
therefore excluded from the measurement. The JMeter container is capped at
3 GiB RAM.

Each result directory preserves the test plan, parameters, command, host
metadata, pinned image metadata, JTL files, HTML reports, per-run `summary.*`,
and aggregate means. Treat captured container metadata as potentially
environment-specific diagnostic data and inspect it before sharing it.

## Runtime Async ON for the C# targets

The C# JIT and C# Native AOT projects are the only projects changed for the
Runtime Async experiment. Both `.csproj` files append the same compiler feature:

```xml
<Features>$(Features);runtime-async=on</Features>
```

The evaluated MSBuild `Features` property contains `runtime-async=on`. No
article or README text was used to change behavior, and the endpoint
implementations were not changed.

Build and generated-code checks recorded the following:

* JIT publish passed.
* Aspire rebuilt the Linux Native AOT image successfully. A local Windows Native
  AOT publish was blocked because the Visual Studio C++ tools are not installed.
* `BenchmarkEndpoints.DatabaseRead` carried MethodImpl `0x2000`
  (`Async=True`) in managed metadata.
* The JIT output and Native AOT managed input contained zero async state-machine
  types.
* The final Native AOT ELF does not retain the corresponding managed MethodImpl
  metadata. Its symbol evidence showed the method present and the
  compiler-generated state-machine name absent.
* Both updated images were running in Aspire. The smoke contracts for the two
  measured endpoints, `GET /` and `GET /db-read`, passed for C# JIT and C#
  Native AOT. `/health` is handled by the Aspire readiness health check.

The generated-code findings above were inspected during the experiment, but
their raw `Features`, MethodImpl, symbol, and state-machine inspection outputs
are not retained as separate files in the checked result directories.

## Controlled four-endpoint Runtime Async rerun

To keep OFF and ON distinct without switching a build argument between runs,
the comparison fixture provides four fixed Dockerfiles:

```text
comparison/csharp-off.Dockerfile
comparison/csharp-on.Dockerfile
comparison/csharp-aot-off.Dockerfile
comparison/csharp-aot-on.Dockerfile
```

Run all four endpoints on the same Aspire network:

```powershell
pwsh -File .\samples\aspire-language-benchmark\scripts\run-runtime-async-comparison.ps1
```

The four containers start together. Each route is tested one at a time with the
same JMeter image, 20 threads, 5-second ramp, 10-second warm-up, and three
30-second measured runs. The script uses the existing Aspire PostgreSQL,
network, OpenTelemetry environment, and Npgsql package state.

The controlled run `runtime-async-comparison-20261230-225252` measured:

| Endpoint | Route | req/s | ON minus OFF |
|---|---|---:|---:|
| C# JIT OFF / ON | `/` | 25,185.3276 / 26,739.5117 | +6.17% |
| C# JIT OFF / ON | `/db-read` | 17,232.9709 / 17,342.2973 | +0.63% |
| C# Native AOT OFF / ON | `/` | 26,514.9662 / 26,385.6962 | -0.49% |
| C# Native AOT OFF / ON | `/db-read` | 16,480.0919 / 16,908.1430 | +2.60% |

This fixture intentionally stays close to the earlier Aspire/Qiita measurement.
It does not recompile Npgsql from source; the separate
`samples/runtime-async-benchmark` fixture addresses the library-internal
Runtime Async boundary.

The official description of this preview feature is
[Runtime async](https://learn.microsoft.com/dotnet/csharp/asynchronous-programming/runtime-async?WT.mc_id=DT-MVP-5004827).
Microsoft's [.NET 11 announcement](https://devblogs.microsoft.com/dotnet/announcing-dotnet-11/?WT.mc_id=DT-MVP-5004827)
also explains that application code must separately opt in through
`runtime-async=on`; the runtime and base class libraries being built with
Runtime Async does not, by itself, prove that this application's methods use
the new compilation model.

## Current evidence, Runtime Async runs, and Java rerun

The historical Runtime Async OFF matrix remains preserved. The current
Runtime Async ON evidence is a C#-only rerun under the same JMeter conditions.

| Evidence | Scope | Use |
|---|---|---|
| `results/20261229-183338/aggregate.csv` | **Runtime Async OFF baseline.** C# JIT, C# Native AOT, Go, PHP, and Python at 3 repetitions; Java root is present with only 1 repetition and Java `db-read` is absent | Historical main run. **Do not use its Java row.** |
| `results/20261229-191833/aggregate.csv` | Java `/` and `/db-read`, each at 3 repetitions | Later Java-only rerun. Use these rows for Java. |
| `results/20261229-202917/aggregate.csv` | Final **Runtime Async ON** C# JIT and C# Native AOT run, 3 repetitions | Current C# measurement evidence. |

The Java portion of the main matrix was not used because it did not produce a
complete three-repetition result. Earlier Java database attempts also produced
transient HTTP 500 responses. Java was later rerun separately, with only Java
selected and without carrying those transient rows forward:

```powershell
pwsh -File .\samples\aspire-language-benchmark\scripts\run-benchmark.ps1 `
  -HostName 127.0.0.1 -Threads 20 -RampSeconds 5 `
  -DurationSeconds 30 -WarmupSeconds 10 -Repetitions 3 `
  -Languages java
```

The rerun is a separate repeatability check; it does not repair or merge with
the original run.
`20261229-173001`, `20261229-182334`, `20261229-155225`, and
`20261229-164108` are retained as historical runs only and are not current
documentation evidence. The failed `20261229-202807` and
`20261229-202815` directories also remain preserved; the default JMeter
entrypoint generated a 21.8-GB JVM heap and was OOM-killed. A temporary direct
entrypoint retry produced `20261229-202917`, after which the script was
restored. The run therefore preserves the same JMeter load arguments, but the
temporary container entrypoint used for the successful retry is not fully
reconstructible from the restored `run-benchmark.ps1` alone.

## Recorded results

The following is the single authoritative throughput table for this benchmark. It contains exactly one selected row for each runtime variant and route. C# uses the later C#-only Runtime Async ON selection `20261229-202917`; Java uses the later Java-only rerun `20261229-191833`; Go, PHP, and Python use the main six-language run `20261229-183338`. Every case was executed one at a time, and each table value aggregates three sequential measured repetitions for that case.

| Runtime | Route | Reps | Requests/s | Mean ms | p95 mean ms | Max ms | Errors |
|---|---|---:|---:|---:|---:|---:|---:|
| C# JIT, Runtime Async ON | `/` | 3 | 29,669.6407 | 0.470 | 2.000 | 66 | 0 (0.0%) |
| C# JIT, Runtime Async ON | `/db-read` | 3 | 18,809.1740 | 0.818 | 2.000 | 86 | 0 (0.0%) |
| C# Native AOT, Runtime Async ON | `/` | 3 | 26,971.1984 | 0.498 | 2.000 | 87 | 0 (0.0%) |
| C# Native AOT, Runtime Async ON | `/db-read` | 3 | 16,907.7974 | 0.907 | 2.000 | 95 | 0 (0.0%) |
| Go | `/` | 3 | 15,028.5775 | 0.753 | 2.000 | 827 | 0 (0.0%) |
| Go | `/db-read` | 3 | 12,578.6579 | 0.986 | 3.000 | 737 | 0 (0.0%) |
| Java, later rerun | `/` | 3 | 15,882.2811 | 0.729 | 2.000 | 722 | 0 (0.0%) |
| Java, later rerun | `/db-read` | 3 | 12,370.9773 | 1.063 | 3.000 | 817 | 0 (0.0%) |
| PHP | `/` | 3 | 4,447.9808 | 3.745 | 3.333 | 12,442 | **1 (0.0002%)** |
| PHP | `/db-read` | 3 | 182.2556 | 101.326 | 120.667 | 139 | 0 (0.0%) |
| Python | `/` | 3 | 1,331.6230 | 13.797 | 22.667 | 229 | 0 (0.0%) |
| Python | `/db-read` | 3 | 297.5244 | 62.434 | 147.667 | 328 | 0 (0.0%) |

The table reproduces the aggregate CSV fields `throughputMeanPerSecond`, `latencyMeanMs`, `latencyP95MeanMs`, and `latencyMaxMs`. The implementation calculates the arithmetic mean of the three per-repetition throughput values, the arithmetic mean of their mean and p95 latency values, the maximum of their latency maxima for `latencyMaxMs`, and the sum of their error counts. Errors are exact sample counts. Java was rerun later because the earlier main matrix did not produce a complete three-repetition Java result.

The PHP root-route error is retained: the aggregate records one failed sample during the three root repetitions. The failure mechanism is historical provenance and is not encoded in the aggregate CSV. The older incomplete Java rows, transient Java database errors, and preliminary C# result are not merged into this table. The failed `20261229-202807` and `20261229-202815` attempts remain preserved because the default JMeter entrypoint resulted in a 21.8 GB JVM heap and was OOM-killed; the successful C# run used a temporary direct entrypoint and the script was restored afterward.

For a small C#-specific ON/OFF view, compare the four OFF values from `183338` (JIT `/`: 13,689.9578; JIT `/db-read`: 9,824.9044; AOT `/`: 12,725.5169; AOT `/db-read`: 8,991.2650) with the corresponding four ON values above. This observation is not proof that Runtime Async always improves performance.

The generated Zenn article includes two PNG bar charts derived from this table, one for each route. Each bar is an aggregate of three sequential measured repetitions for a case executed one at a time.

## Dashboard evidence

![Aspire Resources view visibly showing the C# JIT and C# Native AOT targets running with the other resources](./images/aspire-resources.png)

![Aspire Traces view visibly including C# targets: AOT db-read traces correspond to the Runtime Async ON completion, while C# health traces remain after C# load traces aged out at the 100,000-trace cap](./images/aspire-traces.png)

Both screenshots visibly include C# targets. The refreshed Resources image
shows eight running resources. The AOT `/db-read` traces correspond to the
completed `20261229-202917` run. C# load traces were aged out by the
100,000-trace cap, while C# health traces remain. The Traces image therefore
does not show the complete C# load population and is not a substitute for the
JMeter JTL/HTML files, which remain the authoritative throughput and latency
evidence.

The PHP image loads the OpenTelemetry PECL extension and enables autoload, but
the bare `php -S` router has no corresponding SDK/auto-instrumentation package
and did not emit spans in this run. This is a PHP instrumentation limitation
for this fixture, not a statement that PHP cannot be instrumented.

## Reproducibility details and limitations

* All six applications share the same response and SQL text. Implementation
  details still differ: C# and Java use pooled database access, Go uses
  `pgxpool`, and PHP/Python open a connection per request in this fixture.
* The C# JIT and Native AOT targets use Kestrel; PHP uses the built-in
  development server; Python uses Uvicorn; Go uses `net/http`; Java uses
  `com.sun.net.httpserver.HttpServer` with eight workers.
* This is one Windows host with Podman VM overhead. CPU frequency, thermal
  state, background work, and other idle Aspire resources are not controlled.
* The matrix uses a fixed sequential run order. Each case is executed one at a
  time, and the run order is not randomized or interleaved.
* Three repetitions are descriptive evidence. No confidence intervals are
  claimed.
* JMeter latency and Aspire span duration measure different boundaries and
  must not be compared directly.
* PHP had one failed JMeter sample across its three root repetitions because
  connecting to `127.0.0.1:8080` timed out before an HTTP response arrived. It
  is reported above and must not be described as zero-error.
* Historical result directories are not interchangeable with the current
  `.NET 11` stack or evidence set.
* Runtime Async is a preview feature. The C# projects explicitly opt in with
  `<Features>$(Features);runtime-async=on</Features>`, but this fixture does not
  establish behavior or performance for every dependency or workload.
* The default JMeter entrypoint OOM-killed after generating a 21.8-GB JVM heap.
  The failed directories are retained, and the direct-entrypoint retry used
  for the successful run is a documented limitation rather than a hidden
  repair.
* The final Native AOT ELF lacks managed MethodImpl metadata. Its verification
  is based on symbol presence and state-machine-name absence, not on reading
  `MethodImpl 0x2000` from the final ELF.

Re-run the relevant matrix in a controlled environment and retain the
generated evidence before making another claim.

## Takeaway

The Runtime Async ON C# rerun (`202917`) recorded higher throughput and lower
mean latency than the OFF baseline (`183338`) on all four JIT/AOT × route
combinations. These remain observations from separated, non-randomized runs on
one uncontrolled host, not a universal language ranking or controlled proof of
Runtime Async performance gains. Treat the repository's generated evidence,
together with its documented limitations, as the result.
