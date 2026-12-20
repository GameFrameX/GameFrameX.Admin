namespace GameFrameX.Payment.Abstract;

/// <summary>
/// 字段下拉选项
/// </summary>
/// <remarks>
/// A drop-down option of a field.
/// </remarks>
public class PaymentConfigOption
{
    /// <summary>
    /// 选项值
    /// </summary>
    /// <remarks>
    /// Gets or sets the option value.
    /// </remarks>
    /// <value>选项值 / Option value</value>
    public string Value { get; set; } = null!;

    /// <summary>
    /// 选项显示名称
    /// </summary>
    /// <remarks>
    /// Gets or sets the display label of the option.
    /// </remarks>
    /// <value>选项显示名称 / Option display label</value>
    public string Label { get; set; } = null!;
}