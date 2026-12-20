namespace GameFrameX.Payment.Abstract;

/// <summary>
/// 标注一个支付渠道的 Option 配置类，声明其渠道标识与展示名称。
/// <para><see cref="Name"/> 必须与该渠道 <see cref="IPaymentChannelHandler.ChannelName"/> 严格对齐（按大小写不敏感比较），
/// 渠道名是贯穿 Schema 查询、配置反序列化、订单回调的稳定路由键，任一处不一致都会导致配置无法被正确读取。</para>
/// <para>由 <see cref="PaymentChannelRegistry"/> 在首次访问时反射收集，作为渠道绑定的唯一事实来源，
/// Schema 查询与配置反序列化因此无需各自维护渠道映射。</para>
/// </summary>
/// <remarks>
/// Marks the option setting class of a payment channel and declares its channel name and display label.
/// <para><see cref="Name"/> must match <see cref="IPaymentChannelHandler.ChannelName"/> of the channel (compared case-insensitively):
/// the channel name is the stable routing key shared by schema lookup, setting deserialization and order callbacks, and any mismatch leaves the setting unreadable.</para>
/// <para><see cref="PaymentChannelRegistry"/> collects it by reflection on first access as the single source of truth for channel bindings,
/// so schema lookup and setting deserialization keep no channel mapping of their own.</para>
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public class PaymentChannelAttribute : Attribute
{
    /// <summary>
    /// 渠道唯一标识（如 apple/google/xsolla/alipay），与对应 <see cref="IPaymentChannelHandler.ChannelName"/> 对齐。
    /// </summary>
    /// <remarks>
    /// Gets the unique channel identifier (such as apple, google, xsolla or alipay), aligned with the corresponding <see cref="IPaymentChannelHandler.ChannelName"/>.
    /// </remarks>
    /// <value>渠道唯一标识 / Unique channel identifier</value>
    public string Name { get; }

    /// <summary>
    /// 渠道展示名称，供前端下拉、列表使用。
    /// </summary>
    /// <remarks>
    /// Gets the display label of the channel, used by front-end drop-downs and lists.
    /// </remarks>
    /// <value>渠道展示名称 / Channel display label</value>
    public string Label { get; }

    /// <summary>
    /// 初始化 <see cref="PaymentChannelAttribute"/> 类的新实例。
    /// </summary>
    /// <remarks>
    /// Initializes a new instance of the <see cref="PaymentChannelAttribute"/> class.
    /// </remarks>
    /// <param name="name">渠道唯一标识，与对应 <see cref="IPaymentChannelHandler.ChannelName"/> 对齐 / Unique channel identifier, aligned with the corresponding <see cref="IPaymentChannelHandler.ChannelName"/></param>
    /// <param name="label">渠道展示名称 / Channel display label</param>
    public PaymentChannelAttribute(string name, string label)
    {
        Name = name;
        Label = label;
    }
}