using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

/// <summary>
/// 支付确认结果。<see cref="Result"/> 为 <see cref="ChannelTransactionResult.Rejected"/> 时 <see cref="Reason"/> 给出稳定拒绝码，
/// 订单未被认领；<see cref="Contended"/> 为 true 表示同一交易的另一路回调抢先完成了认领（本次调用输了认领竞争）。
/// </summary>
/// <remarks>
/// Payment confirmation result. When <see cref="Result"/> is <see cref="ChannelTransactionResult.Rejected"/>, <see cref="Reason"/> carries the
/// stable rejection code and the order was not claimed; <see cref="Contended"/> is true when a concurrent callback of the same transaction
/// won the claim race.
/// </remarks>
public sealed record GamePlayerOrderPaymentOutcome
{
    /// <summary>流水结论（见 <see cref="ChannelTransactionResult"/>）。</summary>
    /// <remarks>Transaction outcome (see <see cref="ChannelTransactionResult"/>).</remarks>
    public string Result { get; init; } = string.Empty;

    /// <summary>绑定的订单；未绑定或冲突时为 null。</summary>
    /// <remarks>Bound order; null when unbound or in conflict.</remarks>
    public GamePlayerOrderEntity? Order { get; init; }

    /// <summary>本次是否首次把订单推进到已付。</summary>
    /// <remarks>Whether this call first advanced the order to paid.</remarks>
    public bool NewlyPaid { get; init; }

    /// <summary>同一交易的并发回调抢先认领：本次调用的条件更新影响了 0 行且订单已绑定同一交易。</summary>
    public bool Contended { get; init; }

    /// <summary>拒绝码（仅 <see cref="ChannelTransactionResult.Rejected"/>）：见 <see cref="GamePlayerOrderPaymentRejectionReasons"/>。</summary>
    public string? Reason { get; init; }
}
