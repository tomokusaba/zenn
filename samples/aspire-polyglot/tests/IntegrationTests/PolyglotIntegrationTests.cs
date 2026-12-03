using System.Net;
using System.Text.Json;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;

namespace AspirePolyglot.IntegrationTests;

/// <summary>
/// AppHost 全体のライフサイクルと多言語要求を検証します。
/// </summary>
public sealed class PolyglotIntegrationTests
{
    /// <summary>
    /// コンテナーの初回起動を含む既定の検証時間です。
    /// </summary>
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(5);

    /// <summary>
    /// 動的 endpoint と Redis 依存障害を AppHost のテストハーネスで検証します。
    /// </summary>
    /// <returns>非同期操作です。</returns>
    [Fact]
    public async Task FullFlowUsesDynamicEndpointAndDetectsStoppedRedisAsync()
    {
        using var timeout = new CancellationTokenSource(DefaultTimeout);
        var cancellationToken = timeout.Token;
        var builder = await DistributedApplicationTestingBuilder
            .CreateAsync<Projects.AspirePolyglot_AppHost>(
                ["UseVolumes=false"],
                cancellationToken);

        await using var app = await builder.BuildAsync(cancellationToken);
        await app.StartAsync(cancellationToken);
        await app.ResourceNotifications.WaitForResourceHealthyAsync(
            "frontend",
            cancellationToken);

        using var client = app.CreateHttpClient("frontend");
        Assert.NotNull(client.BaseAddress);
        Assert.NotEqual(0, client.BaseAddress.Port);

        using var success = await client.GetAsync(
            "/checkout/integration-ok",
            cancellationToken);
        Assert.Equal(HttpStatusCode.OK, success.StatusCode);
        await AssertCompletePolyglotResponseAsync(
            success,
            "integration-ok",
            cancellationToken);

        await app.ResourceCommands.ExecuteCommandAsync(
            "redis",
            KnownResourceCommands.StopCommand,
            cancellationToken);

        using var stopped = await client.GetAsync(
            "/checkout/integration-redis-down",
            cancellationToken);
        Assert.Equal(HttpStatusCode.BadGateway, stopped.StatusCode);

        await app.ResourceCommands.ExecuteCommandAsync(
            "redis",
            KnownResourceCommands.StartCommand,
            cancellationToken);
        await app.ResourceNotifications.WaitForResourceHealthyAsync(
            "redis",
            cancellationToken);

        using var recovered = await client.GetAsync(
            "/checkout/integration-recovered",
            cancellationToken);
        Assert.Equal(HttpStatusCode.OK, recovered.StatusCode);
        await AssertCompletePolyglotResponseAsync(
            recovered,
            "integration-recovered",
            cancellationToken);
    }

    /// <summary>
    /// frontend の応答が全言語を通過した内容か確認します。
    /// </summary>
    /// <param name="response">検証対象の HTTP 応答です。</param>
    /// <param name="expectedKey">応答に含まれるキーです。</param>
    /// <param name="cancellationToken">処理を取り消す token です。</param>
    /// <returns>非同期操作です。</returns>
    private static async Task AssertCompletePolyglotResponseAsync(
        HttpResponseMessage response,
        string expectedKey,
        CancellationToken cancellationToken)
    {
        using var document = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);

        Assert.Equal(
            expectedKey,
            document.RootElement.GetProperty("python").GetProperty("key").GetString());
        Assert.Equal(
            expectedKey,
            document.RootElement.GetProperty("go").GetProperty("key").GetString());
        Assert.Equal(
            expectedKey,
            document.RootElement.GetProperty("php").GetProperty("key").GetString());
        Assert.True(document.RootElement.GetProperty("cacheVisits").GetInt64() > 0);
    }
}
