namespace GameFrameX.Payment.Abstract;

/// <summary>
/// 支付配置 schema
/// </summary>
/// <remarks>
/// Payment configuration schema.
/// </remarks>
public class PaymentConfigSchema
{
    /// <summary>
    /// 渠道标识
    /// </summary>
    /// <remarks>
    /// Gets or sets the channel identifier.
    /// </remarks>
    /// <value>渠道标识 / Channel identifier</value>
    public string Channel { get; set; } = null!;

    /// <summary>
    /// 渠道显示名称
    /// </summary>
    /// <remarks>
    /// Gets or sets the display label of the channel.
    /// </remarks>
    /// <value>渠道显示名称 / Channel display label</value>
    public string Label { get; set; } = null!;

    /// <summary>
    /// 字段列表
    /// </summary>
    /// <remarks>
    /// Gets or sets the field list.
    /// </remarks>
    /// <value>字段列表 / Field list</value>
    public List<PaymentConfigField> Fields { get; set; } = null!;
}