namespace GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;

/// <summary>渠道支付流水的结论常量。</summary>
public static class ChannelTransactionResult
{
    /// <summary>已确认入账。</summary>
    public const string Confirmed = "confirmed";

    /// <summary>同一渠道交易的重复通知，未改变任何状态。</summary>
    public const string Duplicate = "duplicate";

    /// <summary>回调先于订单映射到达，流水已记入待绑定区。</summary>
    public const string Unbound = "unbound";

    /// <summary>金额、币种或归属与订单不符，流水被隔离。</summary>
    public const string Mismatch = "mismatch";

    /// <summary>交易已绑定其他订单，或订单已由其他交易支付。</summary>
    public const string Conflict = "conflict";
}
