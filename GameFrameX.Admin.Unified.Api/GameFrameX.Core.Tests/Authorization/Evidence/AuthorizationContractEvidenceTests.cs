using System.Reflection;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Authorization.Contracts;
using GameFrameX.Core.Tests.Authorization.Evidence;
using static GameFrameX.Core.Tests.Authorization.Evidence.AuthorizationEvidenceEnvironment;

namespace GameFrameX.Core.Tests.Authorization.Evidence;

/// <summary>
/// 候选侧的继承有效描述导出：按契约解析每个继承键，给出来源链、域、身份、动作、绑定方式与有效菜单标识，
/// 并给出与端点元数据直接读到的标记的逐键对照。导出只读，不写库、不触发目录同步。
/// </summary>
public sealed class AuthorizationContractEvidenceTests
{
    /// <summary>
    /// 导出 <c>inherited-effective.tsv</c>（继承键的契约解析结果）与 <c>catalog-comparison.tsv</c>（新旧标记逐键对照）。
    /// </summary>
    [SkippableFact]
    public void Export_InheritedEffective_ResolvesEveryInheritedKeyWithTraceableSources()
    {
        var directory = ResolveDirectory();
        Skip.If(directory == null, "未配置 " + DirectoryVariable + "，跳过证据导出。");
        Directory.CreateDirectory(directory);
        using var database = EvidenceDatabase.Open();
        var bindings = database.Bindings();
        var byRoute = bindings.Where(b => b.Effective).ToLookup(b => b.RouteKey, StringComparer.OrdinalIgnoreCase);
        var keys = AdminActionDescriptorCatalog.All;

        var metadata = keys.ToDictionary(
            k => k.Key,
            k => new AuthorizationEndpointFlags(
                k.Descriptor.EndpointMetadata.OfType<Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute>().Any() || k.Method.GetCustomAttribute<Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute>() != null,
                k.Descriptor.EndpointMetadata.OfType<AuthenticatedOnlyAttribute>().Any() || k.Method.GetCustomAttribute<AuthenticatedOnlyAttribute>() != null,
                k.Descriptor.EndpointMetadata.OfType<PlatformScopedAttribute>().Any() || k.Method.GetCustomAttribute<PlatformScopedAttribute>() != null,
                k.Descriptor.EndpointMetadata.OfType<MixedScopedAttribute>().Any() || k.Method.GetCustomAttribute<MixedScopedAttribute>() != null,
                k.Descriptor.EndpointMetadata.OfType<ApplicationReadActionAttribute>().Any() || k.Method.GetCustomAttribute<ApplicationReadActionAttribute>() != null),
            StringComparer.OrdinalIgnoreCase);

        var effectiveRows = new List<IEnumerable<object?>>
        {
            new object[] { "host", "http_method", "route_path", "concrete_type", "generic_arguments", "action_method", "declaring_type", "chain", "interface_sources", "kind",
                           "identity", "scope", "is_read_action", "sources", "reasons", "conflicts", "binding_mode", "effective_menu_ids" },
        };
        var comparisonRows = new List<IEnumerable<object?>>
        {
            new object[] { "http_method", "route_path", "dimension", "metadata_value", "resolved_value", "sources" },
        };
        var descriptions = new List<EndpointAuthorizationDescription>();
        foreach (var key in keys)
        {
            var description = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(key.ConcreteType, key.Method, key.HttpMethod, key.RoutePath));
            descriptions.Add(description);
            var chain = AuthorizationContractResolver.VirtualChain(key.Method);
            var interfaces = AdminActionDescriptorCatalog.InterfaceSources(key);
            var inherited = key.Method.DeclaringType != key.ConcreteType || chain.Count > 1 || interfaces.Count > 0;
            if (!inherited)
            {
                continue;
            }

            var effective = byRoute[key.Key].ToList();
            effectiveRows.Add(new object[]
            {
                AdminActionKey.Host, key.HttpMethod, key.RoutePath, key.ConcreteType.FullName,
                key.ConcreteType.IsGenericType ? string.Join(",", key.ConcreteType.GetGenericArguments().Select(a => a.Name)) : string.Empty,
                key.Method.Name, key.Method.DeclaringType!.FullName,
                string.Join(" > ", chain.Select(m => m.DeclaringType!.FullName + "::" + m.Name)), string.Join("|", interfaces),
                chain.Count > 1 && key.Method.DeclaringType == key.ConcreteType ? "override" : chain.Count > 1 ? "override-inherited" : key.Method.DeclaringType != key.ConcreteType ? "direct-inherit" : "interface-implement",
                description.Identity.ToString(), description.Scope.ToString(), description.IsReadAction,
                string.Join("|", description.Sources.Select(s => s.Marker + "@" + s.Level + ":" + s.Source)),
                string.Join("；", description.Reasons), string.Join("|", description.Conflicts.Select(c => c.Code)),
                effective.Count == 0 ? "none" : effective.All(b => b.IsAuto) ? "auto" : effective.All(b => !b.IsAuto) ? "explicit" : "explicit+auto",
                string.Join("|", effective.Select(b => b.MenuId.ToString()).OrderBy(v => v, StringComparer.Ordinal)),
            });
        }

        foreach (var difference in AuthorizationCatalogComparison.Compare(metadata, descriptions))
        {
            var parts = difference.Key.Split(' ', 2);
            comparisonRows.Add(new object[] { parts[0], parts[1], difference.Dimension, difference.Previous, difference.Current, difference.Sources });
        }

        WriteTsv(Path.Combine(directory, "inherited-effective.tsv"), effectiveRows);
        WriteTsv(Path.Combine(directory, "catalog-comparison.tsv"), comparisonRows);
    }
}
