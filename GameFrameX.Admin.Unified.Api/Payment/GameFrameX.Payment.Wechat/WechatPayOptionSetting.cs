// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
//
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using GameFrameX.Payment.Abstract;

namespace GameFrameX.Payment.Wechat;

/// <summary>
/// 微信支付配置（option setting，商户直连模式）：渠道名 <c>wechat</c>，通过类上的 <see cref="PaymentChannelAttribute"/> 由
/// <see cref="PaymentChannelRegistry"/> 自动发现；敏感字段（APIv3 密钥 / 商户私钥）按 <c>[PaymentField(Sensitive = true)]</c> 走边界字段级加解密。
/// </summary>
/// <remarks>
/// WeChat Pay payment option setting (direct merchant mode): the channel name is <c>wechat</c>, discovered automatically by
/// <see cref="PaymentChannelRegistry"/> through the <see cref="PaymentChannelAttribute"/> on the class; sensitive fields (APIv3 key and merchant private key) are encrypted and decrypted at the boundary field by field through <c>[PaymentField(Sensitive = true)]</c>.
/// </remarks>
[PaymentChannel("wechat", "微信支付")]
public class WechatPayOptionSetting : IPaymentOptionSetting
{
    /// <summary>
    /// 获取或设置商户号，即微信支付商户平台的商户号，对应 TenpayV3 请求的 <c>mchid</c>。
    /// </summary>
    /// <remarks>
    /// Gets or sets the merchant ID of the WeChat Pay merchant platform, sent as <c>mchid</c> in TenpayV3 requests.
    /// </remarks>
    /// <value>商户号 / Merchant ID</value>
    [PaymentField(Label = "商户号", Required = true)]
    public string WechatPayMerchantId { get; set; } = null!;

    /// <summary>
    /// 获取或设置应用 ID，即小程序 / 公众号 / APP 的 AppId，直连模式下与商户号绑定；用作下单参数 <c>appid</c> 与调起签名的 <c>appId</c>。
    /// </summary>
    /// <remarks>
    /// Gets or sets the application ID, which is the AppId of a Mini Program, an Official Account or an APP and is bound to the merchant ID in direct merchant mode; it is used as the order parameter <c>appid</c> and as <c>appId</c> of the invocation signature.
    /// </remarks>
    /// <value>应用 ID / Application ID</value>
    [PaymentField(Label = "应用 ID", Required = true)]
    public string WechatPayAppId { get; set; } = null!;

    /// <summary>
    /// 获取或设置 APIv3 密钥：用于解密回调通知的资源（AES-GCM），以及解密下载到的平台证书密文；同时作为 SDK 客户端的 <c>MerchantV3Secret</c>。
    /// </summary>
    /// <remarks>
    /// Gets or sets the APIv3 key: it decrypts the resources of callback notifications (AES-GCM) and the ciphertext of downloaded platform certificates, and is also used as <c>MerchantV3Secret</c> of the SDK client.
    /// </remarks>
    /// <value>APIv3 密钥 / APIv3 key</value>
    [PaymentField(Label = "APIv3 密钥", Required = true, Sensitive = true)]
    public string WechatPayApiV3Secret { get; set; } = null!;

    /// <summary>
    /// 获取或设置商户 API 证书序列号，对应请求头 <c>Wechatpay-Serial</c>；同时参与客户端缓存的键。
    /// </summary>
    /// <remarks>
    /// Gets or sets the serial number of the merchant API certificate, sent as the <c>Wechatpay-Serial</c> header; it is also part of the client cache key.
    /// </remarks>
    /// <value>商户 API 证书序列号 / Merchant API certificate serial number</value>
    [PaymentField(Label = "商户证书序列号", Required = true)]
    public string WechatPayCertificateSerialNumber { get; set; } = null!;

    /// <summary>
    /// 获取或设置商户 API 证书私钥，即 apiclient_key.pem 的内容，PEM 或裸密钥均可；用于对请求签名，使用前会去掉 PEM 头尾与所有空白字符。
    /// </summary>
    /// <remarks>
    /// Gets or sets the merchant API certificate private key, which is the content of apiclient_key.pem in PEM or raw form; it signs the requests, and the PEM header and footer together with all whitespace are stripped before use.
    /// </remarks>
    /// <value>商户 API 证书私钥 / Merchant API certificate private key</value>
    [PaymentField(Label = "商户私钥", Required = true, Multiline = true, Sensitive = true)]
    public string WechatPayCertificatePrivateKey { get; set; } = null!;

    /// <summary>
    /// 获取或设置支付结果回调通知地址，即下单参数 <c>notify_url</c>。运行期由 PaymentOptionSettingProvider 按当前公开回调端点
    /// （api/GameOrder/NotifyWeChatPay/{packageId}）自动补全路由段：配置时只需填写站点根地址；
    /// 完整路由地址可直接使用；旧「租户/应用/分包」三段地址不再重建，无法识别的地址下单时拒绝。
    /// </summary>
    /// <remarks>
    /// Gets or sets the payment result callback URL, sent as the order parameter <c>notify_url</c>. At run time PaymentOptionSettingProvider appends the route segment
    /// of the current public callback endpoint (api/GameOrder/NotifyWeChatPay/{packageId}), so only the site root address has to be configured;
    /// a complete route address is used as is; the legacy three-segment "tenant/app/package" address is no longer rebuilt, and an unrecognized address is rejected when the order is created.
    /// </remarks>
    /// <value>回调通知地址 / Callback notification URL</value>
    [PaymentField(Label = "回调通知地址", Required = true, Help = "填写站点根地址即可，系统自动追加回调路由段（含分包标识）")]
    public string WechatPayNotifyUrl { get; set; } = null!;
}
