using GameFrameX.Core.Middleware;

namespace GameFrameX.Client.Api.GameOrder;

/// <summary>仅建单免版本请求头，仍要求对完整请求正文进行应用验签。</summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
internal sealed class OrderCreationProtocolVersionExemptAttribute : Attribute, IProtoVersionExempt
{
}
