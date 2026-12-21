// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相应法律法规和许可证的要求。
//
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
//
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任。

using GameFrameX.Payment.Abstract;

namespace GameFrameX.Payment.Google.Option;

/// <summary>
/// Google Play 支付配置：渠道标识为 "google"，包含应用包名、服务账号密钥、消息推送（Pub/Sub）鉴权参数与运行开关。
/// </summary>
/// <remarks>
/// Google Play option setting: its channel name is "google" and it holds the application package name, the service account key, the message push (Pub/Sub) authentication parameters and runtime switches.
/// </remarks>
[PaymentChannel("google", "Google Play")]
public class GooglePaymentOptionSetting : IPaymentOptionSetting
{
    /// <summary>
    /// Google Play 应用包名。验票时作为购买查询的应用包名（交易数据未带包名时使用），退款查询时必填。
    /// </summary>
    /// <remarks>
    /// Gets or sets the Google Play application package name. It is the package name of the purchase look-up during receipt verification when the transaction data carries none, and it is required by refund queries.
    /// </remarks>
    /// <value>Google Play 应用包名 / Google Play application package name</value>
    [PaymentField(Label = "应用包名", Required = true)]
    public string GooglePaymentPackageName { get; set; } = string.Empty;

    /// <summary>
    /// Google Cloud 服务账号密钥的 JSON 全文，用于 Android Publisher API 鉴权。
    /// 凭证只从运行时支付配置注入；缺失时 <see cref="GameFrameX.Payment.Google.GooglePlayApiManager"/> 拒绝初始化。
    /// </summary>
    /// <remarks>
    /// Gets or sets the full JSON of the Google Cloud service account key used to authenticate the Android Publisher API.
    /// The credential is injected only from the runtime payment option setting; when it is missing, <see cref="GameFrameX.Payment.Google.GooglePlayApiManager"/> refuses to initialize.
    /// </remarks>
    /// <value>服务账号密钥 JSON 全文 / Full service account key JSON</value>
    [PaymentField(Label = "服务账号密钥 JSON", Multiline = true, Sensitive = true, Help = "Google Cloud 服务账号 JSON 内容（运行时注入，禁止提交凭证文件）")]
    public string GooglePaymentServiceAccountKey { get; set; } = string.Empty;

    /// <summary>
    /// Google Pub/Sub 推送订阅配置的 OIDC audience，必须与 Pub/Sub 推送端点的 audience 完全一致。
    /// </summary>
    /// <remarks>
    /// Gets or sets the OIDC audience configured on the Google Pub/Sub push subscription, which must be exactly the audience of the Pub/Sub push endpoint.
    /// </remarks>
    /// <value>Pub/Sub 推送 audience / Pub/Sub push audience</value>
    [PaymentField(Label = "Pub/Sub Push Audience", Required = true, Help = "Google Pub/Sub authenticated push 配置的 audience")]
    public string GooglePaymentPubSubPushAudience { get; set; } = string.Empty;

    /// <summary>
    /// Google Pub/Sub 推送订阅用于签发 OIDC JWT 的服务账号邮箱。
    /// </summary>
    /// <remarks>
    /// Gets or sets the email of the service account that signs the OIDC JWT for the Google Pub/Sub push subscription.
    /// </remarks>
    /// <value>Pub/Sub 推送服务账号邮箱 / Pub/Sub push service account email</value>
    [PaymentField(Label = "Pub/Sub Push 服务账号", Required = true, Help = "Pub/Sub push authentication 使用的 service account email")]
    public string GooglePaymentPubSubPushServiceAccountEmail { get; set; } = string.Empty;

    /// <summary>
    /// 是否为沙盒环境，默认为 true。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether this is the sandbox environment; true by default.
    /// </remarks>
    /// <value>沙盒环境为 <c>true</c>；否则为 <c>false</c> / <c>true</c> for the sandbox environment; otherwise <c>false</c></value>
    [PaymentField(Label = "沙盒环境")]
    public bool GooglePaymentIsSandbox { get; set; } = true;

    /// <summary>
    /// API 超时时间（秒），默认 30。
    /// </summary>
    /// <remarks>
    /// Gets or sets the API timeout in seconds; 30 by default.
    /// </remarks>
    /// <value>API 超时时间（秒） / API timeout in seconds</value>
    [PaymentField(Label = "API 超时（秒）")]
    public int GooglePaymentTimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// 是否启用详细日志，默认为 false。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether detailed logging is enabled; false by default.
    /// </remarks>
    /// <value>启用详细日志为 <c>true</c>；否则为 <c>false</c> / <c>true</c> when detailed logging is enabled; otherwise <c>false</c></value>
    [PaymentField(Label = "启用详细日志")]
    public bool GooglePaymentEnableDetailedLogging { get; set; } = false;
}