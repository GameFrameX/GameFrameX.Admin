using GameFrameX.Payment.Abstract.Interface;
using GameFrameX.Payment.Abstract.Models;

namespace GameFrameX.Payment.Abstract;

/// <summary>
/// 支付渠道处理器接口：每个支付渠道提供一个实现，负责下单与验票，并以渠道名称参与路由。
/// </summary>
/// <remarks>
/// Payment channel handler interface: each payment channel provides one implementation that creates orders and verifies receipts, and that is routed by its channel name.
/// </remarks>
public interface IPaymentChannelHandler
{
    /// <summary>
    /// 支付渠道名称
    /// </summary>
    /// <remarks>
    /// Gets the payment channel name, used as the routing key of the handler.
    /// </remarks>
    /// <value>支付渠道名称 / Payment channel name</value>
    string ChannelName { get; }

    /// <summary>
    /// 创建订单
    /// </summary>
    /// <remarks>
    /// Creates an order.
    /// </remarks>
    /// <param name="entity">订单实体 / Order entity</param>
    /// <param name="input">渠道特定的下单输入参数 / Channel-specific order creation input</param>
    /// <param name="user">下单用户信息 / Purchasing user information</param>
    /// <param name="httpClient">HTTP客户端 / HTTP client</param>
    /// <param name="optionSetting">支付配置 / Payment option setting</param>
    /// <returns>订单创建结果；失败时携带错误信息 / The order creation result, which carries the error message on failure</returns>
    Task<PaymentChannelCreateOrderResponse> CreateOrderAsync(IGamePlayerOrderBase entity, object input, object user, HttpClient httpClient, IPaymentOptionSetting optionSetting);

    /// <summary>
    /// 验证支付回执（如支付通知或收据）
    /// </summary>
    /// <remarks>
    /// Verifies the payment receipt (such as a payment notification or a receipt).
    /// </remarks>
    /// <param name="entity">订单实体 / Order entity</param>
    /// <param name="transactionData">交易数据 / Transaction data</param>
    /// <param name="httpClient">HTTP客户端 / HTTP client</param>
    /// <param name="optionSetting">支付配置 / Payment option setting</param>
    /// <returns>验证结果；失败时携带错误信息 / The verification result, which carries the error message on failure</returns>
    Task<PaymentChannelVerifyReceiptResponse> VerifyReceiptAsync(IGamePlayerOrderBase entity, ITransactionData transactionData, HttpClient httpClient, IPaymentOptionSetting optionSetting);
}