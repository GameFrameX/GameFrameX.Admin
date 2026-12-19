namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

/// <summary>
/// 一笔渠道支付事实（来自渠道回调或 Admin 主动查单），只包含渠道权威给出的字段。
/// </summary>
/// <remarks>
/// One channel payment fact (from a channel callback or an Admin-initiated query), containing only fields the channel authoritatively provides.
/// </remarks>
public sealed record PurchaseOrderPaymentFact
{
    /// <summary>验真回调携带的商品号。</summary>
    public string? ProductId { get; init; }

    /// <summary>验真回调中的付款人摘要。</summary>
    public string? PayerDigest { get; init; }

    /// <summary>支付渠道。</summary>
    /// <remarks>Payment channel.</remarks>
    public string Channel { get; init; } = string.Empty;

    public string MerchantScope { get; init; } = string.Empty;

    /// <summary>渠道回调携带的商户单号（本服务生成的公开单号）。</summary>
    /// <remarks>Merchant order number carried by the callback (the public order identifier issued here).</remarks>
    public string? OutTradeNo { get; init; }

    /// <summary>渠道交易号。</summary>
    /// <remarks>Channel transaction identifier.</remarks>
    public string ProviderTransactionId { get; init; } = string.Empty;

    /// <summary>实付金额（整数最小货币单位）。</summary>
    /// <remarks>Amount paid in integer minor currency units.</remarks>
    public long AmountMinor { get; init; }

    /// <summary>ISO 4217 币种。</summary>
    /// <remarks>ISO 4217 currency.</remarks>
    public string Currency { get; init; } = string.Empty;

    /// <summary>渠道支付成功时间（UTC Unix 秒）。</summary>
    /// <remarks>Channel payment success time (UTC Unix seconds).</remarks>
    public long PaidAt { get; init; }

    /// <summary>回调原文留档（脱敏 JSON，可空）。</summary>
    /// <remarks>Archived raw callback (redacted JSON, optional).</remarks>
    public string? RawPayloadJson { get; init; }
}

