namespace GameFrameX.Client.Api.Filter;

/// <summary>当前动作只要求已验签的应用，允许尚未登录的玩家访问。</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class RequireApplicationOnlyAttribute : Attribute
{
}
