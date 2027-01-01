using GameFrameX.Core.Api;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using GameFrameX.Core.Service;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;

namespace GameFrameX.Web.Api.ApiRouting;

public sealed class AdminApiControllerConvention : IApplicationModelConvention
{
    public void Apply(ApplicationModel application)
    {
        foreach (var controller in application.Controllers)
        {
            if (!typeof(IAdminApiController).IsAssignableFrom(controller.ControllerType.AsType()))
            {
                continue;
            }

            controller.ControllerName = AdminApiRouteRules.GetControllerRouteSegment(controller.ControllerType.AsType());
            controller.ApiExplorer.GroupName = AdminApiRouteRules.GetApiExplorerGroupName(controller.ControllerType.AsType());
            foreach (var selector in controller.Selectors)
            {
                selector.AttributeRouteModel = new AttributeRouteModel(new RouteAttribute(BaseController.RouteTemplate));
            }

            foreach (var action in controller.Actions)
            {
                ApplyActionRoute(action);
            }
        }
    }

    private static void ApplyActionRoute(ActionModel action)
    {
        var attribute = action.Attributes.OfType<HttpMethodAttribute>().SingleOrDefault();
        var method = attribute?.HttpMethods.First() ?? AdminApiRouteRules.GetDefaultHttpMethod(action.ActionMethod);
        var parameter = attribute == null && method == "GET"
            ? AdminApiRouteNaming.GetRouteParameterName(action.ActionMethod)
            : null;
        var actionSegment = AdminApiRouteRules.GetActionRouteSegment(action.ActionMethod, attribute);

        // 保留 MVC 原有的选择器、鉴权和请求约束。存量模板只提供动作名和可选参数段。
        foreach (var selector in action.Selectors)
        {
            var route = selector.AttributeRouteModel;
            if (route?.IsAbsoluteTemplate == true)
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(route?.Template))
            {
                var segments = route.Template.Split('/', 2);
                actionSegment = segments[0];
                route.Template = segments.Length == 2 ? segments[1] : null;
            }
            else if (parameter != null)
            {
                selector.AttributeRouteModel = new AttributeRouteModel(new RouteAttribute($"{{{parameter}}}"));
            }
        }

        action.RouteParameterTransformer = new ActionTokenTransformer(action.ActionName, actionSegment);
        ApplyParameterBinding(action, method, parameter);
    }

    // 只转换 URL 中的动作 token，描述符、审计与权限目录仍能读取原 MVC 动作名。
    private sealed class ActionTokenTransformer : IOutboundParameterTransformer
    {
        private readonly string _actionName;
        private readonly string _segment;

        public ActionTokenTransformer(string actionName, string segment)
        {
            _actionName = actionName;
            _segment = segment;
        }

        public string? TransformOutbound(object? value)
        {
            return string.Equals(value as string, _actionName, StringComparison.Ordinal) ? _segment : value?.ToString();
        }
    }

    private static void ApplyParameterBinding(ActionModel action, string httpMethod, string? routeParameterName)
    {
        foreach (var parameter in action.Parameters)
        {
            if (parameter.BindingInfo?.BindingSource != null) continue;

            if (string.Equals(parameter.ParameterName, routeParameterName, StringComparison.OrdinalIgnoreCase))
            {
                parameter.BindingInfo = new BindingInfo { BindingSource = BindingSource.Path };
                continue;
            }

            if (IsFormFile(parameter.ParameterInfo.ParameterType))
            {
                parameter.BindingInfo = new BindingInfo { BindingSource = BindingSource.FormFile };
                continue;
            }

            parameter.BindingInfo = new BindingInfo
            {
                BindingSource = IsBodyParameter(parameter.ParameterInfo.ParameterType, httpMethod)
                    ? BindingSource.Body
                    : BindingSource.Query
            };
        }
    }

    private static bool IsBodyParameter(Type type, string httpMethod)
    {
        if (!string.Equals(httpMethod, "POST", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(httpMethod, "PUT", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(httpMethod, "PATCH", StringComparison.OrdinalIgnoreCase))
            return false;

        var targetType = Nullable.GetUnderlyingType(type) ?? type;
        return targetType != typeof(string)
               && !targetType.IsPrimitive
               && !targetType.IsEnum
               && targetType != typeof(decimal)
               && targetType != typeof(Guid)
               && targetType != typeof(DateTime)
               && targetType != typeof(DateTimeOffset);
    }

    private static bool IsFormFile(Type type)
    {
        if (typeof(IFormFile).IsAssignableFrom(type)) return true;

        return type.IsGenericType
               && typeof(IEnumerable<IFormFile>).IsAssignableFrom(type);
    }
}
