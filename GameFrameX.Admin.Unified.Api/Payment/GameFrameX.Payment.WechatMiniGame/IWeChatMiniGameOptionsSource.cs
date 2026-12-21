namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 微信小游戏虚拟支付配置的来源。由宿主实现（绑定宿主配置节），渠道程序集只消费该只读列表，不引用宿主的配置类型。
/// </summary>
/// <remarks>
/// Source of the WeChat mini-game virtual payment options. The host implements it over its own configuration section so the channel assembly never references host option types.
/// </remarks>
public interface IWeChatMiniGameOptionsSource
{
    /// <summary>
    /// 按应用与环境登记的微信小游戏虚拟支付配置。
    /// </summary>
    /// <remarks>
    /// WeChat mini-game virtual payment options registered per application and environment.
    /// </remarks>
    /// <value>按应用与环境登记的微信小游戏虚拟支付配置列表 / WeChat mini-game virtual payment options registered per application and environment</value>
    IReadOnlyList<WeChatMiniGameOptions> WeChatMiniGames { get; }
}
