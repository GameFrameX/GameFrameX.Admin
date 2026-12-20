// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using GameFrameX.Payment.Abstract.Interface;

namespace GameFrameX.Payment.Abstract.Models;

/// <summary>
/// 空验票结果：属性均为类型默认值的占位实现，不代表任何真实的收据验证结果。
/// </summary>
/// <remarks>
/// Empty verify-receipt result: a placeholder implementation whose properties hold their default values and which never represents a real receipt verification result.
/// </remarks>
internal sealed class EmptyPaymentVerifyReceiptResponse : IPaymentVerifyReceiptResponse
{
    /// <summary>
    /// 是否验证成功；占位实现默认为 <c>false</c>。
    /// </summary>
    /// <remarks>
    /// Gets or sets whether verification succeeded; defaults to <c>false</c> in this placeholder implementation.
    /// </remarks>
    /// <value>是否验证成功 / Whether verification succeeded</value>
    public bool IsSuccess { get; set; }

    /// <summary>
    /// 商品 SKU 标识；占位实现默认为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the product SKU; defaults to an empty string in this placeholder implementation.
    /// </remarks>
    /// <value>商品 SKU 标识 / Product SKU</value>
    public string Sku { get; set; } = string.Empty;

    /// <summary>
    /// 角色 ID；占位实现默认为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the player ID; defaults to an empty string in this placeholder implementation.
    /// </remarks>
    /// <value>角色 ID / Player ID</value>
    public string PlayerId { get; set; } = string.Empty;

    /// <summary>
    /// 订单 ID；占位实现默认为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the order ID; defaults to an empty string in this placeholder implementation.
    /// </remarks>
    /// <value>订单 ID / Order ID</value>
    public string OrderId { get; set; } = string.Empty;

    /// <summary>
    /// 支付渠道交易号；占位实现默认为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the payment channel transaction ID; defaults to an empty string in this placeholder implementation.
    /// </remarks>
    /// <value>支付渠道交易号 / Payment channel transaction ID</value>
    public string ChannelTransactionId { get; set; } = string.Empty;

    /// <summary>
    /// 商户订单号；占位实现默认为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the merchant order number; defaults to an empty string in this placeholder implementation.
    /// </remarks>
    /// <value>商户订单号 / Merchant order number</value>
    public string MerchantOrderId { get; set; } = string.Empty;

    /// <summary>
    /// 账号 ID；占位实现默认为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the account ID; defaults to an empty string in this placeholder implementation.
    /// </remarks>
    /// <value>账号 ID / Account ID</value>
    public string AccountId { get; set; } = string.Empty;

    /// <summary>
    /// 支付金额；占位实现默认为 0。
    /// </summary>
    /// <remarks>
    /// Gets or sets the payment amount; defaults to 0 in this placeholder implementation.
    /// </remarks>
    /// <value>支付金额 / Payment amount</value>
    public decimal Amount { get; set; }

    /// <summary>
    /// 币种代码；占位实现默认为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the currency code; defaults to an empty string in this placeholder implementation.
    /// </remarks>
    /// <value>币种代码 / Currency code</value>
    public string Currency { get; set; } = string.Empty;

    /// <summary>
    /// 是否为沙盒环境；占位实现默认为 <c>false</c>。
    /// </summary>
    /// <remarks>
    /// Gets or sets whether the sandbox environment is used; defaults to <c>false</c> in this placeholder implementation.
    /// </remarks>
    /// <value>是否为沙盒环境 / Whether the sandbox environment is used</value>
    public bool IsSandbox { get; set; }

    /// <summary>
    /// 渠道或订单状态；占位实现默认为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the channel or order status; defaults to an empty string in this placeholder implementation.
    /// </remarks>
    /// <value>渠道或订单状态 / Channel or order status</value>
    public string OrderStatus { get; set; } = string.Empty;

    /// <summary>
    /// 幂等键；占位实现默认为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the idempotency key; defaults to an empty string in this placeholder implementation.
    /// </remarks>
    /// <value>幂等键 / Idempotency key</value>
    public string IdempotencyKey { get; set; } = string.Empty;
}