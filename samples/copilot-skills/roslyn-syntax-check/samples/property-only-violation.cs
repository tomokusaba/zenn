namespace RoslynPolicySamples;

/// <summary>
/// プロパティ以外のフィールドを含む設定を表します。
/// </summary>
[PropertyOnly]
public sealed class MutableSettings
{
    /// <summary>
    /// 設定名を保持します。
    /// </summary>
    private string? _name = "default";

    /// <summary>
    /// 設定名を取得します。
    /// </summary>
    public string? Name => _name;
}
