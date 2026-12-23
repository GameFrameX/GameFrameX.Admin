using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GameFrameX.Core.Bootstrap;

/// <summary>
/// 健康探针端点的协议版本缺头豁免标记：探针来自容器编排 / 负载均衡，不携带 X-Proto-Ver。
/// </summary>
public sealed class HealthProbeProtoVersionExemptMetadata : Middleware.IProtoVersionExempt
{
}
