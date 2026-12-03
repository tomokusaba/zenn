namespace DotnetApi;

/// <summary>
/// ローカル検証専用の障害状態を保持します。
/// </summary>
public sealed class FaultState
{
    /// <summary>
    /// Redis を意図的に誤った接続先へ向けるかどうかを取得または設定します。
    /// </summary>
    public bool WrongRedisEndpoint { get; set; }

    /// <summary>
    /// Python API 呼び出し時に trace context を伝播させないかどうかを取得または設定します。
    /// </summary>
    public bool DropTraceContext { get; set; }
}
