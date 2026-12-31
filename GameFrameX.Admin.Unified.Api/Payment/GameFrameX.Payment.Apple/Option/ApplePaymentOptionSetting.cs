using GameFrameX.Payment.Abstract;

namespace GameFrameX.Payment.Apple.Option;

[PaymentChannel("apple", "Apple")]
public class ApplePaymentOptionSetting : IPaymentOptionSetting
{
    /// <summary>
    /// 获取或设置应用的 Bundle ID。必填，用于校验收据与交易是否属于本应用。
    /// </summary>
    /// <remarks>
    /// Gets or sets the application bundle ID. Required; used to check that a receipt or transaction belongs to this application.
    /// </remarks>
    /// <value>应用 Bundle ID / Application bundle ID</value>
    [PaymentField(Label = "应用 Bundle ID", Required = true)]
    public string ApplePaymentBundleId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置运行环境，取值为 <c>sandbox</c> 或 <c>production</c>，默认 <c>sandbox</c>。
    /// 只有 <c>sandbox</c>（不区分大小写）被视为沙盒，其它取值都按生产环境处理。
    /// </summary>
    /// <remarks>
    /// Gets or sets the environment, either <c>sandbox</c> or <c>production</c>; defaults to <c>sandbox</c>. Only <c>sandbox</c> (case-insensitive) is treated as the sandbox; any other value is treated as production.
    /// </remarks>
    /// <value>运行环境 / Environment</value>
    [PaymentField(Label = "环境", Options = new[] { "sandbox", "production", })]
    public string ApplePaymentEnvironment { get; set; } = "sandbox";

    /// <summary>
    /// 获取或设置 App Store Server API 密钥 ID。用于生成调用 Server API 的凭证，缺失时 Server API 验证路径失败。
    /// </summary>
    /// <remarks>
    /// Gets or sets the App Store Server API key ID. Used to build the credential for calling the Server API; the Server API verification path fails when it is missing.
    /// </remarks>
    /// <value>API 密钥 ID / API key ID</value>
    [PaymentField(Label = "API 密钥 ID")]
    public string ApplePaymentApiKeyId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置发行商 ID。用于生成调用 Server API 的凭证，缺失时 Server API 验证路径失败。
    /// </summary>
    /// <remarks>
    /// Gets or sets the issuer ID. Used to build the credential for calling the Server API; the Server API verification path fails when it is missing.
    /// </remarks>
    /// <value>发行商 ID / Issuer ID</value>
    [PaymentField(Label = "发行商 ID")]
    public string ApplePaymentIssuerId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置 App Store Server API 密钥的 .p8 私钥内容（完整文本）。敏感字段，只能通过后台支付渠道配置填写，不得提交到代码库。
    /// 缺失时 Server API 验证路径直接失败。
    /// </summary>
    /// <remarks>
    /// Gets or sets the full text of the .p8 private key of the App Store Server API key. This is a sensitive field: enter it through the admin payment channel settings and never commit it to the repository. The Server API verification path fails outright when it is missing.
    /// </remarks>
    /// <value>私钥内容 / Private key content</value>
    [PaymentField(Label = "私钥内容", Sensitive = true, Multiline = true, Help = "App Store Connect API 密钥 .p8 文件完整文本，从后台支付渠道配置中填写，禁止提交凭证文件")]
    public string ApplePaymentPrivateKey { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置 Apple Root CA 证书内容，支持 PEM 格式或 Base64 编码的 DER 格式。
    /// 用于验证 App Store Server API 返回的 JWS 签名，缺失时 Server API 验证路径失败。
    /// </summary>
    /// <remarks>
    /// <para>Gets or sets the Apple Root CA certificate content, in PEM format or Base64-encoded DER format. It is used to verify JWS signatures returned by the App Store Server API; the Server API verification path fails when it is missing.</para>
    /// <para>The certificate can be downloaded from <see href="https://www.apple.com/certificateauthority/">https://www.apple.com/certificateauthority/</see>.</para>
    /// </remarks>
    /// <value>Root CA 证书内容 / Root CA certificate content</value>
    [PaymentField(Label = "Root CA 证书", Multiline = true, Help = "PEM 或 Base64(DER)，从 https://www.apple.com/certificateauthority/ 下载")]
    public string ApplePaymentRootCertificate { get; set; } = string.Empty;

    [PaymentField(Label = "使用 Server API v2")]
    public bool ApplePaymentUseServerApiV2 { get; set; } = true;

    /// <summary>
    /// 获取当前是否为沙盒环境：运行环境为 <c>sandbox</c>（不区分大小写）时为 <c>true</c>。
    /// </summary>
    /// <remarks>
    /// Gets whether the current environment is the sandbox: <c>true</c> when the environment is <c>sandbox</c> (case-insensitive).
    /// </remarks>
    /// <value>沙盒环境为 <c>true</c>；否则为 <c>false</c> / <c>true</c> in the sandbox environment; otherwise <c>false</c></value>
    public bool IsSandbox
    {
        get { return ApplePaymentEnvironment.ToLower() == "sandbox"; }
    }

    /// <summary>
    /// 获取与当前运行环境对应的 App Store Server API 基础地址。
    /// </summary>
    /// <remarks>
    /// Gets the App Store Server API base URL for the current environment.
    /// </remarks>
    /// <value>Server API 基础地址 / Server API base URL</value>
    public string ServerApiBaseUrl
    {
        get
        {
            return IsSandbox
                       ? "https://api.storekit-sandbox.itunes.apple.com"
                       : "https://api.storekit.itunes.apple.com";
        }
    }
}
