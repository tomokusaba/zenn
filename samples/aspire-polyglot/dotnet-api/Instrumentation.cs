using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace DotnetApi;

/// <summary>
/// アプリケーション固有の OpenTelemetry 計装を保持します。
/// </summary>
public sealed class Instrumentation : IDisposable
{
    /// <summary>
    /// ActivitySource の名前を取得します。
    /// </summary>
    public const string ActivitySourceName = "aspire-polyglot.dotnet-api";

    /// <summary>
    /// Meter の名前を取得します。
    /// </summary>
    public const string MeterName = "aspire-polyglot.dotnet-api";

    /// <summary>
    /// <see cref="Instrumentation"/> の新しいインスタンスを初期化します。
    /// </summary>
    public Instrumentation()
    {
        ActivitySource = new ActivitySource(ActivitySourceName);
        Meter = new Meter(MeterName);
        CheckoutRequests = Meter.CreateCounter<long>(
            "dotnet.checkout.requests",
            description: "Number of checkout requests handled by the ASP.NET Core API.");
    }

    /// <summary>
    /// 手動 span を作成する ActivitySource を取得します。
    /// </summary>
    public ActivitySource ActivitySource { get; }

    /// <summary>
    /// アプリケーション固有 metric を作成する Meter を取得します。
    /// </summary>
    public Meter Meter { get; }

    /// <summary>
    /// checkout 要求数を表す counter を取得します。
    /// </summary>
    public Counter<long> CheckoutRequests { get; }

    /// <summary>
    /// 計装 resource を解放します。
    /// </summary>
    public void Dispose()
    {
        ActivitySource.Dispose();
        Meter.Dispose();
    }
}
