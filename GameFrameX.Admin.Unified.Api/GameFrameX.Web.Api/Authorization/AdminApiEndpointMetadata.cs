using System.Reflection;
using GameFrameX.Core.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Routing;

namespace GameFrameX.Web.Api.Authorization;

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
            // 混合资源由服务根据实际对象校验应用或平台权限。
        {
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

    public static IReadOnlyList<string> GetHttpMethods(IEnumerable<object> endpointMetadata)
    {
        return endpointMetadata.OfType<IHttpMethodMetadata>().Single().HttpMethods;
    }

    /// <summary>启动同步和诊断均以 MVC 最终动作描述符为准，仅收录管理端 api 路径。</summary>
    public static IEnumerable<(ControllerActionDescriptor Action, string Method, string Path, string Key)> Enumerate(
        IActionDescriptorCollectionProvider provider)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var action in provider.ActionDescriptors.Items.OfType<ControllerActionDescriptor>())
        {
            var path = ApiEndpointIdentity.NormalizeRoutePath(action.AttributeRouteInfo?.Template);
            if (!path.StartsWith("api/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var verb in GetHttpMethods(action.EndpointMetadata))
            {
                var method = ApiEndpointIdentity.NormalizeHttpMethod(verb);
                var key = ApiEndpointIdentity.ToEndpointKey(method, path);
                if (!keys.Add(key))
                {
                    throw new InvalidOperationException($"管理端接口重复 {key}");
                }

                yield return (action, method, path, key);
            }
        }
    }
}
