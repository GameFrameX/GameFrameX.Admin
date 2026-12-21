// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相应法律法规和许可证的要求。
//
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
//
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任。

using GameFrameX.Payment.Abstract;

namespace GameFrameX.Payment.Xsolla.Option;

/// <summary>
/// Xsolla 支付渠道的支付配置（Option）：商户、项目、密钥以及登录管理器相关参数。
/// </summary>
/// <remarks>
/// Option setting of the Xsolla payment channel: merchant, project and key parameters, together with the Login manager parameters.
/// </remarks>
[PaymentChannel("xsolla", "Xsolla")]
public sealed class XsollaPayOptionSetting : IPaymentOptionSetting
{
    /// <summary>
    /// 商户 ID。
    /// </summary>
    /// <remarks>
    /// Gets or sets the merchant ID.
    /// </remarks>
    /// <value>商户 ID / Merchant ID</value>
    [PaymentField(Label = "商户 ID", Required = true)]
    public int XsollaPaymentMerchantId { get; set; }

    /// <summary>
    /// 项目 ID，从发布商账户的项目列表获取。
    /// </summary>
    /// <remarks>
    /// Gets or sets the project ID, obtained from the project list of the Publisher Account (https://publisher.xsolla.com/{merchantId}/projects).
    /// </remarks>
    /// <value>项目 ID / Project ID</value>
    [PaymentField(Label = "项目 ID", Required = true)]
    public int XsollaPaymentProjectId { get; set; }

    /// <summary>
    /// API 密钥，从发布商账户的 API 密钥页面获取。
    /// </summary>
    /// <remarks>
    /// Gets or sets the API key, obtained from the API key page of the Publisher Account (https://publisher.xsolla.com/{merchantId}/settings/api_key).
    /// </remarks>
    /// <value>API 密钥 / API key</value>
    [PaymentField(Label = "API 密钥", Sensitive = true)]
    public string XsollaPaymentApiKey { get; set; } = string.Empty;

    /// <summary>
    /// WebHook 密钥。
    /// </summary>
    /// <remarks>
    /// Gets or sets the webhook secret key.
    /// </remarks>
    /// <value>WebHook 密钥 / Webhook secret key</value>
    [PaymentField(Label = "WebHook 密钥", Sensitive = true)]
    public string XsollaPaymentWebHookSecretKey { get; set; } = string.Empty;

    /// <summary>
    /// 登录项目 ID，从项目的登录管理器中获取。
    /// </summary>
    /// <remarks>
    /// Gets or sets the Login project ID, obtained from the Login manager of the project (https://publisher.xsolla.com/{merchantId}/projects/{projectId}/login).
    /// </remarks>
    /// <value>登录项目 ID / Login project ID</value>
    [PaymentField(Label = "登录项目 ID")]
    public string XsollaPaymentLoginProjectId { get; set; } = string.Empty;

    /// <summary>
    /// 登录管理器中创建的 OAuth2.0 客户端 ID。
    /// </summary>
    /// <remarks>
    /// Gets or sets the OAuth 2.0 client ID created in the Login manager.
    /// </remarks>
    /// <value>OAuth2.0 客户端 ID / OAuth 2.0 client ID</value>
    [PaymentField(Label = "OAuth2.0 Client ID")]
    public string XsollaPaymentClientId { get; set; } = string.Empty;

    /// <summary>
    /// 登录管理器中创建的 OAuth2.0 客户端密钥。
    /// </summary>
    /// <remarks>
    /// Gets or sets the OAuth 2.0 client secret created in the Login manager.
    /// </remarks>
    /// <value>OAuth2.0 客户端密钥 / OAuth 2.0 client secret</value>
    [PaymentField(Label = "OAuth2.0 Client Secret", Sensitive = true)]
    public string XsollaPaymentClientSecret { get; set; } = string.Empty;

    /// <summary>
    /// 沙盒测试邮箱。使用沙盒支付时必须设置，正式环境不需要。
    /// </summary>
    /// <remarks>
    /// Gets or sets the sandbox test email address. It is required for sandbox payments and not needed in the production environment.
    /// </remarks>
    /// <value>沙盒测试邮箱 / Sandbox test email address</value>
    [PaymentField(Label = "沙盒测试邮箱", Help = "沙盒支付必填")]
    public string XsollaPaymentEmail { get; set; } = string.Empty;
}