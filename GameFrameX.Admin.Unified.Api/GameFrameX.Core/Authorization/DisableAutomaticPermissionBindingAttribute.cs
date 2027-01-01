namespace GameFrameX.Core.Authorization;

/// <summary>禁止推导辅助权限绑定，显式授权和业务拒绝逻辑仍独立执行。</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class DisableAutomaticPermissionBindingAttribute : Attribute
{
}
