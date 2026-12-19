using GameFrameX.Client.Api.GamePurchaseOrder.Services;
using Microsoft.Extensions.Options;

namespace GameFrameX.Client.Api.GamePurchaseOrder.WeChatMiniGame;

/// <summary>
/// 微信小游戏虚拟支付配置的读取入口。配置来自宿主配置节，未配置或不可用的应用一律按渠道不可用处理。
/// </summary>
public interface IWeChatMiniGameOptionsProvider
{
    /// <summary>
    /// 读取指定应用与环境的配置。
    /// </summary>
    /// <param name="applicationId">应用主键 / Application primary key</param>
    /// <param name="environment">交易环境 / Trade environment</param>
    /// <returns>配置；不存在返回 null / Options, or null when absent</returns>
    WeChatMiniGameOptions? Find(long applicationId, string environment);

    /// <summary>
    /// 读取该应用任一环境的配置（登录阶段环境尚未确定时使用）。
    /// </summary>
    /// <param name="applicationId">应用主键 / Application primary key</param>
    /// <returns>配置；不存在返回 null / Options, or null when absent</returns>
    WeChatMiniGameOptions? FindByApplication(long applicationId);

    /// <summary>Resolve the verified application and package before accepting any provider data.</summary>
    WeChatMiniGameOptions? FindForPackage(long applicationId, long? packageId) => FindByApplication(applicationId);
}
