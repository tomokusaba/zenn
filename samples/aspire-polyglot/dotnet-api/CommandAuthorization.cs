namespace DotnetApi;

/// <summary>
/// Resource Command の共有秘密による認可を提供します。
/// </summary>
public static class CommandAuthorization
{
    /// <summary>
    /// 要求ヘッダーが AppHost から渡された共有秘密と一致するか確認します。
    /// </summary>
    /// <param name="request">受信した HTTP 要求です。</param>
    /// <param name="configuration">アプリケーション構成です。</param>
    /// <returns>認可された場合は <see langword="true"/> です。</returns>
    public static bool IsValid(HttpRequest request, IConfiguration configuration)
    {
        var expected = configuration["COMMAND_KEY"];
        return expected is not null
            && request.Headers.TryGetValue("X-Aspire-Command-Key", out var actual)
            && string.Equals(expected, actual, StringComparison.Ordinal);
    }
}
