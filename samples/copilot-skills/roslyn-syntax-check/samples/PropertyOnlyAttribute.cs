namespace RoslynPolicySamples;

/// <summary>
/// クラスのメンバーをプロパティだけに制限することを示します。
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class PropertyOnlyAttribute : Attribute
{
}
