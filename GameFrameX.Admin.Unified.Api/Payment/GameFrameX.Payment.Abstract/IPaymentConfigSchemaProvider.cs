namespace GameFrameX.Payment.Abstract;

/// <summary>
/// 支付配置 schema 提供器接口：为前端配置表单提供各渠道的字段描述与渠道清单。
/// </summary>
/// <remarks>
/// Payment configuration schema provider interface: supplies the per-channel field schema for front-end configuration forms and the channel list.
/// </remarks>
public interface IPaymentConfigSchemaProvider
{
    /// <summary>
    /// 获取指定渠道的字段 schema
    /// </summary>
    /// <remarks>
    /// Gets the field schema of the specified channel.
    /// </remarks>
    /// <param name="channelName">渠道名称 / Channel name</param>
    /// <returns>该渠道的字段 schema；渠道不存在时返回 null / The field schema of the channel, or null when the channel does not exist</returns>
    PaymentConfigSchema GetSchema(string channelName);

    /// <summary>
    /// 获取所有支持渠道的清单
    /// </summary>
    /// <remarks>
    /// Gets the list of all supported channels.
    /// </remarks>
    /// <returns>渠道清单 / The channel list</returns>
    List<PaymentConfigChannel> GetChannels();
}