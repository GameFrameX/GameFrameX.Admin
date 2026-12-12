namespace GameFrameX.Core.Authorization;

/// <summary>
/// 混合资源写入口：登录主体先由 HTTP 策略验证，服务在副作用前根据持久化对象范围校验平台权限、应用动作或个人所有者。
/// 此标记不把动作变成本人自服务或平台白名单，动作仍可在应用角色模板中显式授予。
/// </summary>
[AttributeUsage(AttributeTargets.Method, Inherited = true)]
public sealed class MixedScopedAttribute : Attribute
{
}
