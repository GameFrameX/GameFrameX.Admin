using System.Reflection;
using GameFrameX.Core.Api;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Base;
using GameFrameX.Web.Api.ApiRouting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace DeclarationInspection;

/// <summary>实际动作键与闭合执行成员。</summary>
/// <remarks>Associates a normalized endpoint key with the dispatched member.</remarks>
internal sealed record Endpoint(string Key, Type Service, MethodInfo Method);

/// <summary>分别从 MVC 描述符和程序集反射构造动作集合。</summary>
/// <remarks>Builds independent MVC and reflection inventories for reconciliation.</remarks>
internal static class Inventory
{
    internal static readonly HashSet<string> Routes = typeof(CrudActionRoutes).GetFields()
        .Where(f => f.IsLiteral && f.FieldType == typeof(string))
        .Select(f => (string)f.GetRawConstantValue()!).ToHashSet(StringComparer.OrdinalIgnoreCase);
    private static readonly Type[] CrudBases = [typeof(BaseService<>), typeof(GenericCrudService<,,,,>), typeof(GenericCrudSelectService<,,,,>)];

    /// <summary>通过宿主的 MVC 部件和路由约定取得公开端点。</summary>
    /// <remarks>Discovers endpoints using the web assembly's MVC parts and conventions.</remarks>
    /// <returns>MVC 端点与独立发现的服务类型 / MVC endpoints and independently discovered service types</returns>
    internal static (Endpoint[] Endpoints, Type[] Services) Discover()
    {
        // 仅组装 MVC 描述符所需的服务，应用名使用真实 Web 程序集，以复用其 ApplicationParts 自动发现。
        var web = typeof(AdminApiControllerConvention).Assembly;
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { ApplicationName = web.GetName().Name });
        builder.Services.AddLogging();
        var mvc = builder.Services.AddControllersWithViews().AddAdminServiceControllers();
        using var provider = builder.Services.BuildServiceProvider();
        var descriptors = provider.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items;
        var endpoints = new List<Endpoint>();
        foreach (var descriptor in descriptors.OfType<ControllerActionDescriptor>()
                     .Where(d => typeof(IAdminApiController).IsAssignableFrom(d.ControllerTypeInfo)))
        {
            var template = descriptor.AttributeRouteInfo?.Template ?? throw new InvalidDataException("MVC 动作缺少路由模板");
            var verbs = descriptor.ActionConstraints!.OfType<HttpMethodActionConstraint>().Single().HttpMethods;
            endpoints.AddRange(verbs.Select(verb => new Endpoint(Key(verb, template), descriptor.ControllerTypeInfo, descriptor.MethodInfo)));
        }
        // 对账一侧自行从宿主程序集及其编译期部件发现控制器，不使用描述符中的控制器集合。
        var assemblies = web.GetCustomAttributes<ApplicationPartAttribute>().Select(a => Assembly.Load(a.AssemblyName)).Append(web).Distinct();
        var services = assemblies.SelectMany(a => a.ExportedTypes).Where(t => t.IsClass && t.IsPublic && !t.IsAbstract &&
            !t.ContainsGenericParameters && typeof(IAdminApiController).IsAssignableFrom(t)).ToArray();
        if (services.Length == 0 || endpoints.Count == 0) throw new InvalidDataException("Admin MVC 枚举为空");
        return (endpoints.ToArray(), services);
    }

    private static string Key(string verb, string template)
    {
        var key = ApiEndpointIdentity.ToEndpointKey(verb, template);
        if (key.Length == 0) throw new InvalidDataException("端点键缺失");
        return "Admin.Web " + key;
    }

    private static string[] Segments(MethodInfo method)
    {
        var verbs = method.GetCustomAttributes<HttpMethodAttribute>(true).ToArray();
        if (verbs.Length == 0) return [AdminApiRouteRules.GetActionRouteSegment(method, null)];
        return verbs.Select(a => a.Template ?? AdminApiRouteRules.GetActionRouteSegment(method, a)).ToArray();
    }

    private static bool CrudSlot(MethodInfo root) => root.DeclaringType!.IsGenericType &&
        CrudBases.Contains(root.DeclaringType.GetGenericTypeDefinition()) && root.IsPublic &&
        root.CustomAttributes.Any(a => typeof(HttpMethodAttribute).IsAssignableFrom(a.AttributeType));

    /// <summary>根据上游方法槽或已映射契约判定标准动作来源。</summary>
    /// <remarks>Identifies the action family from its upstream slot or mapped contract.</remarks>
    /// <param name="service">闭合服务类型 / Closed service type</param>
    /// <param name="method">描述符执行方法 / Dispatched method</param>
    /// <param name="contracts">映到此方法的接口成员 / Mapped interface members</param>
    /// <returns>来源类别；无对应契约时为空 / Family, or null for a custom action</returns>
    internal static string? Family(Type service, MethodInfo method, MethodInfo[] contracts)
    {
        var root = method.GetBaseDefinition();
        if (CrudSlot(root)) return "通用 CRUD 基类槽";
        if (root.DeclaringType != service && Segments(root).Any(Routes.Contains)) return "业务基类标准路由槽";
        if (contracts.Any(c => Segments(c).Any(Routes.Contains)) ||
            (contracts.Length > 0 && Segments(method).Any(Routes.Contains))) return "标准路由的真实接口实现";
        return null;
    }

    internal static bool PublicAction(MethodInfo method) => method.IsPublic && !method.IsStatic && !method.IsSpecialName &&
        !method.IsAbstract && !method.IsGenericMethod && method.GetBaseDefinition().DeclaringType != typeof(object) &&
        !method.IsDefined(typeof(NonActionAttribute), true);

    /// <summary>从上游契约反向枚举闭合服务公开的标准动作。</summary>
    /// <remarks>Enumerates exposed standard actions starting from their upstream declarations.</remarks>
    /// <param name="service">闭合服务类型 / Closed service type</param>
    /// <returns>完整键及实现成员 / Full keys and implementing members</returns>
    internal static IEnumerable<Endpoint> Independent(Type service)
    {
        var visible = service.GetMethods(BindingFlags.Public | BindingFlags.Instance).Where(PublicAction).ToArray();
        var slots = new HashSet<MethodInfo>();
        // 从上游声明反向寻找当前服务的派发目标，而主表从 MVC 的实际 MethodInfo 回溯。
        foreach (var ancestor in Members.Hierarchy(service).Skip(1))
        foreach (var upstream in ancestor.GetMethods(Members.Declared).Where(PublicAction))
        {
            var root = upstream.GetBaseDefinition();
            if (!CrudSlot(root) && !Segments(root).Any(Routes.Contains)) continue;
            foreach (var target in visible.Where(m => Members.Same(m.GetBaseDefinition(), root))) slots.Add(target);
        }
        foreach (var map in service.GetInterfaces().Select(service.GetInterfaceMap))
        for (var i = 0; i < map.TargetMethods.Length; i++)
        {
            var target = visible.SingleOrDefault(m => Members.Same(m, map.TargetMethods[i]));
            if (target != null && (Segments(map.InterfaceMethods[i]).Any(Routes.Contains) || Segments(target).Any(Routes.Contains)))
                slots.Add(target);
        }

        foreach (var method in slots)
        {
            var attributes = method.GetCustomAttributes<HttpMethodAttribute>(true).ToArray();
            if (attributes.Length == 0)
            {
                yield return new(Key(AdminApiRouteRules.GetDefaultHttpMethod(method), AdminApiRouteNaming.BuildRoutePath(service, method)), service, method);
                continue;
            }
            foreach (var attribute in attributes)
            {
                var route = AdminApiRouteRules.CombineRoute(AdminApiRouteRules.GetControllerRouteSegment(service),
                    AdminApiRouteRules.GetActionRouteSegment(method, attribute), attribute.Template);
                foreach (var verb in attribute.HttpMethods.DefaultIfEmpty("POST")) yield return new(Key(verb, route), service, method);
            }
        }
    }
}
