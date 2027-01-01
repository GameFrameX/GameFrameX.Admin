namespace GameFrameX.Core.Authorization;

/// <summary>同一控制器的两个下拉动作优先共享显式按钮，均未声明按钮时复用指定查询方法。</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class SelectionPermissionAttribute : Attribute
{
    public SelectionPermissionAttribute(string? fallbackMethod = null)
    {
        FallbackMethod = fallbackMethod;
    }

    public string? FallbackMethod { get; }
}
