namespace GameFrameX.Payment.Abstract;

/// <summary>
/// 支付渠道清单项
/// </summary>
/// <remarks>
/// A payment channel list item.
/// </remarks>
public class PaymentConfigChannel
{
    /// <summary>
    /// 渠道值
    /// </summary>
    /// <remarks>
    /// Gets or sets the channel value.
    /// </remarks>
    /// <value>渠道值 / Channel value</value>
    public string Value { get; set; } = null!;

    /// <summary>
    /// 渠道显示名称
    /// </summary>
    /// <remarks>
    /// Gets or sets the display label of the channel.
    /// </remarks>
    /// <value>渠道显示名称 / Channel display label</value>
    public string Label { get; set; } = null!;
}