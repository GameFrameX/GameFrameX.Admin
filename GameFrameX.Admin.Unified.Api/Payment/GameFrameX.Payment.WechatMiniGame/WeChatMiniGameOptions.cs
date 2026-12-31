using GameFrameX.Foundation.Json;

namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 一个应用在某个交易环境下的微信小游戏虚拟支付配置。凭据只来自服务端配置，不进数据库、不下发客户端；
/// 缺少 微信应用标识、AppSecret、OfferId、ZoneId 或 AppKey，或未启用、应用主键不为正、环境不是 sandbox/release 时，该配置不可用，支付载荷签发阶段返回 null。
/// </summary>
/// <remarks>
/// WeChat mini-game virtual payment options of one application in one trade environment. Credentials come only from server-side configuration and never reach the database or the client.
/// The options are unusable when application identifier, AppSecret, OfferId, ZoneId or AppKey is missing, when the options are disabled, when the application primary key is not positive or when the environment is not sandbox or release,
/// in which case payment payload issuance returns null.
/// </remarks>
public sealed class WeChatMiniGameOptions
{
    /// <summary>
    /// 应用主键；不为正数时该配置不可用。
    /// </summary>
    /// <remarks>
    /// Gets or sets the application primary key; the options are unusable when it is not positive.
    /// </remarks>
    /// <value>应用主键 / Application primary key</value>
    public long ApplicationId { get; set; }
    public long ConfigId { get; set; }
    public long VersionId { get; set; }
    public long EffectivePackageId { get; set; }

    /// <summary>
    /// 交易环境（release 或 sandbox），与订单环境一致才使用该配置；取其它值时该配置不可用。
    /// </summary>
    /// <remarks>
    /// Gets or sets the trade environment (release or sandbox), which must match the order environment for the options to be used; any other value makes the options unusable.
    /// </remarks>
    /// <value>交易环境 / Trade environment</value>
    public string Environment { get; set; } = string.Empty;

    /// <summary>
    /// 选择该交易环境的后台分包主键；为 null 表示不绑定分包。
    /// </summary>
    /// <remarks>
    /// Gets or sets the admin package primary key that selects this environment during login and callback authentication; null means the options are not bound to a package.
    /// </remarks>
    /// <value>后台分包主键 / Admin package primary key</value>
    public long? PackageId { get; set; }

    /// <summary>
    /// 是否要求客户端购买链全程使用应用层加密信封的分包。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the client purchase flow must use the package with the application-layer encrypted envelope throughout.
    /// </remarks>
    /// <value>要求时为 <c>true</c>；否则为 <c>false</c> / <c>true</c> when required; otherwise <c>false</c></value>
    public bool RequirePurchaseEnvelope { get; set; }


    /// <summary>
    /// 小游戏 微信应用标识；为空时该配置不可用。
    /// </summary>
    /// <remarks>
    /// Gets or sets the mini-game application identifier; the options are unusable when it is empty.
    /// </remarks>
    /// <value>小游戏 微信应用标识 / Mini-game 微信应用标识</value>
    public string AppId { get; set; } = string.Empty; // c406-keep（C424 D10 微信小游戏原生 AppId 字段）

    /// <summary>
    /// 小游戏 AppSecret（服务端秘密）；为空时该配置不可用。
    /// </summary>
    /// <remarks>
    /// Gets or sets the mini-game AppSecret (a server-side secret); the options are unusable when it is empty.
    /// </remarks>
    /// <value>小游戏 AppSecret / Mini-game AppSecret</value>
    public string AppSecret { get; set; } = string.Empty;

    /// <summary>
    /// 虚拟支付 2.0 的支付应用 ID（offerId）；为空时该配置不可用。
    /// </summary>
    /// <remarks>
    /// Gets or sets the payment application ID (offerId) of virtual payment 2.0; the options are unusable when it is empty.
    /// </remarks>
    /// <value>支付应用 ID（offerId） / Payment application ID (offerId)</value>
    public string OfferId { get; set; } = string.Empty;

