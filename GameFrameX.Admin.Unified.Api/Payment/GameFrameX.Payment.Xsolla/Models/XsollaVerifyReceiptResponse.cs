// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using GameFrameX.Payment.Abstract.Interface;

namespace GameFrameX.Payment.Xsolla.Models;

/// <summary>
/// Xsolla 支付回执验证结果，实现 <see cref="IPaymentVerifyReceiptResponse"/> 接口。
/// </summary>
/// <remarks>
/// The Xsolla payment receipt verification result, implementing <see cref="IPaymentVerifyReceiptResponse"/>.
/// <para>When verification succeeds, OrderId, TransactionId, ChannelTransactionId and IdempotencyKey all carry the Xsolla transaction ID, and TransactionStatus and OrderStatus both carry the raw Xsolla status.</para>
/// </remarks>
public class XsollaVerifyReceiptResponse : IPaymentVerifyReceiptResponse
{
    /// <summary>
    /// 是否验证成功。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether verification succeeded.
    /// </remarks>
    /// <value>是否验证成功 / Whether verification succeeded</value>
    public bool IsSuccess { get; set; }

    /// <summary>
    /// 商品编号（业务唯一编号），取交易中第一个商品的 sku（边界映射）；交易没有商品时为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the product id (the business-unique product identifier), taken from the first item sku of the transaction (boundary mapping); an empty string when the transaction has no items.
    /// </remarks>
    /// <value>商品编号 / Product id</value>
    public string ProductId { get; set; } = string.Empty;

    /// <summary>
    /// 角色 ID，取交易中的用户 ID。
    /// </summary>
    /// <remarks>
    /// Gets or sets the player ID, taken from the user ID of the transaction.
    /// </remarks>
    /// <value>角色 ID / Player ID</value>
    public string PlayerId { get; set; } = string.Empty;

    /// <summary>
    /// 订单 ID，验证时填充为 Xsolla 交易 ID。
    /// </summary>
    /// <remarks>
    /// Gets or sets the order ID, filled with the Xsolla transaction ID during verification.
    /// </remarks>
    /// <value>订单 ID / Order ID</value>
    public string OrderId { get; set; } = string.Empty;

    /// <summary>
    /// Xsolla 交易 ID。
    /// </summary>
    /// <remarks>
    /// Gets or sets the Xsolla transaction ID.
    /// </remarks>
    /// <value>Xsolla 交易 ID / Xsolla transaction ID</value>
    public string TransactionId { get; set; } = string.Empty;

    /// <summary>
    /// 支付渠道交易号，即 Xsolla 交易 ID。
    /// </summary>
    /// <remarks>
    /// Gets or sets the channel transaction ID, which is the Xsolla transaction ID.
    /// </remarks>
    /// <value>支付渠道交易号 / Channel transaction ID</value>
    public string ChannelTransactionId { get; set; } = string.Empty;

    /// <summary>
    /// 商户订单号，取订单实体上的订单 ID。
    /// </summary>
    /// <remarks>
    /// Gets or sets the merchant order number, taken from the order ID on the order entity.
    /// </remarks>
    /// <value>商户订单号 / Merchant order number</value>
    public string MerchantOrderId { get; set; } = string.Empty;

    /// <summary>
    /// 账号 ID，取交易中的用户 ID。
    /// </summary>
    /// <remarks>
    /// Gets or sets the account ID, taken from the user ID of the transaction.
    /// </remarks>
    /// <value>账号 ID / Account ID</value>
    public string AccountId { get; set; } = string.Empty;

    /// <summary>
    /// 外部订单 ID，即游戏侧的订单号。
    /// </summary>
    /// <remarks>
    /// Gets or sets the external order ID, which is the order number on the game side.
    /// </remarks>
    /// <value>外部订单 ID / External order ID</value>
    public string ExternalId { get; set; } = string.Empty;

    /// <summary>
    /// 交易金额。
    /// </summary>
    /// <remarks>
    /// Gets or sets the transaction amount.
    /// </remarks>
    /// <value>交易金额 / Transaction amount</value>
    public decimal Amount { get; set; }

    /// <summary>
    /// 货币代码。
    /// </summary>
    /// <remarks>
    /// Gets or sets the currency code.
    /// </remarks>
    /// <value>货币代码 / Currency code</value>
    public string Currency { get; set; } = string.Empty;

    /// <summary>
    /// 交易状态，为 Xsolla 的原始状态字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the transaction status as the raw Xsolla status string.
    /// </remarks>
    /// <value>交易状态 / Transaction status</value>
    public string TransactionStatus { get; set; } = string.Empty;

    /// <summary>
    /// 订单状态，与交易状态相同。
    /// </summary>
    /// <remarks>
    /// Gets or sets the order status, which is the same as the transaction status.
    /// </remarks>
    /// <value>订单状态 / Order status</value>
    public string OrderStatus { get; set; } = string.Empty;

    /// <summary>
    /// 幂等键，验证时填充为 Xsolla 交易 ID。
    /// </summary>
    /// <remarks>
    /// Gets or sets the idempotency key, filled with the Xsolla transaction ID during verification.
    /// </remarks>
    /// <value>幂等键 / Idempotency key</value>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>
    /// 交易时间，取交易的更新时间。
    /// </summary>
    /// <remarks>
    /// Gets or sets the transaction time, taken from the last update time of the transaction.
    /// </remarks>
    /// <value>交易时间 / Transaction time</value>
    public DateTime TransactionTime { get; set; }

    /// <summary>
    /// 是否为沙盒环境。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the transaction belongs to the sandbox environment.
    /// </remarks>
    /// <value>是否为沙盒环境 / Whether the transaction belongs to the sandbox environment</value>
    public bool IsSandbox { get; set; }

    /// <summary>
    /// 用户邮箱。
    /// </summary>
    /// <remarks>
    /// Gets or sets the user email address.
    /// </remarks>
    /// <value>用户邮箱 / User email address</value>
    public string UserEmail { get; set; } = string.Empty;

    /// <summary>
    /// 购买的商品列表。
    /// </summary>
    /// <remarks>
    /// Gets or sets the list of purchased items.
    /// </remarks>
    /// <value>购买的商品列表 / List of purchased items</value>
    public List<XsollaVerifyReceiptItem> Items { get; set; } = new();
}