using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;

/// <summary>Runtime Async のマイクロベンチマークを実行します。</summary>
internal static class BenchmarkProgram
{
    /// <summary>各計測ケースの反復回数を保持します。</summary>
    private const int Repetitions = 3;

    /// <summary>最適化を防止するための結果値を保持します。</summary>
    private static long sink;

    /// <summary>全ベンチマークを順番に実行します。</summary>
    /// <returns>非同期処理の完了を表すタスク。</returns>
    public static async Task Main()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Console.WriteLine($"mode={Environment.GetEnvironmentVariable("BENCHMARK_MODE")}");
        Console.WriteLine($"runtime={Environment.Version}");
        Console.WriteLine($"repetitions={Repetitions}");

        var cases = new BenchmarkCase[]
        {
            new("synchronous-baseline", 100_000_000, SynchronousLoop),
            new("async-no-suspension", 50_000_000, AsyncNoSuspensionLoop),
            new("completed-task", 50_000_000, CompletedTaskLoop),
            new("completed-value-task", 100_000_000, CompletedValueTaskLoop),
            new("task-yield", 2_000_000, YieldLoop),
            new("thread-pool", 1_000_000, ThreadPoolContinuationLoop),
            new("task-completion-source", 1_000_000, TaskCompletionSourceLoop),
            new("async-chain", 1_000_000, StateMachineChainLoop),
        };

        Console.WriteLine("case,repetition,iterations,elapsedMs,timePerOperationNs,throughputOpsPerSecond,allocatedBytes,bytesPerOperation,gen0");

        foreach (var benchmarkCase in cases)
        {
            await benchmarkCase.Operation(100_000).ConfigureAwait(false);
            for (var repetition = 1; repetition <= Repetitions; repetition++)
            {
                await MeasureAsync(benchmarkCase, repetition).ConfigureAwait(false);
            }
        }