    /// <summary>
    /// 商户作用域：由应用标识与 OfferId 派生（JSON 数组的 SHA-256 大写十六进制）；建单事务内绑定到待支付订单，回调与查单据此核对订单归属。
    /// </summary>
    /// <remarks>
    /// Gets the merchant scope derived from the application identifier and the OfferId pair (upper-case SHA-256 hex of the JSON array). It is bound to the pending order when the order is created and is what callbacks and order look-ups compare against.
    /// </remarks>
    /// <value>商户作用域 / Merchant scope</value>
    public string MerchantScope => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        JsonHelper.SerializeToUtf8Bytes(new[] { AppId, OfferId, PackageId?.ToString(System.Globalization.CultureInfo.InvariantCulture) }, System.Text.Json.JsonSerializerOptions.Default)));

    /// <summary>
    /// 虚拟支付 2.0 的分区 ID（zoneId）；为空时该配置不可用。
    /// </summary>
    /// <remarks>
    /// Gets or sets the zone ID (zoneId) of virtual payment 2.0; the options are unusable when it is empty.
    /// </remarks>
    /// <value>分区 ID（zoneId） / Zone ID (zoneId)</value>
    public string ZoneId { get; set; } = string.Empty;

    /// <summary>
    /// 米大师 AppKey（服务端秘密，用于 paySig 与 PayEventSig）；为空时该配置不可用。
    /// </summary>
    /// <remarks>
    /// Gets or sets the Midas AppKey (a server-side secret used for paySig and PayEventSig); the options are unusable when it is empty.
    /// </remarks>
    /// <value>米大师 AppKey / Midas AppKey</value>
    public string AppKey { get; set; } = string.Empty;

    /// <summary>
    /// 支付原串里的 platform 取值；微信文档默认 android。
    /// </summary>
    /// <remarks>
    /// Gets or sets the platform value of the payment source string; android is the default in the WeChat documentation.
    /// </remarks>
    /// <value>platform 取值 / Platform value</value>
    public string Platform { get; set; } = "android";

    /// <summary>
    /// 消息推送 Token（明文或安全模式签名用）。
    /// </summary>
    /// <remarks>
    /// Gets or sets the message push token, used for the signature in plaintext or safe mode.
    /// </remarks>
    /// <value>消息推送 Token / Message push token</value>
    public string MessagePushToken { get; set; } = string.Empty;

    /// <summary>
    /// 消息推送 EncodingAESKey（安全模式解密用）；为空表示只支持明文模式，非空表示只接受安全模式消息。
    /// </summary>
    /// <remarks>
    /// Gets or sets the message push EncodingAESKey used for decryption in safe mode; empty means only plaintext mode is supported, non-empty means only safe mode messages are accepted.
    /// </remarks>
    /// <value>消息推送 EncodingAESKey / Message push EncodingAESKey</value>
    public string MessagePushEncodingAesKey { get; set; } = string.Empty;

    /// <summary>
    /// 是否允许后台对到期且缺少付款通知的订单向微信核对，启用前须配置对应渠道凭据。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the backend may verify orders that expired without a payment notification against WeChat; the channel credentials must be configured before enabling it.
    /// </remarks>
    /// <value>允许核对时为 <c>true</c>；否则为 <c>false</c> / <c>true</c> when the look-up is allowed; otherwise <c>false</c></value>
    public bool EnableOrderLookup { get; set; }

    /// <summary>
    /// 是否启用该配置，默认为 true；未启用时该配置不可用。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the options are enabled; true by default, and the options are unusable when disabled.
    /// </remarks>
    /// <value>启用为 <c>true</c>；否则为 <c>false</c> / <c>true</c> when enabled; otherwise <c>false</c></value>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// 判断配置是否可用于签发载荷：已启用、应用主键为正、环境为 sandbox 或 release，且 微信应用标识、AppSecret、OfferId、ZoneId、AppKey 均非空。
    /// </summary>
    /// <remarks>
    /// Determines whether the options can be used to issue a payment payload: enabled, a positive application primary key, an environment of sandbox or release, and a non-empty application identifier, AppSecret, OfferId, ZoneId and AppKey.
    /// </remarks>
    /// <returns>可用返回 <c>true</c>；否则返回 <c>false</c> / <c>true</c> when usable; otherwise <c>false</c></returns>
    public bool IsUsable()
    {
        return Enabled && ApplicationId > 0 && Environment is ("sandbox" or "release")
               && !string.IsNullOrEmpty(AppId) && !string.IsNullOrEmpty(AppSecret)
               && !string.IsNullOrEmpty(OfferId) && !string.IsNullOrEmpty(ZoneId) && !string.IsNullOrEmpty(AppKey);
    }
}
