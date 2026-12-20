namespace GameFrameX.Payment.Abstract;

/// <summary>
/// 支付配置字段描述
/// </summary>
/// <remarks>
/// Describes a payment configuration field.
/// </remarks>
public class PaymentConfigField
{
    /// <summary>
    /// 字段键，与 Option 类属性名严格一致
    /// </summary>
    /// <remarks>
    /// Gets or sets the field key, which must match the property name of the option setting class exactly.
    /// </remarks>
    /// <value>字段键 / Field key</value>
    public string Key { get; set; } = null!;

    /// <summary>
    /// 显示名称
    /// </summary>
    /// <remarks>
    /// Gets or sets the display label.
    /// </remarks>
    /// <value>显示名称 / Display label</value>
    public string Label { get; set; } = null!;

    /// <summary>
    /// 字段类型：text | secret | multiline | number | bool | select
    /// </summary>
    /// <remarks>
    /// Gets or sets the field type: text, secret, multiline, number, bool or select.
    /// </remarks>
    /// <value>字段类型（text、secret、multiline、number、bool、select） / Field type (text, secret, multiline, number, bool, select)</value>
    public string Type { get; set; } = null!;

    /// <summary>
    /// 是否必填
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the field is required.
    /// </remarks>
    /// <value>是否必填 / Whether the field is required</value>
    public bool Required { get; set; }

    /// <summary>
    /// 帮助文案
    /// </summary>
    /// <remarks>
    /// Gets or sets the help text.
    /// </remarks>
    /// <value>帮助文案 / Help text</value>
    public string Help { get; set; } = null!;

    /// <summary>
    /// 默认值
    /// </summary>
    /// <remarks>
    /// Gets or sets the default value.
    /// </remarks>
    /// <value>默认值 / Default value</value>
    public object Default { get; set; } = null!;

    /// <summary>
    /// 下拉选项（仅 select 类型）
    /// </summary>
    /// <remarks>
    /// Gets or sets the drop-down options (select type only).
    /// </remarks>
    /// <value>下拉选项 / Drop-down options</value>
    public List<PaymentConfigOption> Options { get; set; } = null!;
}