using GameFrameX.Entity.Business.Game;
using GameFrameX.Payment.Abstract;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

/// <summary>
/// 把持久化的直连订单映射成支付契约的订单视图：字段一一对应，不做换算或补值。
/// </summary>
/// <remarks>
/// Maps a persisted purchase order to the channel-facing contract view. Every field is copied one to one; nothing is converted or defaulted.
/// </remarks>
internal static class PurchasePaymentOrderMapper
{
    /// <summary>
    /// 映射为只含签发支付载荷与绑定订单所需字段的订单视图。
    /// </summary>
    /// <remarks>
    /// Produces the order view that carries only the fields needed to issue a payment payload and to bind the order.
    /// </remarks>
    /// <param name="order">持久化的直连订单 / Persisted purchase order</param>
    /// <returns>给渠道看的订单视图 / Channel-facing order view</returns>
    public static PurchasePaymentOrder ToContract(GamePurchaseOrderEntity order)
    {
        return new PurchasePaymentOrder
        {
            Id = order.Id,
            ApplicationId = order.ApplicationId,
            SourcePackageId = order.SourcePackageId,
            EffectivePackageId = order.EffectivePackageId,
            PaymentConfigVersionId = order.PaymentConfigVersionId,
            Environment = order.Environment,
            AccountId = order.AccountId,
            Currency = order.Currency,
            ProductId = order.ProductId,
            PublicOrderId = order.PublicOrderId,
            AmountMinor = order.AmountMinor,
        };
    }
}
