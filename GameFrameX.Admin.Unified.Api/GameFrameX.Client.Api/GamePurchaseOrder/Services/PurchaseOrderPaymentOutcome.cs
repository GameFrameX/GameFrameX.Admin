using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

/// <summary>
/// 支付确认结果。
/// </summary>
/// <remarks>
/// Payment confirmation result.
/// </remarks>
public sealed record PurchaseOrderPaymentOutcome
{
    /// <summary>流水结论（见 <see cref="PurchaseOrderTransactionResult"/>）。</summary>
    /// <remarks>Transaction outcome (see <see cref="PurchaseOrderTransactionResult"/>).</remarks>
    public string Result { get; init; } = string.Empty;

    /// <summary>绑定的订单；未绑定或冲突时为 null。</summary>
    /// <remarks>Bound order; null when unbound or in conflict.</remarks>
    public GamePurchaseOrderEntity? Order { get; init; }

    /// <summary>本次是否首次把订单推进到已付。</summary>
    /// <remarks>Whether this call first advanced the order to paid.</remarks>
    public bool NewlyPaid { get; init; }

    /// <summary>是否为关闭后的迟到支付。</summary>
    /// <remarks>Whether this is a late payment after the order was closed.</remarks>
    public bool LatePaid { get; init; }
}

