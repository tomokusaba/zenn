var builder = DistributedApplication.CreateBuilder(args);
builder.AddDockerComposeEnvironment("compose");
var useVolumes = !string.Equals(
    builder.Configuration["UseVolumes"],
    "false",
    StringComparison.OrdinalIgnoreCase);
var waitForDependencies = !string.Equals(
    builder.Configuration["WaitForDependencies"],
    "false",
    StringComparison.OrdinalIgnoreCase);
var explicitPostgresStart = string.Equals(
    builder.Configuration["ExplicitPostgresStart"],
    "true",
    StringComparison.OrdinalIgnoreCase);

var postgres = builder.AddPostgres("postgres");
if (useVolumes)
{
    postgres.WithDataVolume();
}
if (explicitPostgresStart)
{
    postgres.WithExplicitStart();
}

var database = postgres.AddDatabase("polyglot");
database.WithPostgresMcp();

var cache = builder.AddRedis("redis");
if (useVolumes)
{
    cache.WithDataVolume();
}

var pythonApi = builder.AddUvicornApp(
        "python-api",
        "../python-api",
        "main:app")
    .WithHttpEndpoint(env: "PORT")
    .WithHttpHealthCheck("/health")
    .WithReference(database);
if (waitForDependencies)
{
    pythonApi.WaitFor(database);
}

var goApi = builder.AddDockerfile(
        "go-api",
        "../go-api")
    .WithHttpEndpoint(targetPort: 8080)
    .WithHttpHealthCheck("/health")
    .WithOtlpExporter()
    .WithReference(cache);
if (waitForDependencies)
{
    goApi.WaitFor(cache);
}

var collector = builder.AddContainer(
        "otel-collector",
        "otel/opentelemetry-collector-contrib@sha256:3a457b435f530121ad979771bc23d11f7ddd2cc7be219d27db0e6c3751750118")
    .WithBindMount(
        "../observability/collector-config.yaml",
        "/etc/otelcol-contrib/config.yaml")
    .WithArgs("--config=/etc/otelcol-contrib/config.yaml")
    .WithHttpEndpoint(targetPort: 4318, name: "otlp-http");

var phpLegacy = builder.AddDockerfile(
        "php-legacy",
        "../php-legacy")
    .WithHttpEndpoint(targetPort: 8080)
    .WithHttpHealthCheck("/health")
    .WithEnvironment(
        "OTEL_EXPORTER_OTLP_ENDPOINT",
        collector.GetEndpoint("otlp-http"))
    .WithEnvironment("OTEL_EXPORTER_OTLP_PROTOCOL", "http/protobuf")
    .WithEnvironment("OTEL_PHP_AUTOLOAD_ENABLED", "true")
    .WithEnvironment("OTEL_LOGS_EXPORTER", "none");
if (waitForDependencies)
{
    phpLegacy.WaitFor(collector);
}

var commandKey = builder.AddParameter(
    "command-key",
    () => Guid.NewGuid().ToString("N"),
    secret: true);

var dotnetApi = builder.AddDotnetProject(
        "dotnet-api",
        "../dotnet-api/DotnetApi.csproj")
    .WithHttpHealthCheck("/health")
    .WithReference(pythonApi)
    .WithReference(cache)
    .WithReference(goApi.GetEndpoint("http"))
    .WithReference(phpLegacy.GetEndpoint("http"))
    .WithEnvironment("COMMAND_KEY", commandKey)
    .WithHttpCommand(
        path: "/commands/seed",
        displayName: "Seed sample data",
        commandOptions: new HttpCommandOptions
        {
            Description = "Insert three idempotent sample rows through the Python API.",
            Method = HttpMethod.Post,
            ResultMode = HttpCommandResultMode.Json,
            PrepareRequest = async context =>
            {
                var value = await commandKey.Resource.GetValueAsync(
                    context.CancellationToken);
                context.Request.Headers.Add("X-Aspire-Command-Key", value);
            },
        })
    .WithHttpCommand(
        path: "/commands/cache-clear",
        displayName: "Clear sample cache keys",
        commandOptions: new HttpCommandOptions
        {
            Description = "Delete only checkout:* and go:* keys from the isolated development cache.",
            Method = HttpMethod.Post,
            ResultMode = HttpCommandResultMode.Json,
            PrepareRequest = async context =>
            {
                var value = await commandKey.Resource.GetValueAsync(
                    context.CancellationToken);
                context.Request.Headers.Add("X-Aspire-Command-Key", value);
            },
        });
if (waitForDependencies)
{
    dotnetApi
        .WaitFor(pythonApi)
        .WaitFor(cache)
        .WaitFor(goApi)
        .WaitFor(phpLegacy);
}

var frontend = builder.AddJavaScriptApp(
        "frontend",
        "../frontend",
        "dev")
    .WithHttpEndpoint(env: "PORT")
    .WithHttpHealthCheck("/health")
    .WithReference(dotnetApi)
    .WithHttpCommand(
        path: "/checkout/resource-command",
        displayName: "Send sample request",
        commandOptions: new HttpCommandOptions
        {
            Description = "Exercise the complete polyglot request path.",
            Method = HttpMethod.Get,
            ResultMode = HttpCommandResultMode.Json,
        });
if (waitForDependencies)
{
    frontend.WaitFor(dotnetApi);
}

builder.Build().Run();
