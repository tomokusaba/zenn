namespace RoslynPolicySamples;

/// <summary>
/// プロパティのみで構成された設定のスナップショットを表します。
/// </summary>
[PropertyOnly]
public sealed class SettingsSnapshot
{
    /// <summary>
    /// 設定名を取得します。
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// 設定が有効かどうかを取得します。
    /// </summary>
    public required bool IsEnabled { get; init; }
}
