using System.Collections.Concurrent;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace GameFrameX.Core.Api;

/// <summary>以管理控制器唯一的构造注入类型绑定共享 CRUD，缺少或无法确定绑定时拒绝调用。</summary>
internal static class AdminServiceBinding
{
    private static readonly ConcurrentDictionary<Type, Type> ServiceTypes = new();

    internal static ControllerActionDescriptor RequireAction(HttpContext? context, Type serviceType, string action)
    {
        var descriptor = context?.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
        if (descriptor == null || string.IsNullOrWhiteSpace(descriptor.AttributeRouteInfo?.Template)
            || !string.Equals(descriptor.ActionName, action, StringComparison.OrdinalIgnoreCase)
            || ServiceType(descriptor) != serviceType)
        {
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        }

        return descriptor;
    }

    internal static Type ServiceType(ControllerActionDescriptor descriptor)
    {
        return ServiceTypes.GetOrAdd(descriptor.ControllerTypeInfo.AsType(), ResolveServiceType);
    }

    private static Type ResolveServiceType(Type controllerType)
    {
        var constructors = controllerType.GetConstructors();
        var parameters = constructors.Length == 1 ? constructors[0].GetParameters() : null;
        if (parameters?.Length == 1)
        {
            return parameters[0].ParameterType;
        }

        throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
    }
}
