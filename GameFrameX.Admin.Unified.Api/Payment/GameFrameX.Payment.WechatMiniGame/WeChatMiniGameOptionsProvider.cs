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

    /// <inheritdoc />
    public WeChatMiniGameOptions? FindForPackage(long applicationId, long? packageId)
    {
        if (packageId is not > 0) return null;
        var rows = _source.WeChatMiniGames.Where(x => x.ApplicationId == applicationId &&
            x.PackageId == packageId && x.Enabled).ToArray();
        if (rows.Length == 0) return null;
        var first = rows[0];
        if (string.IsNullOrWhiteSpace(first.AppId) || string.IsNullOrWhiteSpace(first.AppSecret) ||
            rows.Any(x => x.AppId != first.AppId || x.AppSecret != first.AppSecret ||
                x.MessagePushToken != first.MessagePushToken || x.MessagePushEncodingAesKey != first.MessagePushEncodingAesKey ||
                x.RequirePurchaseEnvelope != first.RequirePurchaseEnvelope)) return null;

        // 只投影共享凭据，调用方拿不到任何环境的支付密钥。
        return new WeChatMiniGameOptions
        {
            ApplicationId = applicationId, PackageId = packageId, AppId = first.AppId, AppSecret = first.AppSecret,
            MessagePushToken = first.MessagePushToken, MessagePushEncodingAesKey = first.MessagePushEncodingAesKey,
            RequirePurchaseEnvelope = first.RequirePurchaseEnvelope,
        };
    }

    /// <inheritdoc />
    public WeChatMiniGameOptions? FindPayment(long applicationId, long packageId, string environment)
    {
        if (packageId <= 0) return null;
        return Unique(_source.WeChatMiniGames.Where(x => x.ApplicationId == applicationId &&
            x.PackageId == packageId && x.Environment == environment));
    }

    private static WeChatMiniGameOptions? Unique(IEnumerable<WeChatMiniGameOptions> candidates)
    {
        var usable = candidates.Where(candidate => candidate.IsUsable()).Take(2).ToArray();
        return usable.Length == 1 ? usable[0] : null;
    }
}
