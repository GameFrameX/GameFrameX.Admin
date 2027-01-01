using Microsoft.AspNetCore.Authorization;
using GameFrameX.Core.Authorization;

namespace GameFrameX.Core.Tests.Architecture;

/// <summary>
/// 平台级操作端点契约守护：登记为平台级（[PlatformScoped]）的 Admin 端点必须与全局白名单基线逐条一致。
/// <para>未登记的非公开、非仅需登录端点一律按目标应用的成员授权判定，因此多标会把应用操作放进平台角色，少标会把平台操作挡在应用授权之外。</para>
/// </summary>
public sealed class PlatformScopedEndpointContractTests
{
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
        return AdminEndpointGoldenSnapshotTests.Actions.Value
            .Where(action => action.EndpointMetadata.OfType<PlatformScopedAttribute>().Any()
                             && !action.EndpointMetadata.OfType<AuthenticatedOnlyAttribute>().Any()
                             && !action.EndpointMetadata.OfType<AllowAnonymousAttribute>().Any())
            .Select(action => $"{action.ControllerTypeInfo.FullName}|{action.MethodInfo.Name}")
            .ToHashSet(StringComparer.Ordinal);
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