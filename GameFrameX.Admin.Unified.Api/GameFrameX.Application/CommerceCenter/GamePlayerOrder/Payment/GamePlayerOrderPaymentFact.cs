namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

/// <summary>
/// 一笔渠道支付事实（来自渠道回调、旧渠道回执验真或 Admin 主动查单），只包含渠道权威给出的字段与回调解析出的归属。
/// 统一支付确认核心在事务内以它核对订单：渠道、分包归属、币种、金额与商品 / 付款人摘要全等才确认。
/// </summary>
/// <remarks>
/// One channel payment fact (from a channel callback, a legacy receipt verification or an Admin-initiated query), containing only fields the
/// channel authoritatively provides plus the ownership resolved from the callback. The unified confirmation core checks the order against it
/// inside one transaction: channel, package ownership, currency, amount and product / payer digest must all match before confirming.
/// </remarks>
public sealed record GamePlayerOrderPaymentFact
{
    /// <summary>仅允许核对既有已确认流水，不允许上报触发认领。</summary>
    public GamePlayerOrderPaymentReport? Report { get; init; }

    /// <summary>历史收据恢复仅可复核已确认流水。</summary>
    public bool ReceiptReplay { get; init; }

    /// <summary>收据绑定的玩家账号。</summary>
    public string? ReceiptAccount { get; init; }

    /// <summary>到期查单使用的原始配置版本。</summary>
    public long? RequiredConfigVersion { get; init; }

    /// <summary>验真回调携带的商品号。</summary>
    public string? ProductId { get; init; }

    /// <summary>验真回调中的付款人摘要。</summary>
    public string? PayerDigest { get; init; }

    /// <summary>支付渠道：当前回调自身的渠道标识，不取自订单行。</summary>
    /// <remarks>Payment channel: the calling callback's own channel identifier, never read from the order row.</remarks>
    public string Channel { get; init; } = string.Empty;

    public string MerchantScope { get; init; } = string.Empty;

    /// <summary>回调解析出的来源分包（路由段或会话绑定）；订单的来源分包必须与它相等。为 null 表示回调不携带分包归属（Admin 主动查单）。</summary>
    public long? SourcePackageId { get; init; }

    /// <summary>渠道回调携带的商户单号（本服务生成的公开单号）。</summary>
    /// <remarks>Merchant order number carried by the callback (the public order identifier issued here).</remarks>
    public string? OutTradeNo { get; init; }

    /// <summary>渠道交易号。</summary>
    /// <remarks>Channel transaction identifier.</remarks>
    public string ProviderTransactionId { get; init; } = string.Empty;

    /// <summary>实付金额（整数最小货币单位）。渠道以主单位（元）给出金额时由核心按 <see cref="AmountYuan"/> 精确换算，换算后写入。</summary>
    /// <remarks>Amount paid in integer minor currency units. When the channel reports major units the core converts <see cref="AmountYuan"/> exactly.</remarks>
    public long AmountMinor { get; init; }

    /// <summary>渠道以主单位（元）给出的实付金额；与 <see cref="AmountMinor"/> 二选一。换算成分时小数部分必须为零（1.009 元不是 100 分也不是 101 分）。</summary>
    public decimal? AmountYuan { get; init; }

    public long? EffectivePackageId { get; init; }

    /// <summary>ISO 4217 币种（渠道事实币种）。</summary>
    /// <remarks>ISO 4217 currency reported by the channel.</remarks>
    public string Currency { get; init; } = string.Empty;

    /// <summary>渠道支付成功时间（UTC Unix 秒）。</summary>
    /// <remarks>Channel payment success time (UTC Unix seconds).</remarks>
    public long PaidAt { get; init; }

    /// <summary>渠道回执验真留档（旧渠道收据验真写入订单 ReceiptJson）；为 null 不改该列。</summary>
    public string? ReceiptJson { get; init; }

    /// <summary>Apple 渠道绑定列：交易号、原始交易号与回执环境；非 Apple 渠道为 null，核心不改这些列。</summary>
    public string? AppleTransactionId { get; init; }

    public string? AppleOriginalTransactionId { get; init; }

    public string? AppleReceiptEnvironment { get; init; }

    /// <summary>回调原文留档（脱敏 JSON，可空）。</summary>
    /// <remarks>Archived raw callback (redacted JSON, optional).</remarks>
    public string? RawPayloadJson { get; init; }
}
