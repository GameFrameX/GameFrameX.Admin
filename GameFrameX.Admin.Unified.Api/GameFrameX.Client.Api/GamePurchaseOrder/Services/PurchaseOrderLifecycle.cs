using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

/// <summary>
/// 订单是否仍在途的统一判定。在途单包括待支付、已付待发、回执未知与退款未终结；只有可靠关闭未付或已结算且无退款争议才算终局。
/// </summary>
/// <remarks>
/// Single decision of whether an order is still in flight. In-flight covers pending payment, paid pending delivery, unknown receipts and
/// unfinished refunds; only a reliably closed unpaid order or a settled order without refund disputes is terminal.
/// </remarks>
internal static class PurchaseOrderLifecycle
{
    /// <summary>
    /// 判断订单是否已经终局（不再需要恢复或核对）。
    /// </summary>
    /// <remarks>
    /// Determines whether an order is terminal and no longer needs recovery or verification.
    /// </remarks>
    /// <param name="order">待判断的订单 / Order to check</param>
    /// <returns>终局返回 <c>true</c>；否则返回 <c>false</c> / <c>true</c> when terminal; otherwise <c>false</c></returns>
    internal static bool IsTerminal(GamePurchaseOrderEntity order)
    {
        var closedUnpaid = order.PaymentState == PurchaseOrderPaymentState.ClosedUnpaid
                           && order.DeliveryState == PurchaseOrderDeliveryState.None
                           && order.RefundState == PurchaseOrderRefundState.None;
        var settledWithoutRefundDispute = order.DeliveryState == PurchaseOrderDeliveryState.Settled
                                          && (order.RefundState == PurchaseOrderRefundState.None || order.RefundState == PurchaseOrderRefundState.Reviewed);
        return closedUnpaid || settledWithoutRefundDispute;
    }
}
