// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using GameFrameX.Payment.Abstract.Interface;

namespace GameFrameX.Payment.Abstract;

/// <summary>
/// 表示创建订单的基础结果信息；各支付渠道的下单结果类从该类派生，并按需重写属性。
/// </summary>
/// <remarks>
/// Represents the base result information of order creation; the create-order result class of each payment channel derives from it and overrides properties as needed.
/// </remarks>
public class BaseCreateOrderResponse : IPaymentCreateOrderResponse
{
    /// <summary>
    /// 是否需要支付。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the order needs to be paid; defaults to <c>false</c>.
    /// </remarks>
    /// <value>是否需要支付 / Whether the order needs to be paid</value>
    public virtual bool IsNeedPay { get; set; }

    /// <summary>
    /// 商品的 SKU（库存单位）标识。
    /// </summary>
    /// <remarks>
    /// Gets or sets the SKU (stock keeping unit) of the product; defaults to an empty string.
    /// </remarks>
    /// <value>商品 SKU（库存单位）标识 / Product SKU (stock keeping unit)</value>
    public virtual string Sku { get; set; } = string.Empty;

    /// <summary>
    /// 角色 ID。必须设置，表示下单用户的角色标识。
    /// </summary>
    /// <remarks>
    /// Gets or sets the player ID. It must be set and identifies the role that placed the order; defaults to an empty string.
    /// </remarks>
    /// <value>角色 ID / Player ID</value>
    public virtual string PlayerId { get; set; } = string.Empty;

    /// <summary>
    /// 支付令牌（用于后续支付验证或处理的令牌）。
    /// </summary>
    /// <remarks>
    /// Gets or sets the payment token used for subsequent payment verification or processing; defaults to an empty string.
    /// </remarks>
    /// <value>支付令牌 / Payment token</value>
    public virtual string Token { get; set; } = string.Empty;

    /// <summary>
    /// 账号 ID。可能为空或未设置，具体取决于支付渠道的实现。
    /// </summary>
    /// <remarks>
    /// Gets or sets the account ID. It may be empty or unset depending on the payment channel implementation; defaults to an empty string.
    /// </remarks>
    /// <value>账号 ID / Account ID</value>
    public virtual string AccountId { get; set; } = string.Empty;

    /// <summary>
    /// 订单 ID（下单后生成的唯一订单标识）。可能不存在于某些支付方式中。
    /// </summary>
    /// <remarks>
    /// Gets or sets the order ID, the unique order identifier generated after ordering. It may be absent in some payment methods; defaults to an empty string.
    /// </remarks>
    /// <value>订单 ID / Order ID</value>
    public virtual string OrderId { get; set; } = string.Empty;
}