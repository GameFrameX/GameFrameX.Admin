using Microsoft.AspNetCore.Routing;

namespace GameFrameX.Core.Api;

/// <summary>管理端公开的控制器和动作段保持首字母小写，机器协议沿用原始大小写。</summary>
public sealed class AdminRouteTokenTransformer : IOutboundParameterTransformer
{
    public string? TransformOutbound(object? value)
    {
        var token = value?.ToString();
        return string.IsNullOrEmpty(token) ? token : char.ToLowerInvariant(token[0]) + token[1..];
    }
}
