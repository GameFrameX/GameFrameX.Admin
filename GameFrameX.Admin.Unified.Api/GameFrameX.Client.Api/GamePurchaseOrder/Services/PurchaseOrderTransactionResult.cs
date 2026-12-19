namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

/// <summary>
/// 渠道支付流水结论。
/// </summary>
/// <remarks>
/// Outcome of a channel payment transaction.
/// </remarks>
public static class PurchaseOrderTransactionResult
{
    /// <summary>已确认入账并登记待发意图。</summary>
    /// <remarks>Confirmed and booked with a delivery intent.</remarks>
    public const string Confirmed = "confirmed";

    /// <summary>同一渠道交易的重复通知，未改变任何状态。</summary>
    /// <remarks>Repeated notification of the same channel transaction; nothing changed.</remarks>
    public const string Duplicate = "duplicate";

    /// <summary>回调先于订单映射到达，流水已记入待绑定区。</summary>
    /// <remarks>Callback arrived before the order mapping; the transaction was parked as unbound.</remarks>
    public const string Unbound = "unbound";

    /// <summary>金额、币种或环境与订单不符，流水被隔离。</summary>
    /// <remarks>Amount, currency or environment mismatch; the transaction was isolated.</remarks>
    public const string Mismatch = "mismatch";

    /// <summary>交易已绑定其他订单，或订单已由其他交易支付。</summary>
    /// <remarks>The transaction is bound to another order, or the order was already paid by another transaction.</remarks>
    public const string Conflict = "conflict";
}

