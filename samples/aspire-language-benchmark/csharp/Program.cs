using Npgsql;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("csharp"))
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddOtlpExporter());
var connectionString = builder.Configuration.GetConnectionString("benchmarkdb")
    ?? throw new InvalidOperationException("ConnectionStrings__benchmarkdb is required.");
builder.Services.AddSingleton(new NpgsqlDataSourceBuilder(connectionString).Build());
var app = builder.Build();
app.MapGet("/", BenchmarkEndpoints.Root);
app.MapGet("/health", BenchmarkEndpoints.Health);
app.MapGet("/db-read", BenchmarkEndpoints.DatabaseRead);
app.Run();

/// <summary>ベンチマークの HTTP エンドポイントを実装します。</summary>
internal static class BenchmarkEndpoints
{
    /// <summary>固定のルート応答を返します。</summary>
    internal static string Root() => "Hello World!";

    /// <summary>正常なヘルス状態を返します。</summary>
    internal static IResult Health() => Results.Ok();

    /// <summary>PostgreSQL から固定文字列を取得します。</summary>
    /// <param name="dataSource">PostgreSQL 接続を提供するデータソース。</param>
    /// <returns>クエリ結果。</returns>
    internal static async Task<string?> DatabaseRead(NpgsqlDataSource dataSource)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT 'Hello World!'::text";
        return await command.ExecuteScalarAsync() as string;
    }
}
