using GameFrameX.Payment.Abstract.Interface;

namespace GameFrameX.Payment.Xsolla.Models;

/// <summary>
/// Xsolla 交易数据：验票时用于定位 Xsolla 交易并校验的凭证。
/// </summary>
/// <remarks>
/// Xsolla transaction data: the credentials used to locate and check an Xsolla transaction during receipt verification.
/// <para>The transaction is located by ExternalId first and by TransactionId as a fallback. Amount, Currency, UserId and ProductId are optional checks; Status and TransactionTime are not read by verification.</para>
/// </remarks>
public class XsollaTransactionData : ITransactionData
{
    /// <summary>
    /// 交易 ID，即 Xsolla 交易 ID 的字符串形式；未提供外部订单 ID 或按其查不到时使用。
    /// </summary>
    /// <remarks>
    /// Gets or sets the transaction ID, the string form of the Xsolla transaction ID; used when no external order ID is supplied or none is found by it.
    /// </remarks>
    /// <value>交易 ID / Transaction ID</value>
    public string TransactionId { get; set; } = string.Empty;

    /// <summary>
    /// 外部订单 ID，即游戏侧订单号，验票时优先用它查询交易。
    /// </summary>
    /// <remarks>
    /// Gets or sets the external order ID, the order number on the game side; verification looks the transaction up by it first.
    /// </remarks>
    /// <value>外部订单 ID / External order ID</value>
    public string ExternalId { get; set; } = string.Empty;

    /// <summary>
    /// 用户 ID，为空时不校验。
    /// </summary>
    /// <remarks>
    /// Gets or sets the user ID; not checked when empty.
    /// </remarks>
    /// <value>用户 ID / User ID</value>
    public string UserId { get; set; } = string.Empty;

    /// <summary>
    /// 交易状态，当前验票实现不使用。
    /// </summary>
    /// <remarks>
    /// Gets or sets the transaction status; not used by the current verification implementation.
    /// </remarks>
    /// <value>交易状态 / Transaction status</value>
    public string Status { get; set; } = string.Empty;

    /// <summary>
    /// 交易金额，大于 0 时与 Xsolla 交易金额比对（容差 0.01）。
    /// </summary>
    /// <remarks>
    /// Gets or sets the transaction amount; when greater than 0 it is compared with the Xsolla transaction amount (tolerance 0.01).
    /// </remarks>
    /// <value>交易金额 / Transaction amount</value>
    public decimal Amount { get; set; }

    /// <summary>
    /// 货币代码，为空时不校验。
    /// </summary>
    /// <remarks>
    /// Gets or sets the currency code; not checked when empty.
    /// </remarks>
    /// <value>货币代码 / Currency code</value>
    public string Currency { get; set; } = string.Empty;

    /// <summary>
    /// 商品编号（业务唯一编号，与 Xsolla 商品 sku 同一字符串），为空时不校验。
    /// </summary>
    /// <remarks>
    /// Gets or sets the product id (the business-unique product identifier, the same string as the Xsolla item sku); not checked when empty.
    /// </remarks>
    /// <value>商品编号 / Product id</value>
    public string ProductId { get; set; } = string.Empty;

    /// <summary>
    /// 交易时间，当前验票实现不使用。
    /// </summary>
    /// <remarks>
    /// Gets or sets the transaction time; not used by the current verification implementation.
    /// </remarks>
    /// <value>交易时间 / Transaction time</value>
    public DateTime TransactionTime { get; set; }

    /// <summary>
    /// 是否为沙盒环境，决定查询正式还是沙盒的交易接口。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the sandbox environment is used, which decides whether the production or the sandbox transaction API is queried.
    /// </remarks>
    /// <value>是否为沙盒环境 / Whether the sandbox environment is used</value>
    public bool IsSandbox { get; set; }
}