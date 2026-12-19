using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Payment.Abstractions;

/// <summary>
/// 把付款人摘要与商户作用域原子绑定到待支付订单。由宿主实现落库；渠道程序集只依赖该契约，不接触数据库。
/// </summary>
/// <remarks>
/// Atomically binds the payer digest and the merchant scope to a pending order. The host implements the persistence; the channel assembly depends only on this contract and never touches the database.
/// </remarks>
public interface IPurchaseOrderChannelBinding
{
    /// <summary>
    /// 对仍待支付且未过期的订单写入付款人摘要与商户作用域；同一订单只接受首次绑定或原值重绑。
    /// </summary>
    /// <remarks>
    /// Writes the payer digest and the merchant scope to an order that is still pending and unexpired; an order accepts only its first binding or a re-binding with identical values.
    /// </remarks>
    /// <param name="order">已持久化的订单 / Persisted order</param>
    /// <param name="payerDigest">付款人摘要 / Payer digest</param>
    /// <param name="merchantScope">商户作用域 / Merchant scope</param>
    /// <param name="cancellationToken">取消令牌 / Cancellation token</param>
    /// <returns>恰好更新一行返回 <c>true</c>；订单不可绑定返回 <c>false</c> / <c>true</c> when exactly one row is updated; <c>false</c> when the order cannot be bound</returns>
    Task<bool> TryBindAsync(GamePurchaseOrderEntity order, string payerDigest, string merchantScope, CancellationToken cancellationToken);
}