        Console.WriteLine($"sink={Volatile.Read(ref sink)}");
    }

    /// <summary>1 つのベンチマークケースを計測して CSV 形式で出力します。</summary>
    /// <param name="benchmarkCase">計測対象。</param>
    /// <param name="repetition">反復番号。</param>
    /// <returns>非同期処理の完了を表すタスク。</returns>
    private static async Task MeasureAsync(BenchmarkCase benchmarkCase, int repetition)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var allocatedBefore = GC.GetTotalAllocatedBytes(true);
        var gen0Before = GC.CollectionCount(0);
        var timestamp = Stopwatch.GetTimestamp();
        var result = await benchmarkCase.Operation(benchmarkCase.Iterations).ConfigureAwait(false);
        var elapsed = Stopwatch.GetElapsedTime(timestamp);
        var allocatedAfter = GC.GetTotalAllocatedBytes(true);

        Interlocked.Add(ref sink, result);

        var timePerOperationNs = elapsed.TotalMilliseconds * 1_000_000.0 / benchmarkCase.Iterations;
        var throughput = benchmarkCase.Iterations / elapsed.TotalSeconds;
        var allocatedBytes = allocatedAfter - allocatedBefore;
        var bytesPerOperation = (double)allocatedBytes / benchmarkCase.Iterations;
        var gen0 = GC.CollectionCount(0) - gen0Before;

        Console.WriteLine(
            $"{benchmarkCase.Name},{repetition},{benchmarkCase.Iterations},{elapsed.TotalMilliseconds:F3}," +
            $"{timePerOperationNs:F4},{throughput:F2},{allocatedBytes},{bytesPerOperation:F4},{gen0}");
    }

    /// <summary>同期メソッドを反復実行します。</summary>
    /// <param name="iterations">反復回数。</param>
    /// <returns>最適化防止用の結果。</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task<long> SynchronousLoop(int iterations)
    {
        long sum = 0;
        for (var i = 0; i < iterations; i++)
        {
            sum += SynchronousOperation(i);
        }
        return Task.FromResult(sum);
    }

    /// <summary>値を同期計算します。</summary>
    /// <param name="value">入力値。</param>
    /// <returns>計算結果。</returns>
    private static int SynchronousOperation(int value) => value ^ 0x5A5A5A5A;

    /// <summary>中断しない非同期メソッドを反復実行します。</summary>
    /// <param name="iterations">反復回数。</param>
    /// <returns>最適化防止用の結果。</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<long> AsyncNoSuspensionLoop(int iterations)
    {
        long sum = 0;
        for (var i = 0; i < iterations; i++)
        {
            sum += await AsyncNoSuspension(i).ConfigureAwait(false);
        }
        return sum;
    }

    /// <summary>中断せずに結果を返す非同期メソッドです。</summary>
    /// <param name="value">入力値。</param>
    /// <returns>計算結果。</returns>
    private static async Task<int> AsyncNoSuspension(int value)
    {
        return value ^ 0x5A5A5A5A;
    }

    /// <summary>完了済み Task を待機する処理を反復実行します。</summary>
    /// <param name="iterations">反復回数。</param>
    /// <returns>最適化防止用の結果。</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<long> CompletedTaskLoop(int iterations)
    {
        long sum = 0;
        for (var i = 0; i < iterations; i++)
        {
            sum += await GetCompletedTask(i).ConfigureAwait(false);
        }
        return sum;
    }

    /// <summary>完了済み Task を返します。</summary>
    /// <param name="value">入力値。</param>
    /// <returns>完了済みタスク。</returns>
    private static Task<int> GetCompletedTask(int value) =>
        Task.FromResult(value ^ 0x5A5A5A5A);

    /// <summary>完了済み ValueTask を待機する処理を反復実行します。</summary>
    /// <param name="iterations">反復回数。</param>
    /// <returns>最適化防止用の結果。</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<long> CompletedValueTaskLoop(int iterations)
    {
        long sum = 0;
        for (var i = 0; i < iterations; i++)
        {
            sum += await GetCompletedValueTask(i).ConfigureAwait(false);
        }
        return sum;
    }

    /// <summary>完了済み ValueTask を返します。</summary>
    /// <param name="value">入力値。</param>
    /// <returns>完了済み ValueTask。</returns>
    private static ValueTask<int> GetCompletedValueTask(int value) =>
        ValueTask.FromResult(value ^ 0x5A5A5A5A);

    /// <summary>Task.Yield による中断を反復実行します。</summary>
    /// <param name="iterations">反復回数。</param>
    /// <returns>最適化防止用の結果。</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<long> YieldLoop(int iterations)
    {
        long sum = 0;
        for (var i = 0; i < iterations; i++)
        {
            await Task.Yield();
            sum += i;
        }
        return sum;
    }

    /// <summary>ThreadPool の継続を待機する処理を反復実行します。</summary>
    /// <param name="iterations">反復回数。</param>
    /// <returns>最適化防止用の結果。</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<long> ThreadPoolContinuationLoop(int iterations)
    {
        long sum = 0;
        for (var i = 0; i < iterations; i++)
        {
            sum += await ThreadPoolOperation(i).ConfigureAwait(false);
        }
        return sum;
    }

    /// <summary>ThreadPool 上で値を計算するタスクを返します。</summary>
    /// <param name="value">入力値。</param>
    /// <returns>完了予定のタスク。</returns>
    private static Task<int> ThreadPoolOperation(int value) =>
        Task.Run(() => value ^ 0x5A5A5A5A);

    /// <summary>TaskCompletionSource による中断を反復実行します。</summary>
    /// <param name="iterations">反復回数。</param>
    /// <returns>最適化防止用の結果。</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<long> TaskCompletionSourceLoop(int iterations)
    {
        long sum = 0;
        for (var i = 0; i < iterations; i++)
        {
            sum += await CompleteThroughThreadPool(i).ConfigureAwait(false);
        }
        return sum;
    }

    /// <summary>TaskCompletionSource を ThreadPool から完了させます。</summary>
    /// <param name="value">入力値。</param>
    /// <returns>完了予定のタスク。</returns>
    private static Task<int> CompleteThroughThreadPool(int value)
    {
        var source = new TaskCompletionSource<int>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        ThreadPool.UnsafeQueueUserWorkItem(
            static state =>
            {
                var item = (CompletionState)state!;
                item.Source.SetResult(item.Value ^ 0x5A5A5A5A);
            },
            new CompletionState(source, value),
            false);
        return source.Task;
    }

    /// <summary>多段階の非同期呼び出しチェーンを反復実行します。</summary>
    /// <param name="iterations">反復回数。</param>
    /// <returns>最適化防止用の結果。</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<long> StateMachineChainLoop(int iterations)
    {
        long sum = 0;
        for (var i = 0; i < iterations; i++)
        {
            sum += await ChainLevel1(i).ConfigureAwait(false);
        }
        return sum;
    }

    /// <summary>非同期チェーンの第 1 層です。</summary>
    /// <param name="value">入力値。</param>
    /// <returns>次の層の結果に 1 を加えた値。</returns>
    private static async ValueTask<int> ChainLevel1(int value)
    {
        var result = await ChainLevel2(value).ConfigureAwait(false);
        return result + 1;
    }

    /// <summary>非同期チェーンの第 2 層です。</summary>
    /// <param name="value">入力値。</param>
    /// <returns>次の層の結果に 1 を加えた値。</returns>
    private static async ValueTask<int> ChainLevel2(int value)
    {
        var result = await ChainLevel3(value).ConfigureAwait(false);
        return result + 1;
    }

    /// <summary>非同期チェーンの最深層です。</summary>
    /// <param name="value">入力値。</param>
    /// <returns>計算結果。</returns>
    private static async ValueTask<int> ChainLevel3(int value)
    {
        await Task.Yield();
        return value ^ 0x5A5A5A5A;
    }

    /// <summary>ベンチマークケースの名前と実行内容を保持します。</summary>
    /// <param name="Name">ケース名。</param>
    /// <param name="Iterations">1 反復あたりの実行回数。</param>
    /// <param name="Operation">実行する処理。</param>
    private sealed record BenchmarkCase(
        string Name,
        int Iterations,
        Func<int, Task<long>> Operation);

    /// <summary>ThreadPool に渡す完了状態を保持します。</summary>
    /// <param name="Source">完了対象。</param>
    /// <param name="Value">計算に使用する値。</param>
    private sealed record CompletionState(
        TaskCompletionSource<int> Source,
        int Value);
}
