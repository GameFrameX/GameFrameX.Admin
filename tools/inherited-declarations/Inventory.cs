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
internal sealed record Endpoint(string Key, Type Service, MethodInfo Method)
{
    internal string? Family { get; init; }
    internal MethodInfo? RouteSource { get; init; }
}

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
    /// <param name="fixture">隔离样例程序集，默认使用产品 Web 部件 / Optional isolated fixture assembly</param>
    /// <returns>MVC 端点与独立发现的服务类型 / MVC endpoints and independently discovered service types</returns>
    internal static (Endpoint[] Endpoints, Type[] Services) Discover(Assembly? fixture = null)
    {
        // 仅组装 MVC 描述符所需的服务，应用名使用真实 Web 程序集，以复用其 ApplicationParts 自动发现。
        var web = fixture ?? typeof(AdminApiControllerConvention).Assembly;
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

    private static IEnumerable<string> SelectorKeys(Type service, MethodInfo method, HttpMethodAttribute[] attributes)
    {
        if (attributes.Length == 0)
        {
            yield return Key(AdminApiRouteRules.GetDefaultHttpMethod(method), AdminApiRouteNaming.BuildRoutePath(service, method));
            yield break;
        }
        foreach (var attribute in attributes)
        {
            var route = AdminApiRouteRules.CombineRoute(AdminApiRouteRules.GetControllerRouteSegment(service),
                AdminApiRouteRules.GetActionRouteSegment(method, attribute), attribute.Template);
            foreach (var verb in attribute.HttpMethods.DefaultIfEmpty("POST")) yield return Key(verb, route);
        }
    }

    private static IEnumerable<string> DeclaredStandardKeys(Type service, MethodInfo method)
    {
        var declared = method.GetCustomAttributes<HttpMethodAttribute>(false).ToArray();
        if (declared.Length == 0)
        {
            // 纯覆写不引入新路由。根的命名约定、显式动作名与显式 HTTP 模板均可提供来源。
            if (!Members.Same(method, method.GetBaseDefinition()) &&
                string.IsNullOrWhiteSpace(method.GetCustomAttribute<ApiDescriptionSettingsAttribute>(false)?.Name)) return [];
            declared = method.GetCustomAttributes<HttpMethodAttribute>(true).ToArray();
        }
        return SelectorKeys(service, method, declared).Where(key => TargetStandardRoute(service, key));
    }

    private static bool CrudSlot(MethodInfo root) => root.DeclaringType!.IsGenericType &&
        CrudBases.Contains(root.DeclaringType.GetGenericTypeDefinition()) && root.IsPublic &&
        root.CustomAttributes.Any(a => typeof(HttpMethodAttribute).IsAssignableFrom(a.AttributeType));

    /// <summary>根据上游方法槽或已映射契约判定标准动作来源。</summary>
    /// <remarks>Identifies the action family from its upstream slot or mapped contract.</remarks>
    /// <param name="endpoint">选择器实际公开的键与派发方法 / Actual selector key and dispatched method</param>
    /// <param name="contracts">映到此方法的接口成员 / Mapped interface members</param>
    /// <returns>来源类别；无对应契约时为空 / Family, or null for a custom action</returns>
    internal static string? Family(Endpoint endpoint, MethodInfo[] contracts) => Family(endpoint, contracts, out _);

    internal static string? Family(Endpoint endpoint, MethodInfo[] contracts, out MethodInfo? routeSource)
    {
        var (key, service, method) = endpoint;
        var root = method.GetBaseDefinition();
        routeSource = null;
        if (CrudSlot(root)) return "通用 CRUD 基类槽";
        routeSource = Members.Chain(method).Reverse().FirstOrDefault(m => m.DeclaringType != service &&
            DeclaredStandardKeys(service, m).Contains(key));
        if (routeSource != null) return "业务基类标准路由槽";
        if (contracts.Any(ExplicitStandardContract)) return "接口显式标准模板的真实实现";
        if (contracts.Length > 0 && TargetStandardRoute(service, key)) return "接口目标公开标准路由";
        return null;
    }

    private static bool TargetStandardRoute(Type service, string key)
    {
        var path = key.Split(' ', 3)[2];
        var controller = AdminApiRouteRules.GetControllerRouteSegment(service);
        return Routes.Any(route => ApiEndpointIdentity.NormalizeRoutePath($"api/{controller}/{route}") == path);
    }

    private static bool ExplicitStandardContract(MethodInfo contract) =>
        contract.GetCustomAttributes<HttpMethodAttribute>(false).Any(a => a.Template != null && Routes.Contains(a.Template));

    internal static string Exclusion(MethodInfo[] contracts) => contracts.Length > 0
        ? "有真实接口映射，接口无显式标准模板且执行目标未公开标准路由"
        : "无通用 CRUD 槽，也无使用标准路由的上游类或接口契约";

    private static bool PublicSlot(MethodInfo method) => method.IsPublic && !method.IsStatic && !method.IsSpecialName &&
        !method.IsGenericMethod && method.GetBaseDefinition().DeclaringType != typeof(object) &&
        !method.IsDefined(typeof(NonActionAttribute), true);

    internal static bool PublicAction(MethodInfo method) => !method.IsAbstract && PublicSlot(method);

    /// <summary>从上游契约反向枚举闭合服务公开的标准动作。</summary>
    /// <remarks>Enumerates exposed standard actions starting from their upstream declarations.</remarks>
    /// <param name="service">闭合服务类型 / Closed service type</param>
    /// <returns>完整键及实现成员 / Full keys and implementing members</returns>
    internal static IEnumerable<Endpoint> Independent(Type service)
    {
        var visible = service.GetMethods(BindingFlags.Public | BindingFlags.Instance).Where(PublicAction).ToArray();
        var slots = new HashSet<MethodInfo>();
        var contractSlots = new HashSet<MethodInfo>();
        var mappedTargets = new HashSet<MethodInfo>();
        var business = new Dictionary<MethodInfo, Dictionary<string, MethodInfo>>();
        // 从上游声明反向寻找当前服务的派发目标，而主表从 MVC 的实际 MethodInfo 回溯。
        foreach (var ancestor in Members.Hierarchy(service).Skip(1))
        foreach (var upstream in ancestor.GetMethods(Members.Declared).Where(PublicSlot))
        {
            var root = upstream.GetBaseDefinition();
            var keys = DeclaredStandardKeys(service, upstream).ToArray();
            foreach (var target in visible.Where(m => Members.Same(m.GetBaseDefinition(), root)))
            {
                if (CrudSlot(root)) slots.Add(target);
                else if (keys.Length > 0)
                {
                    if (!business.TryGetValue(target, out var routes)) business[target] = routes = [];
                    foreach (var key in keys) routes[key] = upstream;
                }
            }
        }
        foreach (var map in service.GetInterfaces().Select(service.GetInterfaceMap))
        for (var i = 0; i < map.TargetMethods.Length; i++)
        {
            var target = visible.SingleOrDefault(m => Members.Same(m, map.TargetMethods[i]));
            if (target == null) continue;
            if (ExplicitStandardContract(map.InterfaceMethods[i])) contractSlots.Add(target);
            else mappedTargets.Add(target);
        }

        foreach (var method in slots.Union(contractSlots).Union(mappedTargets).Union(business.Keys))
        foreach (var key in SelectorKeys(service, method, method.GetCustomAttributes<HttpMethodAttribute>(true).ToArray()))
        {
            var introduced = business.GetValueOrDefault(method)?.GetValueOrDefault(key);
            var family = slots.Contains(method) ? "通用 CRUD 基类槽" : introduced != null ? "业务基类标准路由槽" :
                contractSlots.Contains(method) ? "接口显式标准模板的真实实现" :
                mappedTargets.Contains(method) && TargetStandardRoute(service, key) ? "接口目标公开标准路由" : null;
            if (family != null) yield return new(key, service, method) { Family = family, RouteSource = introduced };
        }
    }
}
