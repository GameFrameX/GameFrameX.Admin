// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相应法律法规和许可证的要求。
//
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
//
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using GameFrameX.Payment.Abstract;

namespace GameFrameX.Payment.AliPay;

/// <summary>
/// 支付宝支付配置（option setting）：对应支付宝开放平台一个应用的下单与查单参数，渠道名 <c>alipay</c>。
/// </summary>
/// <remarks>
/// Alipay payment option setting: holds the order creation and order query parameters of one Alipay Open Platform application; the channel name is <c>alipay</c>.
/// </remarks>
[PaymentChannel("alipay", "AliPay")]
public class AliPayOptionSetting : IPaymentOptionSetting
{
    /// <summary>
    /// 获取或设置支付宝应用 ID，对应开放平台请求的 <c>app_id</c>。
    /// </summary>
    /// <remarks>
    /// Gets or sets the Alipay application ID, sent as <c>app_id</c> in Open Platform requests.
    /// </remarks>
    /// <value>支付宝应用 ID / Alipay application ID</value>
    [PaymentField(Label = "应用 ID", Required = true, MerchantIdentity = true)]
    public string AliPayAppId { get; set; } = null!;

    /// <summary>向内部调用方提供支付宝应用标识，保持历史配置属性与表单字段名称不变。</summary>
    public string GetApplicationIdentifier() => AliPayAppId;

    /// <summary>创建指定支付宝应用的配置，反序列化沿用无参构造。</summary>
    public AliPayOptionSetting(string applicationIdentifier) => AliPayAppId = applicationIdentifier;

    /// <summary>供配置反序列化及渠道注册使用。</summary>
    public AliPayOptionSetting() { }

    /// <summary>
    /// 获取或设置商户私钥，用于对发往支付宝的请求签名；可带 PEM 头尾，使用前会去掉头尾与所有空白字符。
    /// </summary>
    /// <remarks>
    /// Gets or sets the merchant private key used to sign requests sent to Alipay; the PEM header and footer may be kept, they are stripped together with all whitespace before use.
    /// </remarks>
    /// <value>商户私钥 / Merchant private key</value>
    [PaymentField(Label = "商户私钥", Multiline = true, Sensitive = true)]
    public string AliPayMerchantPrivateKey { get; set; } = null!;

    /// <summary>
    /// 获取或设置支付宝公钥，用于校验支付宝同步响应的签名。
    /// </summary>
    /// <remarks>
    /// Gets or sets the Alipay public key used to verify the signatures of synchronous Alipay responses.
    /// </remarks>
    /// <value>支付宝公钥 / Alipay public key</value>
    [PaymentField(Label = "支付宝公钥", Multiline = true, Sensitive = true)]
    public string AliPayPublicKey { get; set; } = null!;

    /// <summary>
    /// 获取或设置支付宝开放平台网关地址；未配置时为正式环境网关，沙箱环境需改为沙箱网关。
    /// </summary>
    /// <remarks>
    /// Gets or sets the Alipay Open Platform gateway URL; the default is the production gateway, and the sandbox gateway must be set for the sandbox environment.
    /// </remarks>
    /// <value>支付宝网关地址 / Alipay gateway URL</value>
    [PaymentField(Label = "网关地址")]
    public string AliPayGatewayUrl { get; set; } = "https://openapi.alipay.com/gateway.do";

    /// <summary>
    /// 获取或设置异步通知地址，即支付宝支付结果通知的 <c>notify_url</c>。运行期由 PaymentOptionSettingProvider 按当前公开回调端点
    /// （api/GameOrder/NotifyAliPay/{packageId}）自动补全路由段：配置时只需填写站点根地址；
    /// 完整路由地址可直接使用；旧「租户/应用/分包」三段地址不再重建，无法识别的地址下单时拒绝。
    /// </summary>
    /// <remarks>
    /// Gets or sets the asynchronous notification URL, sent to Alipay as <c>notify_url</c>. At run time PaymentOptionSettingProvider appends the route segment
    /// of the current public callback endpoint (api/GameOrder/NotifyAliPay/{packageId}), so only the site root address has to be configured;
    /// a complete route address is used as is; the legacy three-segment "tenant/app/package" address is no longer rebuilt, and an unrecognized address is rejected when the order is created.
    /// </remarks>
    /// <value>异步通知地址 / Asynchronous notification URL</value>
    [PaymentField(Label = "异步通知地址", Help = "填写站点根地址即可，系统自动追加回调路由段（含分包标识）")]
    public string AliPayNotifyUrl { get; set; } = null!;

    /// <summary>
    /// 获取或设置签名类型，对应请求参数 <c>sign_type</c>；默认 RSA2。
    /// </summary>
    /// <remarks>
    /// Gets or sets the signature algorithm, sent as the request parameter <c>sign_type</c>; RSA2 by default.
    /// </remarks>
    /// <value>签名类型 / Signature algorithm</value>
    [PaymentField(Label = "签名类型")]
    public string AliPaySignType { get; set; } = "RSA2";

    /// <summary>
    /// 获取或设置请求报文格式，对应请求参数 <c>format</c>；默认 json。
    /// </summary>
    /// <remarks>
    /// Gets or sets the request body format, sent as the request parameter <c>format</c>; json by default.
    /// </remarks>
    /// <value>报文格式 / Request body format</value>
    [PaymentField(Label = "格式")]
    public string AliPayFormat { get; set; } = "json";

    /// <summary>
    /// 获取或设置请求字符编码，对应请求参数 <c>charset</c>；默认 UTF-8。
    /// </summary>
    /// <remarks>
    /// Gets or sets the request character set, sent as the request parameter <c>charset</c>; UTF-8 by default.
    /// </remarks>
    /// <value>字符编码 / Character set</value>
    [PaymentField(Label = "编码")]
    public string AliPayCharset { get; set; } = "UTF-8";

    /// <summary>
    /// 获取或设置销售产品码，对应下单参数 <c>product_code</c>；默认 QUICK_MSECURITY_PAY（APP 支付），须与支付宝签约的产品一致。
    /// </summary>
    /// <remarks>
    /// Gets or sets the sales product code, sent as the order parameter <c>product_code</c>; QUICK_MSECURITY_PAY (APP payment) by default, and it must match the product contracted with Alipay.
    /// </remarks>
    /// <value>销售产品码 / Sales product code</value>
    [PaymentField(Label = "销售产品码")]
    public string AliPayProductCode { get; set; } = "QUICK_MSECURITY_PAY";


    /// <summary>
    /// 获取或设置支付成功后客户端跳转地址，对应下单参数 <c>return_url</c>，由管理后台配置。
    /// </summary>
    /// <remarks>
    /// Gets or sets the URL the client is redirected to after a successful payment, sent as the order parameter <c>return_url</c> and configured in the admin backend.
    /// </remarks>
    /// <value>支付成功跳转地址 / Payment success redirect URL</value>
    [PaymentField(Label = "支付成功跳转 URL")]
    public string AliPayReturnUrl { get; set; } = null!;
}
