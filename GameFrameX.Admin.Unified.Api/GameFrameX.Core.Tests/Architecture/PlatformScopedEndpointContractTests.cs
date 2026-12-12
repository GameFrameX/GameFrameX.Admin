using Microsoft.AspNetCore.Authorization;
using System.Reflection;
using GameFrameX.Core.Api;
using GameFrameX.Core.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GameFrameX.Core.Tests.Architecture;

/// <summary>
/// 平台级操作端点契约守护：登记为平台级（[PlatformScoped]）的 Admin 端点必须与全局白名单基线逐条一致。
/// <para>未登记的非公开、非仅需登录端点一律按目标应用的成员授权判定，因此多标会把应用操作放进平台角色，少标会把平台操作挡在应用授权之外。</para>
/// </summary>
public sealed class PlatformScopedEndpointContractTests
{
    private static readonly string[] ControllerBaseAssemblies =
    {
        "GameFrameX.Application",
        "GameFrameX.Core",
    };

    [Fact]
    public void PlatformScopedEndpoints_MatchGlobalAllowlistBaseline()
    {
        var baselinePath = Path.Combine(FindApiRoot(), "GameFrameX.Core.Tests", "Architecture", "PlatformScopedEndpoints.baseline.txt");
        var baseline = File.ReadAllLines(baselinePath)
                          .Select(line => line.Split(" // ")[0].Trim())
                          .Where(line => line.Length > 0)
                          .ToHashSet(StringComparer.Ordinal);

        var actual = EnumeratePlatformScopedActions();

        var missing = baseline.Except(actual).OrderBy(line => line, StringComparer.Ordinal).ToList();
        var unexpected = actual.Except(baseline).OrderBy(line => line, StringComparer.Ordinal).ToList();

        Assert.True(missing.Count == 0, $"以下平台级端点未登记 [PlatformScoped]（会被误判为应用操作）：{Environment.NewLine}{string.Join(Environment.NewLine, missing)}");
        Assert.True(unexpected.Count == 0, $"以下端点被登记为 [PlatformScoped] 但不在全局白名单（平台角色将获得应用操作）：{Environment.NewLine}{string.Join(Environment.NewLine, unexpected)}");
    }

    private static HashSet<string> EnumeratePlatformScopedActions()
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (var assemblyName in ControllerBaseAssemblies)
        {
            var assembly = Assembly.Load(assemblyName);
            foreach (var type in assembly.GetTypes().Where(item => item is { IsClass: true, IsAbstract: false } && typeof(IAdminApiController).IsAssignableFrom(item)))
            {
                var classScoped = type.IsDefined(typeof(PlatformScopedAttribute), true);
                foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy))
                {
                    if (method.DeclaringType == typeof(object) || method.IsSpecialName || method.IsDefined(typeof(NonActionAttribute), true))
                    {
                        continue;
                    }

                    if (method.IsDefined(typeof(AuthenticatedOnlyAttribute), true) || method.IsDefined(typeof(AllowAnonymousAttribute), true))
                    {
                        continue;
                    }

                    if (classScoped || method.IsDefined(typeof(PlatformScopedAttribute), true))
                    {
                        result.Add($"{type.FullName}|{method.Name}");
                    }
                }
            }
        }

        return result;
    }

    private static string FindApiRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            var candidate = Path.Combine(directory.FullName, "GameFrameX.Admin.Unified.slnx");
            if (File.Exists(candidate))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("未找到后端 API 根目录。");
    }
}
