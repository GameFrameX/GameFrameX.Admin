using Microsoft.AspNetCore.Mvc;

namespace GameFrameX.Core.Authorization;

/// <summary>
/// 标记平台级操作端点：按平台角色（全局权限）授权，不依赖任何应用的成员授权。
/// </summary>
/// <remarks>
/// Marks a platform-level endpoint: it is authorized by platform roles (global permissions) and does not depend on any application membership.
/// </remarks>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class PlatformScopedAttribute : Attribute, IFilterMetadata
{
}
