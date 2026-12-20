namespace GameFrameX.Payment.Abstract;

/// <summary>
/// 支付配置提供器接口：按渠道名称读取渠道配置及其候选配置。
/// </summary>
/// <remarks>
/// Payment option setting provider interface: reads a channel's option setting and its candidate settings by channel name.
/// </remarks>
public interface IPaymentOptionSettingProvider
{
    /// <summary>
    /// 获取指定支付渠道的配置
    /// </summary>
    /// <remarks>
    /// Gets the option setting of the specified payment channel.
    /// </remarks>
    /// <param name="channelName">渠道名称 / Channel name</param>
    /// <returns>该渠道的首个候选配置；无匹配配置时返回 null / The first candidate setting of the channel, or null when no setting matches</returns>
    IPaymentOptionSetting GetOptionSetting(string channelName);

    /// <summary>
    /// 获取指定支付渠道的候选配置
    /// </summary>
    /// <remarks>
    /// Gets the candidate option settings of the specified payment channel.
    /// </remarks>
    /// <param name="channelName">渠道名称 / Channel name</param>
    /// <returns>该渠道的候选配置；无匹配配置时返回空序列 / The candidate settings of the channel, or an empty sequence when no setting matches</returns>
    IEnumerable<IPaymentOptionSetting> GetOptionSettings(string channelName);

    /// <summary>
    /// 获取指定类型的支付配置
    /// </summary>
    /// <remarks>
    /// Gets the option setting of the specified type.
    /// </remarks>
    /// <typeparam name="T">配置类型 / Option setting type</typeparam>
    /// <param name="channelName">渠道名称 / Channel name</param>
    /// <returns>指定类型的支付配置；无匹配配置或类型不匹配时返回 null / The option setting of the specified type, or null when no setting matches or the type does not match</returns>
    T GetOptionSetting<T>(string channelName) where T : class, IPaymentOptionSetting;

    /// <summary>
    /// 获取指定类型的候选支付配置
    /// </summary>
    /// <remarks>
    /// Gets the candidate option settings of the specified type.
    /// </remarks>
    /// <typeparam name="T">配置类型 / Option setting type</typeparam>
    /// <param name="channelName">渠道名称 / Channel name</param>
    /// <returns>指定类型的候选支付配置；无匹配配置时返回空序列 / The candidate settings of the specified type, or an empty sequence when no setting matches</returns>
    IEnumerable<T> GetOptionSettings<T>(string channelName) where T : class, IPaymentOptionSetting;
}