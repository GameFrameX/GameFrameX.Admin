using SKIT.FlurlHttpClient.Wechat.TenpayV3;

namespace GameFrameX.Payment.Wechat.Option;

/// <summary>
/// 微信支付配置选项：在 SDK 的 TenpayV3 客户端选项之上补充应用 ID。
/// </summary>
/// <remarks>
/// WeChat Pay options: extends the TenpayV3 client options of the SDK with the application ID.
/// </remarks>
public sealed class WechatPayOptions : WechatTenpayClientOptions
{
    /// <summary>
    /// 获取或设置应用 ID，视调用场景为微信公众平台 AppId、开放平台 AppId、小程序 AppId 或企业微信 CorpId。
    /// </summary>
    /// <remarks>
    /// Gets or sets the application ID, which is the AppId of a WeChat Official Account, an Open Platform app or a Mini Program, or the CorpId of WeCom, depending on the scene.
    /// </remarks>
    /// <value>应用 ID / Application ID</value>
    public string AppId { get; set; } = null!; // c406-keep（D2.5 微信支付 SDK 原生 AppId 选项）
}