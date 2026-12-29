using GameFrameX.Payment.Abstract.Interface;

namespace GameFrameX.Payment.Apple.Models;

/// <summary>
/// Apple 支付交易数据，即客户端上报的验证凭据。带收据数据时按 StoreKit 1 收据验证，只带交易号时按 StoreKit 2 交易验证。
/// </summary>
/// <remarks>
/// Apple payment transaction data, that is the verification credential reported by the client. With receipt data it is verified as a StoreKit 1 receipt; with only a transaction ID it is verified as a StoreKit 2 transaction.
/// </remarks>
public sealed class AppleTransactionData : ITransactionData
{
    /// <summary>
    /// 获取或设置用户 ID，对应订单的角色 ID。为空时不校验用户；不为空时必须与订单的角色 ID 一致，否则验证失败。
    /// </summary>
    /// <remarks>
    /// Gets or sets the user ID, which corresponds to the player ID of the order. The user is not checked when it is empty; when set it must match the order's player ID or verification fails.
    /// </remarks>
    /// <value>用户 ID / User ID</value>
    public string UserId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置商品编号（业务唯一编号）。渠道验证不读取此值，产品校验以 <see cref="ExpectedProductId"/> 与订单的商品编号为准。
    /// </summary>
    /// <remarks>
    /// Gets or sets the product id (the business-unique product identifier). Channel verification does not read this value; the product check relies on <see cref="ExpectedProductId"/> and the order's product id.
    /// </remarks>
    /// <value>商品编号 / Product id</value>
    public string ProductId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置订单 ID。为空时不校验订单；不为空时必须等于订单的订单号或订单主键，否则验证失败。
    /// </summary>
    /// <remarks>
    /// Gets or sets the order ID. The order is not checked when it is empty; when set it must equal the order number or the primary key of the order, otherwise verification fails.
    /// </remarks>
    /// <value>订单 ID / Order ID</value>
    public string OrderId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置 Base64 编码的收据数据（StoreKit 1）。不为空时走 verifyReceipt 验证路径；
    /// 为空时凭 <see cref="TransactionId"/> 走 App Store Server API 验证路径，两者同时为空则验证失败。
    /// </summary>
    /// <remarks>
    /// Gets or sets the Base64-encoded receipt data (StoreKit 1). When it is not empty the verifyReceipt path is used; when it is empty the App Store Server API path is used with <see cref="TransactionId"/>, and verification fails when both are empty.
    /// </remarks>
    /// <value>收据数据 / Receipt data</value>
    public string ReceiptData { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置 Apple 交易号。收据路径用它定位收据中的应用内购买记录，Server API 路径用它拉取交易，两条路径都以它作为幂等键。
    /// </summary>
    /// <remarks>
    /// Gets or sets the Apple transaction ID. The receipt path uses it to locate the in-app purchase record in the receipt and the Server API path uses it to fetch the transaction; both paths use it as the idempotency key.
    /// </remarks>
    /// <value>交易 ID / Transaction ID</value>
    public string TransactionId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置期望的产品 ID（Apple 商品编号）。不为空时交易的产品 ID 必须与之一致；
    /// 为空时改用订单的商品编号，两者都为空则跳过产品校验。
    /// </summary>
    /// <remarks>
    /// Gets or sets the expected product ID (the Apple product identifier). When it is not empty the transaction's product ID must match it; when it is empty the order's product id is used instead, and the product check is skipped when both are empty.
    /// </remarks>
    /// <value>期望的产品 ID / Expected product ID</value>
    public string? ExpectedProductId { get; set; }

    /// <summary>
    /// 获取或设置一个值，指示客户端是否声明本次购买发生在沙盒环境。收据路径下只并入验证结果的沙盒标记；
    /// 环境一致性以 Apple 返回的环境与订单的沙盒标记比对为准。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the client declares that the purchase happened in the sandbox environment. On the receipt path it is only merged into the sandbox flag of the verification result; environment consistency is checked between the environment returned by Apple and the order's sandbox flag.
    /// </remarks>
    /// <value>客户端声明为沙盒环境时为 <c>true</c>；否则为 <c>false</c> / <c>true</c> when the client declares the sandbox environment; otherwise <c>false</c></value>
    public bool IsSandbox { get; set; }

    /// <summary>
    /// 获取或设置期望的原始交易号。仅收据路径使用：不为空时必须与交易记录的原始交易号一致，否则验证失败。
    /// </summary>
    /// <remarks>
    /// Gets or sets the expected original transaction ID. Used only by the receipt path: when it is not empty it must match the original transaction ID of the purchase record, otherwise verification fails.
    /// </remarks>
    /// <value>期望的原始交易号 / Expected original transaction ID</value>
    public string? OriginalTransactionId { get; set; }

    /// <summary>
    /// 获取或设置期望的购买数量。渠道验证不读取此值。
    /// </summary>
    /// <remarks>
    /// Gets or sets the expected purchase quantity. Channel verification does not read this value.
    /// </remarks>
    /// <value>期望的购买数量 / Expected purchase quantity</value>
    public int? ExpectedQuantity { get; set; }

    /// <summary>
    /// 获取或设置验证时间戳。渠道验证不读取此值。
    /// </summary>
    /// <remarks>
    /// Gets or sets the verification timestamp. Channel verification does not read this value.
    /// </remarks>
    /// <value>验证时间戳 / Verification timestamp</value>
    public DateTime? VerificationTime { get; set; }
}