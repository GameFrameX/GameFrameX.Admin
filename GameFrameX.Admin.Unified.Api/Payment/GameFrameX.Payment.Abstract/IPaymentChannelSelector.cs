namespace GameFrameX.Payment.Abstract;

/// <summary>
/// 支付渠道选择器接口：按国家/地区、平台与首选渠道挑选可用的支付渠道。
/// </summary>
/// <remarks>
/// Payment channel selector interface: chooses an available payment channel by country/region, platform and preferred channel.
/// </remarks>
public interface IPaymentChannelSelector
{
#pragma warning disable CS8625 // 可选渠道过滤参数，null 表示不限定
    /// <summary>
    /// 根据条件选择最佳支付渠道
    /// </summary>
    /// <remarks>
    /// Selects the best payment channel by the given conditions.
    /// </remarks>
    /// <param name="country">国家/地区代码，null 表示不限定 / Country/region code; null means no restriction</param>
    /// <param name="platform">平台，null 表示不限定 / Platform; null means no restriction</param>
    /// <param name="preferredChannel">首选渠道，可用时直接返回 / Preferred channel, returned directly when it is available</param>
    /// <returns>推荐的支付渠道名称；首选渠道不可用时取第一个可用渠道，无可用渠道时返回 null / The recommended channel name: the first available channel when the preferred one is unavailable, or null when no channel is available</returns>
    string SelectBestChannel(string country = null, string platform = null, string preferredChannel = null);

    /// <summary>
    /// 获取可用的支付渠道列表
    /// </summary>
    /// <remarks>
    /// Gets the list of available payment channels.
    /// </remarks>
    /// <param name="country">国家/地区代码，null 表示不限定 / Country/region code; null means no restriction</param>
    /// <param name="platform">平台，null 表示不限定 / Platform; null means no restriction</param>
    /// <returns>可用的支付渠道列表 / The list of available payment channels</returns>
    IEnumerable<string> GetAvailableChannels(string country = null, string platform = null);

    /// <summary>
    /// 检查指定渠道是否可用
    /// </summary>
    /// <remarks>
    /// Checks whether the specified channel is available.
    /// </remarks>
    /// <param name="channelName">渠道名称 / Channel name</param>
    /// <param name="country">国家/地区代码，null 表示不限定 / Country/region code; null means no restriction</param>
    /// <param name="platform">平台，null 表示不限定 / Platform; null means no restriction</param>
    /// <returns>渠道已注册且配置可用时返回 <c>true</c>；否则返回 <c>false</c> / <c>true</c> when the channel is registered and its setting is available; otherwise <c>false</c></returns>
    bool IsChannelAvailable(string channelName, string country = null, string platform = null);
#pragma warning restore CS8625
}