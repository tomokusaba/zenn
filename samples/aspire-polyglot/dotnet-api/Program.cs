using System.Diagnostics;
using System.Net;
using System.Text.Json;
using DotnetApi;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHealthChecks();
builder.Services.AddServiceDiscovery();
builder.Services.AddSingleton<Instrumentation>();
builder.Services.AddSingleton<FaultState>();
builder.Services
    .AddHttpClient(
        "python-api",
        client => client.BaseAddress = new Uri("https+http://python-api"))
    .AddServiceDiscovery();
builder.Services
    .AddHttpClient(
        "go-api",
        client => client.BaseAddress = new Uri("https+http://go-api"))
    .AddServiceDiscovery();
builder.Services
    .AddHttpClient(
        "php-legacy",
        client => client.BaseAddress = new Uri("https+http://php-legacy"))
    .AddServiceDiscovery();

builder.Services.AddSingleton<IConnectionMultiplexer>(
    serviceProvider =>
    {
        var configuration = serviceProvider.GetRequiredService<IConfiguration>();
        var connectionString = configuration.GetConnectionString("redis");
        if (connectionString is not null)
        {
            return ConnectionMultiplexer.Connect(
                connectionString,
                options => options.AbortOnConnectFail = false);
        }

        var passwordFile = configuration["REDIS_PASSWORD_FILE"]
            ?? throw new InvalidOperationException(
                "Neither a Redis connection string nor password file was supplied.");
        var options = ConfigurationOptions.Parse(
            $"{configuration["REDIS_HOST"] ?? "redis"}:" +
            $"{configuration["REDIS_PORT"] ?? "6379"}");
        options.Password = File.ReadAllText(passwordFile).Trim();
        options.AbortOnConnectFail = false;
        return ConnectionMultiplexer.Connect(options);
    });

builder.Services
    .AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(
        "dotnet-api",
        serviceVersion: "0.1.0"))
    .WithTracing(tracing => tracing
        .AddSource(Instrumentation.ActivitySourceName)
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddOtlpExporter())
    .WithMetrics(metrics => metrics
        .AddMeter(Instrumentation.MeterName)
        .AddAspNetCoreInstrumentation()
        .AddRuntimeInstrumentation()
        .AddOtlpExporter());

builder.Logging.AddOpenTelemetry(logging =>
{
    logging.IncludeFormattedMessage = true;
    logging.ParseStateValues = true;
    logging.AddOtlpExporter();
});

var app = builder.Build();

app.MapHealthChecks("/health");

app.MapPost(
    "/commands/cache-clear",
    async (
        HttpRequest request,
        IConfiguration configuration,
        IConnectionMultiplexer redis,
        CancellationToken cancellationToken) =>
    {
        if (!CommandAuthorization.IsValid(request, configuration))
        {
            return Results.Unauthorized();
        }

        cancellationToken.ThrowIfCancellationRequested();
        var server = redis.GetServer(redis.GetEndPoints()[0]);
        var keys = server
            .Keys(pattern: "checkout:*")
            .Concat(server.Keys(pattern: "go:*"))
            .ToArray();
        var deleted = await redis.GetDatabase().KeyDeleteAsync(keys);
        return Results.Ok(new { deleted });
    });

app.MapPost(
    "/commands/seed",
    async (
        HttpRequest request,
        IConfiguration configuration,
        IHttpClientFactory httpClientFactory,
        CancellationToken cancellationToken) =>
    {
        if (!CommandAuthorization.IsValid(request, configuration))
        {
            return Results.Unauthorized();
        }

        var pythonClient = httpClientFactory.CreateClient("python-api");
        foreach (var key in new[] { "seed-1", "seed-2", "seed-3" })
        {
            using var response = await pythonClient.GetAsync(
                $"/records/{key}",
                cancellationToken);
            response.EnsureSuccessStatusCode();
        }

        return Results.Ok(new { seeded = 3 });
    });

app.MapPost(
    "/faults/redis/{enabled:bool}",
    (bool enabled, FaultState faults) =>
    {
        faults.WrongRedisEndpoint = enabled;
        return Results.Ok(new { enabled });
    });

app.MapPost(
    "/faults/trace-context/{enabled:bool}",
    (bool enabled, FaultState faults) =>
    {
        faults.DropTraceContext = enabled;
        return Results.Ok(new { enabled });
    });

app.MapGet(
    "/checkout/{key}",
    async (
        string key,
        IHttpClientFactory httpClientFactory,
        IConnectionMultiplexer redis,
        Instrumentation instrumentation,
        FaultState faults,
        ILogger<Program> logger,
        CancellationToken cancellationToken) =>
    {
        instrumentation.CheckoutRequests.Add(1);

        using var checkoutActivity = instrumentation.ActivitySource.StartActivity(
            "checkout",
            ActivityKind.Server);
        checkoutActivity?.SetTag("checkout.key.length", key.Length);

        var pythonClient = httpClientFactory.CreateClient("python-api");
        HttpResponseMessage pythonResponse;
        var previousActivity = Activity.Current;
        if (faults.DropTraceContext)
        {
            Activity.Current = null;
        }

        try
        {
            pythonResponse = await pythonClient.GetAsync(
                $"/records/{WebUtility.UrlEncode(key)}",
                cancellationToken);
        }
        finally
        {
            Activity.Current = previousActivity;
        }

        JsonElement python;
        using (pythonResponse)
        {
            pythonResponse.EnsureSuccessStatusCode();
            python = await pythonResponse.Content.ReadFromJsonAsync<JsonElement>(
                cancellationToken);
        }

        var goClient = httpClientFactory.CreateClient("go-api");
        using var goResponse = await goClient.GetAsync(
            $"/work/{WebUtility.UrlEncode(key)}",
            cancellationToken);
        goResponse.EnsureSuccessStatusCode();
        var go = await goResponse.Content.ReadFromJsonAsync<JsonElement>(
            cancellationToken);

        var phpClient = httpClientFactory.CreateClient("php-legacy");
        using var phpResponse = await phpClient.GetAsync(
            $"/legacy/{WebUtility.UrlEncode(key)}",
            cancellationToken);
        phpResponse.EnsureSuccessStatusCode();
        var php = await phpResponse.Content.ReadFromJsonAsync<JsonElement>(
            cancellationToken);

        IConnectionMultiplexer selectedRedis = redis;
        ConnectionMultiplexer? wrongRedis = null;
        using var redisActivity = instrumentation.ActivitySource.StartActivity(
            "redis.increment",
            ActivityKind.Client);
        if (faults.WrongRedisEndpoint)
        {
            wrongRedis = await ConnectionMultiplexer.ConnectAsync(
                "127.0.0.1:1,connectTimeout=250,abortConnect=true");
            selectedRedis = wrongRedis;
        }

        long visits;
        try
        {
            visits = await selectedRedis
                .GetDatabase()
                .StringIncrementAsync($"checkout:{key}");
        }
        finally
        {
            wrongRedis?.Dispose();
        }
        redisActivity?.SetTag("cache.response", visits);

        logger.LogInformation(
            "Checkout completed for key of length {KeyLength} with cache count {CacheCount}",
            key.Length,
            visits);

        return Results.Ok(new
        {
            python = python,
            go,
            php,
            cacheVisits = visits,
        });
    });

app.Run();

/// <summary>
/// ASP.NET Core が生成するエントリポイント型です。
/// </summary>
public partial class Program;
