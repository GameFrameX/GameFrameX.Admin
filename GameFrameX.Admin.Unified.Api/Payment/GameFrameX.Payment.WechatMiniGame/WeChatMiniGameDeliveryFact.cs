using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 发货推送里由微信权威给出的支付事实。
/// </summary>
/// <remarks>
/// Payment facts authoritatively provided by WeChat in a delivery push.
/// </remarks>
public sealed class WeChatMiniGameDeliveryFact
{
    /// <summary>渠道回调携带的商户单号（本服务生成的公开单号）。</summary>
    /// <remarks>Merchant order number carried by the callback (the public order identifier issued here).</remarks>
    /// <value>商户单号 / Merchant order number</value>
    public string OutTradeNo { get; init; } = string.Empty;

    /// <summary>实付金额（整数最小货币单位）。</summary>
    /// <remarks>Amount paid in integer minor currency units.</remarks>
    /// <value>实付金额（最小货币单位） / Amount paid in minor currency units</value>
    public long AmountMinor { get; init; }

    /// <summary>渠道交易号。</summary>
    /// <remarks>Channel transaction identifier.</remarks>
    /// <value>渠道交易号 / Channel transaction identifier</value>
    public string TransactionId { get; init; } = string.Empty;

    /// <summary>回调携带的商品编号。</summary>
    /// <remarks>Product identifier carried by the callback.</remarks>
    /// <value>商品编号 / Product identifier</value>
    public string ProductId { get; init; } = string.Empty;

    /// <summary>付款人摘要（由应用标识与 openid 派生）。</summary>
    /// <remarks>Payer digest derived from the application identifier and the openid.</remarks>
    /// <value>付款人摘要 / Payer digest</value>
    public string PayerDigest { get; init; } = string.Empty;

    /// <summary>由载荷 Env 推导的交易环境："sandbox" 或 "release"。</summary>
    /// <remarks>Trade environment derived from the payload Env: "sandbox" or "release".</remarks>
    /// <value>交易环境 / Trade environment</value>
    public string Environment { get; init; } = string.Empty;
}
