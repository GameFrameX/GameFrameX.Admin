namespace GameFrameX.Core.Middleware;

/// <summary>
/// 传输签名验证配置（hmac-foundation-migration 落地； sig-keyring-server 调整启用语义）。
/// </summary>
public sealed class SignatureValidationOptions
{
    /// <summary>
    /// 灰度强制开关，默认关闭；仍验证请求实际提供的凭证以建立可信应用归属。
    /// 打开后验签失败按 App 级 RiskEnforcementMode 分流（FailClosed 拒绝 / AuditOnly、FailOpen 记录放行）。
    /// 关闭、公开启动豁免或风险放行都不能使失败凭证成为可信归属。
    /// </summary>
    public bool IsEnabled { get; set; }

    /// <summary>
    /// v1 常量签名密钥。默认值与客户端 NetLib.ApiServerHttpRequest.SignatureSecret 同源
    /// （密钥维持常量模式）。 起仅为 v1 过渡期回退路径，App 级 v2 密钥环
    /// （AppSignatureKeyEntity）是正式密钥来源； 全量切换后本常量退役。
    /// </summary>
    public string Secret { get; set; } = "iwyWDopevzWv7zyriHi3DDtuwpKMOzfFPq0lkNITV44cPGD_";

    /// <summary>
    /// 时间戳容忍窗口（秒），双侧对称。
    /// </summary>
    public int TimestampToleranceSeconds { get; set; } = 300;

    /// <summary>
    /// 防重放记账 TTL（秒），不小于 2 × 时间窗。
    /// </summary>
    public int ReplayTtlSeconds { get; set; } = 600;
}
