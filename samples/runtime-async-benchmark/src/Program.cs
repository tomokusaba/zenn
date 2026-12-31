using Npgsql;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("benchmarkdb")
    ?? throw new InvalidOperationException("ConnectionStrings__benchmarkdb is required.");
builder.Services.AddSingleton(new NpgsqlDataSourceBuilder(connectionString).Build());

var dataFilePath = Path.Combine(AppContext.BaseDirectory, "data", "sample.txt");
if (!File.Exists(dataFilePath))
{
    throw new FileNotFoundException("Benchmark sample file not found.", dataFilePath);
}
builder.Services.AddSingleton(new BenchmarkFileOptions(dataFilePath));

var app = builder.Build();

app.MapGet("/", BenchmarkEndpoints.Root);
app.MapGet("/health", BenchmarkEndpoints.Health);
app.MapGet("/file-read", BenchmarkWorkloads.FileRead);
app.MapGet("/async-fastpath", BenchmarkWorkloads.AsyncFastPath);
app.MapGet("/async-suspend", BenchmarkWorkloads.AsyncSuspend);
app.MapGet("/db-read", BenchmarkWorkloads.DatabaseRead);
app.MapGet("/db-multi", BenchmarkWorkloads.DatabaseMultiRead);

app.Run();

/// <summary>Minimal API の同期ベースラインとヘルスチェックを実装します。</summary>
internal static class BenchmarkEndpoints
{
    /// <summary>固定のルート応答を返します。</summary>
    internal static string Root() => "Hello World!";

    /// <summary>正常なヘルス状態を返します。</summary>
    internal static IResult Health() => Results.Ok("ok");
}
