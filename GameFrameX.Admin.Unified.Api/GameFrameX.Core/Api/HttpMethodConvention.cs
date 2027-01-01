using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Routing;

namespace GameFrameX.Core.Api;

/// <summary>仅为没有 HTTP 方法约束的接口补齐请求匹配及 OpenAPI 元数据。</summary>
public sealed class HttpMethodConvention : IActionModelConvention
{
    public void Apply(ActionModel action)
    {
        if (!typeof(Service.BaseController).IsAssignableFrom(action.Controller.ControllerType)
            && !typeof(IAdminApiController).IsAssignableFrom(action.Controller.ControllerType))
        {
            return;
        }

        foreach (var selector in action.Selectors)
        {
            if (selector.ActionConstraints.OfType<HttpMethodActionConstraint>().Any()
                || selector.EndpointMetadata.OfType<IHttpMethodMetadata>().Any())
            {
                continue;
            }

            var methods = new[] { AdminApiRouteNaming.GetDefaultHttpMethod(action.ActionMethod) };
            selector.ActionConstraints.Add(new HttpMethodActionConstraint(methods));
            selector.EndpointMetadata.Add(new HttpMethodMetadata(methods));
        }
    }
}
