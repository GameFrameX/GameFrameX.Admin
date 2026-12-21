namespace GameFrameX.Payment.Abstract;

/// <summary>
/// 支付配置字段元数据标注，用于反射生成前端表单 schema
/// </summary>
/// <remarks>
/// Metadata attribute of a payment configuration field, used to generate the front-end form schema by reflection.
/// </remarks>
[AttributeUsage(AttributeTargets.Property)]
public class PaymentFieldAttribute : Attribute
{
    /// <summary>
    /// 字段显示名称
    /// </summary>
    /// <remarks>
    /// Gets or sets the display label of the field.
    /// </remarks>
    /// <value>字段显示名称 / Field display label</value>
    public string Label { get; set; } = null!;

    /// <summary>
    /// 是否为敏感字段（密钥/私钥/证书）
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the field is sensitive (key, private key or certificate).
    /// </remarks>
    /// <value>是否为敏感字段 / Whether the field is sensitive</value>
    public bool Sensitive { get; set; }

    /// <summary>
    /// 是否为多行大文本（证书/私钥/JSON 内容）
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the field is multi-line text (certificate, private key or JSON content).
    /// </remarks>
    /// <value>是否为多行大文本 / Whether the field is multi-line text</value>
    public bool Multiline { get; set; }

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
    /// 下拉选项原始值列表（如 "sandbox","production"）
    /// </summary>
    /// <remarks>
    /// Gets or sets the raw option values (such as "sandbox" and "production").
    /// </remarks>
    /// <value>下拉选项原始值列表 / Raw option values</value>
    public string[] Options { get; set; } = null!;

    /// <summary>
    /// 是否跳过该属性（只读 computed 属性不参与表单）
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the property is skipped (read-only computed properties are not part of the form).
    /// </remarks>
    /// <value>是否跳过该属性 / Whether the property is skipped</value>
    public bool Ignore { get; set; }

    /// <summary>此字段的持久化名称用于识别支付商户，改名需要同步历史版本兼容策略。</summary>
    public bool MerchantIdentity { get; set; }
}