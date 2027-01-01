namespace GameFrameX.Core.Authorization;

/// <summary>辅助接口复用同一控制器中指定方法的显式按钮权限。</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class UsePermissionOfAttribute : Attribute
{
    public UsePermissionOfAttribute(string actionMethod)
    {
        ActionMethod = actionMethod;
    }

    public string ActionMethod { get; }
}
