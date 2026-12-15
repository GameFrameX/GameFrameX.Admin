using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Authorization.Contracts;
using GameFrameX.Core.Service.Role;
using GameFrameX.Application.Platform.Job;
using GameFrameX.Web.Api.ApiRouting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// 仅装配原版 MVC 发现服务，仅读端点元数据与实现身份，无数据库和宿主启动副作用。
var builder = WebApplication.CreateBuilder();
builder.Logging.ClearProviders();
var mvc = builder.Services.AddControllersWithViews().AddAdminServiceControllers();
mvc.PartManager.ApplicationParts.Clear();
mvc.PartManager.ApplicationParts.Add(new AssemblyPart(typeof(RoleService).Assembly));
mvc.PartManager.ApplicationParts.Add(new AssemblyPart(typeof(SystemJobService).Assembly));
using var app = builder.Build();
var references = new SortedDictionary<string, string>(StringComparer.Ordinal);
var rows = new SortedDictionary<string, string>(StringComparer.Ordinal);
var provider = app.Services.GetRequiredService<IActionDescriptorCollectionProvider>();
foreach (var action in provider.ActionDescriptors.Items.OfType<ControllerActionDescriptor>())
{
    if (string.IsNullOrWhiteSpace(action.AttributeRouteInfo?.Template) || action.MethodInfo.IsDefined(typeof(Microsoft.AspNetCore.Mvc.NonActionAttribute), true)) continue;
    var route = ApiEndpointIdentity.NormalizeRoutePath(action.AttributeRouteInfo.Template);
    if (!route.StartsWith("api/", StringComparison.OrdinalIgnoreCase)) continue;
    var type = action.ControllerTypeInfo.AsType();
    bool Has<T>() where T : Attribute => action.EndpointMetadata.OfType<T>().Any() || action.MethodInfo.IsDefined(typeof(T), true);
    var flags = string.Concat(new[] { Has<AllowAnonymousAttribute>(), Has<AuthenticatedOnlyAttribute>(), Has<PlatformScopedAttribute>(), Has<MixedScopedAttribute>(), Has<ApplicationReadActionAttribute>() }.Select(b => b ? '1' : '0'));
    foreach (var verb in AdminApiEndpointMetadata.GetHttpMethods(action.EndpointMetadata))
    {
        var key = string.Join('\t', "web", ApiEndpointIdentity.NormalizeHttpMethod(verb), route);
        var identity = EndpointImplementationIdentity.Of(type, action.MethodInfo);
        if (flags == "00000")
        {
            var owner = type;
            while (owner != null && !(owner.IsGenericType && owner.GetGenericTypeDefinition() == typeof(GameFrameX.Core.Service.Base.BaseService<>))) owner = owner.BaseType;
            var direct = owner?.GetField("HasDirectApplicationOwnership", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
            var parent = owner?.GetField("HasParentApplicationOwnership", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
            references.Add(key, string.Join('\t', OriginalGuardReferences.Collect(action.MethodInfo, type), owner?.GetGenericArguments()[0].FullName ?? "", direct ?? "", parent ?? ""));
        }
        rows.Add(key, string.Join('\t', key, flags, identity));
    }
}

File.WriteAllLines(args[0], rows.Values, new UTF8Encoding(false));
Console.WriteLine($"{rows.Count} descriptors; SHA256 {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[0])))}");

File.WriteAllLines(args[1], references.Select(p => p.Key + "\t" + p.Value), new UTF8Encoding(false));
