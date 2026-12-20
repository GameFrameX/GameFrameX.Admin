using System.Text.Json;

namespace GameFrameX.Payment.Abstract;

/// <summary>
/// 为某个支付渠道生成建单应答里的支付载荷。实现按渠道隔离，只使用服务端凭据；未取得真实渠道样本的渠道不注册实现，建单阶段即判定渠道不可用。
/// </summary>
/// <remarks>
/// Produces the payment payload of create responses for one payment channel. Implementations are isolated per channel and only use server-side
/// credentials; a channel without real samples registers no implementation and is treated as unavailable at order creation.
/// </remarks>
public interface IPurchasePaymentPayloadProvider
{
    /// <summary>
    /// 本实现服务的支付渠道标识。
    /// </summary>
    /// <remarks>
    /// Payment channel identifier served by this implementation.
    /// </remarks>
    /// <value>本实现服务的支付渠道标识 / Payment channel identifier served by this implementation</value>
    string Channel { get; }

    /// <summary>
    /// 为已持久化的订单生成支付载荷；订单以只含渠道所需字段的 <see cref="PurchasePaymentOrder"/> 视图传入，渠道程序集不引用实体。
    /// </summary>
    /// <remarks>
    /// Creates the payment payload for a persisted order. The order arrives as a <see cref="PurchasePaymentOrder"/> view that carries only the
    /// fields a channel needs, so channel assemblies never reference entities.
    /// </remarks>
    /// <param name="order">直连订单的渠道视图 / Channel view of the direct purchase order</param>
    /// <param name="httpClient">宿主提供的 HTTP 客户端 / Host-provided HTTP client</param>
    /// <param name="cancellationToken">取消令牌 / Cancellation token</param>
    /// <returns>不透明 JSON 对象；渠道当前不可用时返回 null / Opaque JSON object, or null when the channel is currently unavailable</returns>
    Task<JsonElement?> CreatePayloadAsync(PurchasePaymentOrder order, HttpClient httpClient, CancellationToken cancellationToken);
}
