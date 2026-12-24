using System.Reflection;

namespace RoslynPolicySamples;

/// <summary>
/// リフレクションを使う設定ファクトリを表します。
/// </summary>
public static class ReflectionFactory
{
    /// <summary>
    /// 型引数からインスタンスを作成します。
    /// </summary>
    /// <typeparam name="T">作成する型。</typeparam>
    /// <returns>作成したインスタンス。</returns>
    public static T Create<T>()
        where T : class
    {
        return Activator.CreateInstance<T>();
    }

    /// <summary>
    /// メンバー情報を取得します。
    /// </summary>
    /// <param name="type">対象の型。</param>
    /// <returns>メンバー情報。</returns>
    public static MemberInfo GetMember(Type type) => type;
}
