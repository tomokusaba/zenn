namespace RoslynPolicySamples;

/// <summary>
/// リフレクションを使用せずにインスタンスを作成するクラスを表します。
/// </summary>
public static class DirectFactory
{
    /// <summary>
    /// 既定値を作成します。
    /// </summary>
    /// <returns>作成した設定。</returns>
    public static SettingsSnapshot Create() =>
        new()
        {
            Name = "default",
            IsEnabled = true,
        };
}
