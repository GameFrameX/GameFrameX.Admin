namespace GameFrameX.Core.Authorization.Contracts;

/// <summary>
/// 授权标记的种类。每种标记对应一个只能在类或方法上声明的特性。
/// </summary>
public enum AuthorizationMarker
{
    /// <summary>匿名可访问（<see cref="Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute"/>）。</summary>
    AllowAnonymous = 0,

    /// <summary>仅需有效登录态，不按角色授权。</summary>
    AuthenticatedOnly = 1,

    /// <summary>平台级操作，按平台角色授权，不依赖任何应用成员关系。</summary>
    PlatformScoped = 2,

    /// <summary>混合资源入口，真实对象所属范围在服务内按副作用前的校验决定。</summary>
    MixedScoped = 3,

    /// <summary>应用纯读动作，使查询类 POST 可接受显式授予的读取按钮。</summary>
    ApplicationReadAction = 4,

    /// <summary>闭合标准写方法在强制写前复核中使用权威实体归属。</summary>
    StandardApplicationMutation = 5,

    /// <summary>实际方法在业务路径前无条件等待自己的应用写复核。</summary>
    AwaitedApplicationMutation = 6,
}
