namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 微信小游戏虚拟支付配置的读取入口。配置来自宿主配置节，未配置或不可用的应用一律按渠道不可用处理。
/// </summary>
/// <remarks>
/// Entry point for reading WeChat mini-game virtual payment options. Options come from the host configuration section, and an application without options or with unusable options is always treated as an unavailable channel.
/// </remarks>
public interface IWeChatMiniGameOptionsProvider
{
    /// <summary>
    /// 读取指定应用与环境的配置。
    /// </summary>
    /// <remarks>
    /// Reads the options of the given application and environment.
    /// </remarks>
    /// <param name="applicationId">应用主键 / Application primary key</param>
    /// <param name="environment">交易环境 / Trade environment</param>
    /// <returns>配置；该应用与环境下的可用配置不是恰好一条时为 null / The options, or null when the application and environment do not have exactly one usable candidate</returns>
    WeChatMiniGameOptions? Find(long applicationId, string environment);

    /// <summary>
    /// 读取该应用任一环境的配置（登录阶段环境尚未确定时使用）。
    /// </summary>
    /// <remarks>
    /// Reads the options of the application in any environment, used while the environment is still unknown during login.
    /// </remarks>
    /// <param name="applicationId">应用主键 / Application primary key</param>
    /// <returns>配置；该应用的可用配置不是恰好一条时为 null / The options, or null when the application does not have exactly one usable candidate</returns>
    WeChatMiniGameOptions? FindByApplication(long applicationId);

    /// <summary>
    /// 在接受任何渠道数据之前，按已验证的应用与分包确定配置。默认实现忽略分包，直接按应用读取。
    /// </summary>
    /// <remarks>
    /// Resolves the options by the verified application and package before any provider data is accepted. The default implementation ignores the package and reads by application.
    /// </remarks>
    /// <param name="applicationId">应用主键 / Application primary key</param>
    /// <param name="packageId">后台分包主键，可为 null / Admin package primary key, may be null</param>
    /// <returns>配置；无法唯一确定时为 null / The options, or null when they cannot be determined uniquely</returns>
    WeChatMiniGameOptions? FindForPackage(long applicationId, long? packageId) => FindByApplication(applicationId);
}
