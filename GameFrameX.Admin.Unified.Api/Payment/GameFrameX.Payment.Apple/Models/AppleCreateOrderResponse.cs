using GameFrameX.Payment.Abstract;

namespace GameFrameX.Payment.Apple.Models;

/// <summary>
/// Apple 支付创建订单结果。Apple 支付无需服务端预下单，创建订单只返回客户端拉起支付所需的信息。
/// </summary>
/// <remarks>
/// Apple payment create order result. Apple In-App Purchase needs no server-side pre-order, so creating an order only returns what the client needs to start the payment.
/// </remarks>
public class AppleCreateOrderResponse : BaseCreateOrderResponse
{
    /// <summary>
    /// 获取或设置 Apple 产品 ID。当前渠道创建订单时未赋值，保持为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the Apple product ID. The channel's create order does not assign it, so it stays an empty string.
    /// </remarks>
    /// <value>产品 ID / Product ID</value>
    public string ProductId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置应用 Bundle ID。当前渠道创建订单时未赋值，保持为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets or sets the application bundle ID. The channel's create order does not assign it, so it stays an empty string.
    /// </remarks>
    /// <value>应用 Bundle ID / Application bundle ID</value>
    public string BundleId { get; set; } = string.Empty;
}