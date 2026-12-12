namespace GameFrameX.Core.Authorization;

/// <summary>声明应用纯读动作，使 POST 查询可接受显式授予的读取按钮；此标记不授予权限或继承父页面权限。</summary>
[AttributeUsage(AttributeTargets.Method, Inherited = true)]
public sealed class ApplicationReadActionAttribute : Attribute
{
}
