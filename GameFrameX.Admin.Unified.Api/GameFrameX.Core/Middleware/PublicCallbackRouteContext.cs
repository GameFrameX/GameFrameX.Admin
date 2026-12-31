namespace GameFrameX.Core.Middleware;

/// <summary>
/// 公开 provider 回调路由上下文。
/// <para>这些字段只标记 provider 与分包，不代表业务授权；业务动作仍必须通过 provider 签名或 JWT 校验。</para>
/// </summary>
public sealed record PublicCallbackRouteContext(
    string Provider,
    string CallbackKind,
    long? PackageId)
{
    /// <summary>
    /// HttpContext.Items 中保存已解析公开回调上下文的键。
    /// </summary>
    public const string ItemKey = "PublicCallbackRouteContext";

    /// <summary>支付渠道约定的应用路径参数。</summary>
    public const string ApplicationRouteKey = "appId"; // c406-keep（C424 D7 固定回调路由值键）

    /// <summary>公开回调路径中的分包参数，大小写独立于上下文成员。</summary>
    public const string PackageRouteKey = "packageId";
}