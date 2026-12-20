namespace GameFrameX.Payment.Abstract;

/// <summary>
/// 支付渠道工厂接口：按渠道名称解析支付渠道处理器及其配置。
/// </summary>
/// <remarks>
/// Payment channel factory interface: resolves payment channel handlers and their option settings by channel name.
/// </remarks>
public interface IPaymentChannelFactory
{
    /// <summary>
    /// 获取支付渠道处理器
    /// </summary>
    /// <remarks>
    /// Gets the payment channel handler.
    /// </remarks>
    /// <param name="channelName">渠道名称 / Channel name</param>
    /// <returns>已注册的支付渠道处理器；该渠道未注册时返回 null / The registered payment channel handler, or null when the channel is not registered</returns>
    IPaymentChannelHandler GetHandler(string channelName);

    /// <summary>
    /// 检查是否支持指定的支付渠道
    /// </summary>
    /// <remarks>
    /// Checks whether the specified payment channel is supported.
    /// </remarks>
    /// <param name="channelName">渠道名称 / Channel name</param>
    /// <returns>已注册该渠道的处理器时返回 <c>true</c>；否则返回 <c>false</c> / <c>true</c> when a handler is registered for the channel; otherwise <c>false</c></returns>
    bool IsSupported(string channelName);

    /// <summary>
    /// 获取所有支持的支付渠道名称
    /// </summary>
    /// <remarks>
    /// Gets the names of all supported payment channels.
    /// </remarks>
    /// <returns>已注册的支付渠道名称集合 / The names of all registered payment channels</returns>
    IEnumerable<string> GetSupportedChannels();

    /// <summary>
    /// 获取支付渠道配置
    /// </summary>
    /// <remarks>
    /// Gets the option setting of a payment channel.
    /// </remarks>
    /// <param name="channelName">渠道名称 / Channel name</param>
    /// <returns>该渠道的首个候选配置；无匹配配置时返回 null / The first candidate setting of the channel, or null when no setting matches</returns>
    IPaymentOptionSetting GetOptionSetting(string channelName);

    /// <summary>
    /// 获取支付渠道候选配置
    /// </summary>
    /// <remarks>
    /// Gets the candidate option settings of a payment channel.
    /// </remarks>
    /// <param name="channelName">渠道名称 / Channel name</param>
    /// <returns>该渠道的候选配置；无匹配配置时返回空序列 / The candidate settings of the channel, or an empty sequence when no setting matches</returns>
    IEnumerable<IPaymentOptionSetting> GetOptionSettings(string channelName);
}