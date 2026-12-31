namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

/// <summary>渠道支付流水的结论常量。</summary>
public static class ChannelTransactionResult
{
    /// <summary>已确认入账。</summary>
    public const string Confirmed = "confirmed";

    /// <summary>同一渠道交易的重复通知，未改变任何状态。</summary>
    public const string Duplicate = "duplicate";

    /// <summary>回调先于订单映射到达，流水已记入待绑定区。</summary>
    public const string Unbound = "unbound";

    /// <summary>金额、币种或归属与订单不符，流水被隔离（并入统一核心前写入的历史行）。</summary>
    public const string Mismatch = "mismatch";

    /// <summary>交易已绑定其他订单，或订单已由其他交易支付。</summary>
    public const string Conflict = "conflict";

    /// <summary>支付事实被统一确认核心拒绝：零认领、零流水、零意图、零投递，拒绝原因由调用方的结果对象给出。</summary>
    public const string Rejected = "rejected";
}
