namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

/// <summary>统一支付确认核心的稳定拒绝码：拒绝时零认领、零渠道流水、零意图、零投递，原因进日志与应答错误码。</summary>
public static class GamePlayerOrderPaymentRejectionReasons
{
    /// <summary>支付事实缺渠道、交易号、商户单号或金额。</summary>
    public const string FactInvalid = "fact-invalid";

    /// <summary>回调的商户单号命中了其他支付渠道的订单（同分包他渠道订单）。</summary>
    public const string ChannelMismatch = "channel-mismatch";

    /// <summary>订单的来源分包与回调解析出的分包不一致。</summary>
    public const string PackageMismatch = "package-mismatch";

    /// <summary>金额换算成分时小数部分非零（如 1.009 元），不截断、不四舍五入。</summary>
    public const string AmountFractional = "amount-fractional";

    /// <summary>实付金额与订单金额不等。</summary>
    public const string AmountMismatch = "amount-mismatch";

    /// <summary>订单币种为空，无法与渠道事实币种核对；已留账本行转核查。</summary>
    public const string CurrencyMissing = "currency-missing";

    /// <summary>订单币种与渠道事实币种不等。</summary>
    public const string CurrencyMismatch = "currency-mismatch";

    /// <summary>商品号与订单不等。</summary>
    public const string ProductMismatch = "product-mismatch";

    /// <summary>付款人摘要与订单不等。</summary>
    public const string PayerMismatch = "payer-mismatch";
}
