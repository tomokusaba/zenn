var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres")
    .WithImage("postgres", "19.0-bookworm")
    .WithDataVolume("aspire-language-benchmark-postgres-19");
var database = postgres.AddDatabase("benchmarkdb");

var csharp = builder.AddDockerfile("csharp", "../csharp")
    .WithHttpEndpoint(port: 5101, targetPort: 8080)
    .WithOtlpExporter()
    .WithReference(database)
    .WaitFor(database)
    .WithHttpHealthCheck("/health");

builder.AddDockerfile("csharp-aot", "../csharp-aot")
    .WithHttpEndpoint(port: 5106, targetPort: 8080)
    .WithOtlpExporter()
    .WithReference(database)
    .WaitFor(database)
    .WithHttpHealthCheck("/health");

var php = builder.AddDockerfile("php", "../php")
    .WithHttpEndpoint(port: 5102, targetPort: 8080)
    .WithOtlpExporter()
    .WithReference(database)
    .WaitFor(database)
    .WithHttpHealthCheck("/health");

var python = builder.AddDockerfile("python", "../python")
    .WithHttpEndpoint(port: 5103, targetPort: 8080)
    .WithOtlpExporter()
    .WithReference(database)
    .WaitFor(database)
    .WithHttpHealthCheck("/health");

var go = builder.AddDockerfile("go", "../go")
    .WithHttpEndpoint(port: 5104, targetPort: 8080)
    .WithOtlpExporter()
    .WithReference(database)
    .WaitFor(database)
    .WithHttpHealthCheck("/health");

var java = builder.AddDockerfile("java", "../java")
    .WithHttpEndpoint(port: 5105, targetPort: 8080)
    .WithOtlpExporter()
    .WithReference(database)
    .WaitFor(database)
    .WithHttpHealthCheck("/health");

builder.Build().Run();
