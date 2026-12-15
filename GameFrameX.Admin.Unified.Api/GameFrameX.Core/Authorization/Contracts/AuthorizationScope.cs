namespace GameFrameX.Core.Authorization.Contracts;

/// <summary>
/// 端点的资源作用域。
/// </summary>
public enum AuthorizationScope
{
    /// <summary>平台级操作：按平台角色授权。</summary>
    Platform = 0,

    /// <summary>混合资源：请求期放行登录主体，由服务在副作用前按真实对象校验。</summary>
    Mixed = 1,

    /// <summary>应用业务：按目标应用的成员关系与动作授权。</summary>
    Application = 2,

    /// <summary>动作尚无可用于登记的作用域来源，须经启动校验解析，不能据此放行。</summary>
    Unclassified = 3,

}
