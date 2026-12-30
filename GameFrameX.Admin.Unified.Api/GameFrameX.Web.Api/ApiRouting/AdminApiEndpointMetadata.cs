using System.Reflection;
using GameFrameX.Core.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;

namespace GameFrameX.Web.Api.ApiRouting;

/// <summary>
/// Admin API 端点元数据读取规则。
/// </summary>
public static class AdminApiEndpointMetadata
{
    /// <summary>权限目录与 OpenAPI 共同读取动作声明，未标注的业务操作默认要求应用授权。</summary>
    public static (bool IsPublic, bool IsAuthenticatedOnly, bool IsPlatformScoped, ApplicationHeaderRequirement ApplicationHeader)
        GetAuthorization(ControllerActionDescriptor action)
    {
        T? Find<T>() where T : Attribute
        {
            return action.MethodInfo.GetCustomAttribute<T>() ?? action.EndpointMetadata.OfType<T>().LastOrDefault();
        }

        var isPublic = Find<AllowAnonymousAttribute>() != null;
        var authenticated = Find<AuthenticatedOnlyAttribute>();
        var platform = Find<PlatformScopedAttribute>() != null;
        var header = ApplicationHeaderRequirement.Required;
        if (Find<MixedScopedAttribute>() != null)
        {
            // 混合资源由服务根据实际对象校验应用或平台权限。
            header = ApplicationHeaderRequirement.Optional;
        }
        else if (isPublic)
        {
            header = ApplicationHeaderRequirement.None;
        }
        else if (authenticated != null)
        {
            header = authenticated.ApplicationHeader;
        }
        else if (platform)
        {
            header = ApplicationHeaderRequirement.None;
        }

        return (isPublic, authenticated != null, platform, header);
    }

    /// <summary>
    /// 读取端点 HTTP method；显式路由约定写入 <see cref="IHttpMethodMetadata"/>，旧 Attribute metadata 继续兼容。
    /// </summary>
    public static IReadOnlyList<string> GetHttpMethods(IEnumerable<object> endpointMetadata)
    {
        var methods = endpointMetadata.OfType<IHttpMethodMetadata>()
                                      .SelectMany(m => m.HttpMethods ?? Array.Empty<string>())
                                      .Concat(endpointMetadata.OfType<HttpMethodAttribute>().SelectMany(m => m.HttpMethods ?? Array.Empty<string>()))
                                      .Where(m => !string.IsNullOrWhiteSpace(m))
                                      .Distinct(StringComparer.OrdinalIgnoreCase)
                                      .ToList();

        if (methods.Count == 0)
        {
            methods.Add("POST");
        }

        return methods;
    }
}