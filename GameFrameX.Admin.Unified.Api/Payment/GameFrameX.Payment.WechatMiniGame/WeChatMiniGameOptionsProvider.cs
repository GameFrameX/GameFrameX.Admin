using GameFrameX.Payment.Abstractions;

namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 基于契约配置的读取实现。
/// </summary>
public sealed class WeChatMiniGameOptionsProvider : IWeChatMiniGameOptionsProvider
{
    private readonly IWeChatMiniGameOptionsSource _source;

    /// <summary>
    /// 创建实现。
    /// </summary>
    /// <param name="source">虚拟支付配置来源 / Virtual payment options source</param>
    public WeChatMiniGameOptionsProvider(IWeChatMiniGameOptionsSource source)
    {
        _source = source;
    }

    /// <inheritdoc />
    public WeChatMiniGameOptions? Find(long applicationId, string environment)
    {
        return Unique(_source.WeChatMiniGames.Where(candidate => candidate.ApplicationId == applicationId && candidate.Environment == environment));
    }

    /// <inheritdoc />
    public WeChatMiniGameOptions? FindByApplication(long applicationId)
    {
        return Unique(_source.WeChatMiniGames.Where(candidate => candidate.ApplicationId == applicationId));
    }

    /// <inheritdoc />
    public WeChatMiniGameOptions? FindForPackage(long applicationId, long? packageId)
    {
        var scoped = _source.WeChatMiniGames.Where(candidate => candidate.ApplicationId == applicationId && candidate.IsUsable()).ToArray();
        if (scoped.Length == 1 && scoped[0].PackageId == null) return scoped[0];
        return packageId is > 0 ? Unique(scoped.Where(candidate => candidate.PackageId == packageId)) : null;
    }

    private static WeChatMiniGameOptions? Unique(IEnumerable<WeChatMiniGameOptions> candidates)
    {
        var usable = candidates.Where(candidate => candidate.IsUsable()).Take(2).ToArray();
        return usable.Length == 1 ? usable[0] : null;
    }
}
