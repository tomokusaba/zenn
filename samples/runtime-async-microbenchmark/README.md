# Runtime Async microbenchmark

This fixture compares two executables compiled from the same C# source:

- `LegacyMicrobenchmark`: `<UseRuntimeAsync>false</UseRuntimeAsync>`
- `RuntimeAsyncMicrobenchmark`: `<Features>$(Features);runtime-async=on</Features>`

Each executable measures synchronous and asynchronous method-level workloads:

| Case | Shape |
|---|---|
| `synchronous-baseline` | Synchronous method loop |
| `async-no-suspension` | `async Task<T>` that completes without suspension |
| `completed-task` | `Task.FromResult` await |
| `completed-value-task` | Completed `ValueTask<T>` await |
| `task-yield` | `Task.Yield()` suspension |
| `thread-pool` | `Task.Run` continuation |
| `task-completion-source` | ThreadPool-completed `TaskCompletionSource<T>` |
| `async-chain` | Three-level `ValueTask<T>` chain with one `Task.Yield()` |

Run:

```powershell
pwsh -File .\samples\runtime-async-microbenchmark\scripts\run-benchmark.ps1
```

The script builds separate executables, verifies managed metadata, then runs
Legacy → Runtime Async followed by Runtime Async → Legacy. Raw process output,
per-repetition CSV, aggregate mean/median, and OFF/ON comparisons are saved
under `results/<timestamp>/`.

Latest evidence: `results/20261231-084645/`

| Case | Legacy ns/op | Runtime Async ns/op | Mean time ratio | Legacy B/op | Runtime Async B/op |
|---|---:|---:|---:|---:|---:|
| Synchronous baseline | 0.3606 | 0.3912 | 0.92x | 0 | 0 |
| Async without suspension | 8.8668 | 0.4940 | 17.95x | 72 | 0 |
| Completed `Task<T>` | 5.5458 | 0.3627 | 15.29x | 72 | 0 |
| Completed `ValueTask<T>` | 0.9792 | 0.3706 | 2.64x | 0 | 0 |
| `Task.Yield()` | 276.8540 | 280.3012 | 0.99x | ~0 | ~0 |
| ThreadPool continuation | 376.0242 | 323.9311 | 1.16x | 232.0019 | 232.0021 |
| TCS continuation | 593.4777 | 561.1821 | 1.06x | 160.0009 | 160.0011 |
| Async chain | 623.8406 | 311.9826 | 2.00x | 324.7435 | 168.0010 |

The custom Stopwatch/GC harness is intended to isolate method-level cost; it
does not claim the same ratios for end-to-end HTTP throughput.
