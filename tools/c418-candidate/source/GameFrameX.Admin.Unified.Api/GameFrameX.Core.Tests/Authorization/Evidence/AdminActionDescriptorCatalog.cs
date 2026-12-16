using System.Reflection;
using GameFrameX.Application.Platform.Job;
using GameFrameX.Core.Api;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Role;
using GameFrameX.Web.Api.ApiRouting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GameFrameX.Core.Tests.Authorization.Evidence;

/// <summary>
/// 用与正式宿主相同的 MVC 约定在进程内构造真实动作描述符集合。
/// 只装配控制器发现所需的 MVC 服务，不装配数据库、鉴权或任何宿主服务；描述符来自 MVC 自身的动作描述符提供器。
/// </summary>
internal static class AdminActionDescriptorCatalog
{
    private static readonly Lazy<IReadOnlyList<AdminActionKey>> Cache = new(Collect, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// 全部实际动作键（同一动作多谓词分行，重复键不去重），按方法、路径、模板排序。
    /// </summary>
    public static IReadOnlyList<AdminActionKey> All => Cache.Value;

    /// <summary>
    /// 收集全部实际动作键；重复键由调用方检查。
    /// </summary>
    public static IReadOnlyList<AdminActionKey> Collect()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var mvc = builder.Services.AddControllersWithViews().AddAdminServiceControllers();
        mvc.PartManager.ApplicationParts.Clear();
        mvc.PartManager.ApplicationParts.Add(new AssemblyPart(typeof(RoleService).Assembly));
        mvc.PartManager.ApplicationParts.Add(new AssemblyPart(typeof(SystemJobService).Assembly));
        using var application = builder.Build();
        var provider = application.Services.GetRequiredService<Microsoft.AspNetCore.Mvc.Infrastructure.IActionDescriptorCollectionProvider>();
        var keys = new List<AdminActionKey>();
        foreach (var descriptor in provider.ActionDescriptors.Items.OfType<ControllerActionDescriptor>())
        {
            var template = descriptor.AttributeRouteInfo?.Template;
            if (string.IsNullOrWhiteSpace(template) || descriptor.MethodInfo.GetCustomAttribute<Microsoft.AspNetCore.Mvc.NonActionAttribute>() != null)
            {
                continue;
            }

            var routePath = ApiEndpointIdentity.NormalizeRoutePath(template);
            if (string.IsNullOrEmpty(routePath) || !routePath.StartsWith("api/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var method in AdminApiEndpointMetadata.GetHttpMethods(descriptor.EndpointMetadata))
            {
                var normalized = ApiEndpointIdentity.NormalizeHttpMethod(method);
                if (string.IsNullOrEmpty(normalized))
                {
                    continue;
                }

                keys.Add(new AdminActionKey(normalized, routePath, template, descriptor));
            }
        }

        return keys.OrderBy(k => k.HttpMethod, StringComparer.Ordinal).ThenBy(k => k.RoutePath, StringComparer.Ordinal).ThenBy(k => k.Template, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// 端点实际持有的标记特性集合（类级含继承，方法级含继承），与目录登记时的判定口径一致。
    /// </summary>
    public static IReadOnlyDictionary<string, bool> Flags(AdminActionKey key)
    {
        var descriptor = key.Descriptor;
        bool Has<T>() where T : Attribute => descriptor.EndpointMetadata.OfType<T>().Any() || key.Method.GetCustomAttribute<T>() != null;
        return new Dictionary<string, bool>
        {
            ["is_public"] = Has<Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute>(),
            ["is_authenticated_only"] = Has<AuthenticatedOnlyAttribute>(),
            ["is_platform_scoped"] = Has<PlatformScopedAttribute>(),
            ["is_mixed_scoped"] = Has<MixedScopedAttribute>(),
            ["is_read_action"] = Has<ApplicationReadActionAttribute>(),
        };
    }

    /// <summary>
    /// 同一虚方法链上每一层直接声明的标记（不含继承），从最派生到最初声明。
    /// </summary>
    public static IReadOnlyList<MethodInfo> DeclarationChain(AdminActionKey key)
    {
        var chain = new List<MethodInfo>();
        MethodInfo current = key.Method;
        while (true)
        {
            chain.Add(current);
            var baseDefinition = current.GetBaseDefinition();
            if (baseDefinition == current || current.DeclaringType == baseDefinition.DeclaringType)
            {
                break;
            }

            current = baseDefinition;
        }

        return chain;
    }

    /// <summary>
    /// 方法上直接声明的标记（不含继承）。
    /// </summary>
    public static string[] Markers(MethodInfo method)
    {
        var markers = new List<string>();
        if (method.IsDefined(typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute), false)) markers.Add("AllowAnonymous");
        if (method.IsDefined(typeof(AuthenticatedOnlyAttribute), false)) markers.Add("AuthenticatedOnly");
        if (method.IsDefined(typeof(PlatformScopedAttribute), false)) markers.Add("PlatformScoped");
        if (method.IsDefined(typeof(MixedScopedAttribute), false)) markers.Add("MixedScoped");
        if (method.IsDefined(typeof(ApplicationReadActionAttribute), false)) markers.Add("ApplicationReadAction");
        return markers.ToArray();
    }

    /// <summary>
    /// 实际接口映射中指向本动作方法的接口成员；未实际暴露的接口成员不会出现在描述符里，因此不会被计入。
    /// </summary>
    public static IReadOnlyList<string> InterfaceSources(AdminActionKey key)
    {
        var type = key.ConcreteType;
        var results = new List<string>();
        foreach (var interfaceType in type.GetInterfaces())
        {
            if (interfaceType.ContainsGenericParameters)
            {
                continue;
            }

            InterfaceMapping map;
            try
            {
                map = type.GetInterfaceMap(interfaceType);
            }
            catch (ArgumentException)
            {
                continue;
            }

            for (var index = 0; index < map.TargetMethods.Length; index++)
            {
                var target = map.TargetMethods[index];
                if (target != null && target.MethodHandle == key.Method.MethodHandle)
                {
                    results.Add(interfaceType.FullName + "::" + map.InterfaceMethods[index].Name);
                }
            }
        }

        return results;
    }
}
