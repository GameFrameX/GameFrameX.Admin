namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// 玩家直连订单的支付状态。只由服务端落库的支付事实推进，客户端上报不能改变它。
/// </summary>
/// <remarks>
/// Payment states of player-direct purchase orders. Advanced only by persisted server-side payment facts; client reports never change it.
/// </remarks>
public static class PurchaseOrderPaymentState
{
    /// <summary>
    /// 已建单、尚未确认付款。
    /// </summary>
    /// <remarks>
    /// Order created and payment not confirmed yet.
    /// </remarks>
    public const string PendingPayment = "pendingPayment";

    /// <summary>
    /// 渠道已在有效期内确认付款。
    /// </summary>
    /// <remarks>
    /// Payment confirmed by the channel within the payable window.
    /// </remarks>
    public const string Paid = "paid";

    /// <summary>
    /// 已确认未付款并可靠关闭；迟到扣款不会被忽略，而是转为迟到已付。
    /// </summary>
    /// <remarks>
    /// Reliably closed as unpaid; a late charge is never ignored and becomes late-paid instead.
    /// </remarks>
    public const string ClosedUnpaid = "closedUnpaid";

    /// <summary>
    /// 订单关闭后出现真实扣款，按原单登记并进入补发或人工核对。
    /// </summary>
    /// <remarks>
    /// A real charge arrived after the order was closed; it is recorded on the original order and routed to redelivery or manual review.
    /// </remarks>
    public const string LatePaid = "latePaid";

    /// <summary>
    /// 判断取值是否表示已经持有确认的付款事实。
    /// </summary>
    /// <remarks>
    /// Determines whether a value represents a confirmed payment fact.
    /// </remarks>
    /// <param name="value">支付状态 / Payment state</param>
    /// <returns>已确认付款返回 <c>true</c>；否则返回 <c>false</c> / <c>true</c> if payment is confirmed; otherwise <c>false</c></returns>
    public static bool IsPaid(string? value)
    {
        return value == Paid || value == LatePaid;
    }
}
