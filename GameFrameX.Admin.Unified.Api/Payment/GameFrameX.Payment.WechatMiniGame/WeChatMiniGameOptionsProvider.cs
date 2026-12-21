namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 基于契约配置来源的读取实现：只在可用配置中查找，候选恰好一条才返回，零条或多条都返回 null。
/// </summary>
/// <remarks>
/// Options look-up over the contract options source: only usable options are considered, and a result is returned only when exactly one candidate matches; zero or several candidates return null.
/// </remarks>
public sealed class WeChatMiniGameOptionsProvider : IWeChatMiniGameOptionsProvider
{
    private readonly IWeChatMiniGameOptionsSource _source;

    /// <summary>
    /// 创建实现。
    /// </summary>
    /// <remarks>
    /// Creates the implementation.
    /// </remarks>
    /// <param name="source">虚拟支付配置来源 / Virtual payment options source</param>
    public WeChatMiniGameOptionsProvider(IWeChatMiniGameOptionsSource source)
    {
        _source = source;
    }

    /// <summary>
    /// 读取指定应用与环境的配置；该应用与环境下的可用配置恰好一条时返回它，否则返回 null。
    /// </summary>
    /// <remarks>
    /// Reads the options of the given application and environment; returns them when exactly one usable candidate exists, otherwise null.
    /// </remarks>
    /// <param name="applicationId">应用主键 / Application primary key</param>
    /// <param name="environment">交易环境 / Trade environment</param>
    /// <returns>配置；没有或多于一条可用配置时为 null / The options, or null when there is no or more than one usable candidate</returns>
    public WeChatMiniGameOptions? Find(long applicationId, string environment)
    {
        return Unique(_source.WeChatMiniGames.Where(candidate => candidate.ApplicationId == applicationId && candidate.Environment == environment));
    }

    /// <summary>
    /// 读取该应用任一环境的配置；该应用的可用配置恰好一条时返回它，否则返回 null。
    /// </summary>
    /// <remarks>
    /// Reads the options of the application in any environment; returns them when exactly one usable candidate exists, otherwise null.
    /// </remarks>
    /// <param name="applicationId">应用主键 / Application primary key</param>
    /// <returns>配置；没有或多于一条可用配置时为 null / The options, or null when there is no or more than one usable candidate</returns>
    public WeChatMiniGameOptions? FindByApplication(long applicationId)
    {
        return Unique(_source.WeChatMiniGames.Where(candidate => candidate.ApplicationId == applicationId));
    }

    /// <summary>
    /// 按应用与分包读取配置：应用的可用配置恰好一条且未绑定分包时直接返回它；
    /// 否则分包主键大于 0 时返回绑定该分包的唯一可用配置，其余情况返回 null。
    /// </summary>
    /// <remarks>
    /// Resolves the options by application and package before any provider data is accepted: when the application has exactly one usable candidate that is not bound to a package, it is returned directly;
    /// otherwise, a package primary key greater than 0 returns the single usable candidate bound to that package, and every other case returns null.
    /// </remarks>
    /// <param name="applicationId">应用主键 / Application primary key</param>
    /// <param name="packageId">后台分包主键，可为 null / Admin package primary key, may be null</param>
    /// <returns>配置；无法唯一确定时为 null / The options, or null when they cannot be determined uniquely</returns>
    public WeChatMiniGameOptions? FindForPackage(long applicationId, long? packageId)
    {
        var scoped = _source.WeChatMiniGames.Where(candidate => candidate.ApplicationId == applicationId && candidate.IsUsable()).ToArray();
        // 应用只有一条未绑定分包的可用配置时直接使用；否则按分包精确匹配。
        if (scoped.Length == 1 && scoped[0].PackageId == null) return scoped[0];
        return packageId is > 0 ? Unique(scoped.Where(candidate => candidate.PackageId == packageId)) : null;
    }

    private static WeChatMiniGameOptions? Unique(IEnumerable<WeChatMiniGameOptions> candidates)
    {
        var usable = candidates.Where(candidate => candidate.IsUsable()).Take(2).ToArray();
        return usable.Length == 1 ? usable[0] : null;
    }
}
