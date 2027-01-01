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

    /// <summary>按 MVC 实际方法定位同控制器的权限来源。只允许直接复用，禁止链式或循环传递授权。</summary>
    public static IReadOnlyList<ControllerActionDescriptor> GetPermissionSources(
        ControllerActionDescriptor action, IReadOnlyList<ControllerActionDescriptor> controllerActions)
    {
        var method = action.MethodInfo;
        var reuse = method.GetCustomAttribute<UsePermissionOfAttribute>();
        var selection = method.GetCustomAttribute<SelectionPermissionAttribute>();
        var disabled = method.IsDefined(typeof(DisableAutomaticPermissionBindingAttribute));
        if (reuse == null && selection == null && !disabled)
        {
            return Array.Empty<ControllerActionDescriptor>();
        }

        var authorization = GetAuthorization(action);
        if (authorization.IsPublic || authorization.IsAuthenticatedOnly ||
            (reuse != null && selection != null) || (disabled && (reuse != null || selection != null)))
        {
            throw new InvalidOperationException($"权限绑定声明冲突 {action.DisplayName}");
        }

        if (disabled)
        {
            return Array.Empty<ControllerActionDescriptor>();
        }

        var sources = new List<ControllerActionDescriptor>();
        void AddSource(ControllerActionDescriptor source)
        {
            var target = GetAuthorization(source);
            if (source.ControllerTypeInfo != action.ControllerTypeInfo || source.MethodInfo == method ||
                target != authorization || source.MethodInfo.IsDefined(typeof(DisableAutomaticPermissionBindingAttribute)) ||
                source.MethodInfo.IsDefined(typeof(UsePermissionOfAttribute)))
            {
                throw new InvalidOperationException($"无效的权限来源 {action.DisplayName} → {source.DisplayName}");
            }

            sources.Add(source);
        }

        if (selection != null)
        {
            // 两个下拉动作只共享显式按钮，不递归读取对方推导出的绑定。
            var peers = controllerActions.Where(candidate => candidate != action &&
                candidate.MethodInfo.IsDefined(typeof(SelectionPermissionAttribute))).ToArray();
            if (peers.Length > 1)
            {
                throw new InvalidOperationException($"下拉权限配对不唯一 {action.DisplayName}");
            }

            if (peers.Length == 1)
            {
                AddSource(peers[0]);
            }
        }

        var name = reuse?.ActionMethod ?? selection?.FallbackMethod;
        if (reuse != null || name != null)
        {
            var matches = controllerActions.Where(candidate => candidate.MethodInfo.Name == name).ToArray();
            if (matches.Length != 1 || matches[0].MethodInfo.IsDefined(typeof(SelectionPermissionAttribute)))
            {
                throw new InvalidOperationException($"权限来源缺失、重复或非独立动作 {action.DisplayName} → {name}");
            }

            AddSource(matches[0]);
        }

        return sources;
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
