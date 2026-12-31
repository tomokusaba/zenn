using Npgsql;

/// <summary>ベンチマークで使用するファイルパス設定を保持します。</summary>
/// <param name="SampleFilePath">読み取り対象ファイルの絶対パス。</param>
public sealed record BenchmarkFileOptions(string SampleFilePath);

/// <summary>Runtime Async 比較ベンチマークの非同期処理を実装します。</summary>
public static class BenchmarkWorkloads
{
    /// <summary>ディスク上のテキストファイルを非同期で読み取り、先頭の確認文字列を返します。</summary>
    /// <param name="options">読み取り対象ファイルのパス設定。</param>
    /// <returns>ファイル内容から読み取った結果文字列。</returns>
    public static async Task<string> FileRead(BenchmarkFileOptions options)
    {
        var content = await File.ReadAllTextAsync(options.SampleFilePath);
        return content.Length >= 12 ? content[..12] : content;
    }

    /// <summary>同期完了パス中心の非同期メソッドをループ内で複数回呼び出します。</summary>
    /// <returns>固定の応答文字列。</returns>
    public static async Task<string> AsyncFastPath()
    {
        var acc = 0;
        for (var i = 0; i < 16; i++)
        {
            acc += await ComputeFastAsync(i);
        }
        return acc >= 0 ? "Hello World!" : string.Empty;
    }

    /// <summary>8 階層の非同期呼び出しチェーンを実行し、途中で非同期中断を発生させます。</summary>
    /// <returns>固定の応答文字列。</returns>
    public static async Task<string> AsyncSuspend()
    {
        return await ChainStepAsync(8);
    }

    /// <summary>PostgreSQL から単発で文字列を取得します。</summary>
    /// <param name="dataSource">PostgreSQL 接続を提供するデータソース。</param>
    /// <returns>クエリ結果。</returns>
    public static async Task<string?> DatabaseRead(NpgsqlDataSource dataSource)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT 'Hello World!'::text";
        return await command.ExecuteScalarAsync() as string;
    }

    /// <summary>PostgreSQL に対して 5 回直列にクエリを実行します。</summary>
    /// <param name="dataSource">PostgreSQL 接続を提供するデータソース。</param>
    /// <returns>最終クエリの結果。</returns>
    public static async Task<string?> DatabaseMultiRead(NpgsqlDataSource dataSource)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        string? result = null;
        for (var i = 0; i < 5; i++)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT 'Hello World!'::text";
            result = await command.ExecuteScalarAsync() as string;
        }
        return result;
    }

    /// <summary>同期完了する軽量な非同期計算を実行します。</summary>
    /// <param name="value">入力値。</param>
    /// <returns>計算結果。</returns>
    private static async Task<int> ComputeFastAsync(int value)
    {
        return await Task.FromResult(value + 1);
    }

    /// <summary>指定された深さまで再帰的に非同期呼び出しを連鎖させます。</summary>
    /// <param name="depth">残りの呼び出し深さ。</param>
    /// <returns>固定の応答文字列。</returns>
    private static async Task<string> ChainStepAsync(int depth)
    {
        if (depth <= 0)
        {
            await Task.Yield();
            return "Hello World!";
        }
        return await ChainStepAsync(depth - 1);
    }
}
