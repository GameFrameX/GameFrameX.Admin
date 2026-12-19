using GameFrameX.Foundation.Json;

namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 一个应用在某个交易环境下的微信小游戏虚拟支付配置。凭据只来自服务端配置，不进数据库、不下发客户端；
/// 缺少 AppId、AppSecret、OfferId、ZoneId 或 AppKey 时该渠道按不可用处理（建单阶段拒绝，不生成载荷）。
/// </summary>
public sealed class WeChatMiniGameOptions
{
    /// <summary>
    /// 应用主键。
    /// </summary>
    public long ApplicationId { get; set; }

    /// <summary>
    /// 交易环境（release 或 sandbox），与订单环境一致才使用该配置。
    /// </summary>
    public string Environment { get; set; } = string.Empty;

    /// <summary>Admin package that selects this environment during login and callback authentication.</summary>
    public long? PackageId { get; set; }

    /// <summary>要求客户端购买链全程使用应用层加密信封的分包。</summary>
    public bool RequirePurchaseEnvelope { get; set; }


    /// <summary>
    /// 小游戏 AppId。
    /// </summary>
    public string AppId { get; set; } = string.Empty;

    /// <summary>
    /// 小游戏 AppSecret（服务端秘密）。
    /// </summary>
    public string AppSecret { get; set; } = string.Empty;

    /// <summary>
    /// 虚拟支付 2.0 的支付应用 ID（offerId）。
    /// </summary>
    public string OfferId { get; set; } = string.Empty;

    /// <summary>
    /// 商户作用域：由应用标识与 OfferId 派生（JSON 数组的 SHA-256 十六进制）；签发支付载荷时绑定到待支付订单，回调与查单据此核对订单归属。
    /// </summary>
    /// <remarks>
    /// Merchant scope derived from the application identifier and the OfferId pair (SHA-256 hex of the JSON array). It is bound to the pending order when a payment payload is issued and is what callbacks and order look-ups compare against.
    /// </remarks>
    public string MerchantScope => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        JsonHelper.SerializeToUtf8Bytes(new[] { AppId, OfferId }, System.Text.Json.JsonSerializerOptions.Default)));

    /// <summary>
    /// 虚拟支付 2.0 的分区 ID（zoneId）。
    /// </summary>
    public string ZoneId { get; set; } = string.Empty;

    /// <summary>
    /// 米大师 AppKey（服务端秘密，用于 paySig 与 PayEventSig）。
    /// </summary>
    public string AppKey { get; set; } = string.Empty;

    /// <summary>
    /// 支付原串里的 platform 取值；微信文档默认 android。
    /// </summary>
    public string Platform { get; set; } = "android";

    /// <summary>
    /// 消息推送 Token（明文或安全模式签名用）。
    /// </summary>
    public string MessagePushToken { get; set; } = string.Empty;

    /// <summary>
    /// 消息推送 EncodingAESKey（安全模式解密用）；为空表示只支持明文模式。
    /// </summary>
    public string MessagePushEncodingAesKey { get; set; } = string.Empty;

    /// <summary>允许后台对到期且缺少付款通知的订单向微信核对，启用前须配置对应渠道凭据。</summary>
    public bool EnableOrderLookup { get; set; }

    /// <summary>
    /// 是否启用该配置。
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// 配置是否可用于签发载荷：必需凭据齐备且已启用。
    /// </summary>
    /// <returns>可用返回 <c>true</c>；否则返回 <c>false</c> / <c>true</c> when usable; otherwise <c>false</c></returns>
    public bool IsUsable()
    {
        return Enabled && ApplicationId > 0 && Environment is ("sandbox" or "release")
               && !string.IsNullOrEmpty(AppId) && !string.IsNullOrEmpty(AppSecret)
               && !string.IsNullOrEmpty(OfferId) && !string.IsNullOrEmpty(ZoneId) && !string.IsNullOrEmpty(AppKey);
    }
}
