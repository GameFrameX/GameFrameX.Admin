using System.Text;
using GameFrameX.Application.CommerceCenter.GameWebShopOrder;
using GameFrameX.Client.Api.GamePlayer;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Hub.Api.Controllers;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;

namespace GameFrameX.Core.Tests.Architecture;

/// <summary>使用三个宿主各自的 MVC 约定生成迁移清单，不启动业务后台任务。</summary>
public sealed class ThreeHostRouteInventoryTests
{
    private sealed record Endpoint(string Host, string Verb, string Current, string Target, string Handler, string Impact);

    [Fact]
    public async Task PublishedAndProposedRoutesAreUniquePerHostAndVerb()
    {
        var endpoints = new List<Endpoint>();
        await CollectAsync("Web.Api", endpoints, typeof(GameWebShopOrderController));
        await CollectAsync("Client.Api", endpoints, typeof(GamePlayerController));
        await CollectAsync("Hub.Api", endpoints, typeof(PackageBuildReportController));

        AssertUnique(endpoints, endpoint => endpoint.Current);
        AssertUnique(endpoints, endpoint => endpoint.Target);
        var client = ClientApiEndpointCoverageMatrix.ByKey.Values.Select(item => item.HttpMethod + " " + item.Route);
        Assert.Equal(client.Order(StringComparer.Ordinal), Routes("Client.Api"));
        Assert.Equal(new[] { "POST api/FeatureSwitchSync/Sync", "POST api/PackageBuildReport/Report" }, Routes("Hub.Api"));
        var baseline = File.ReadLines(Path.Combine(FindProjectDirectory(), "Architecture", "AdminEndpointGolden.baseline.txt"))
            .Select(line => line.Split('|')).Select(fields => fields[2] + " " + fields[1].TrimStart('/'));
        Assert.Equal(baseline.Order(StringComparer.Ordinal), Routes("Web.Api"));

        if (Environment.GetEnvironmentVariable("GAMEFRAMEX_WRITE_ROUTE_INVENTORY") == "1")
        {
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "three-host-route-inventory.md"), Render(endpoints));
        }

        string[] Routes(string host)
        {
            return endpoints.Where(item => item.Host == host)
                .Select(item => item.Verb + " " + item.Current).Order(StringComparer.Ordinal).ToArray();
        }
    }

    private static string FindProjectDirectory([global::System.Runtime.CompilerServices.CallerFilePath] string file = "")
    {
        return Directory.GetParent(file)!.Parent!.FullName;
    }

    private static async Task CollectAsync(string host, List<Endpoint> endpoints, Type anchor)
    {
        foreach (var route in await ControllerRegistrationTests.CollectProductionEndpointsAsync(anchor))
        {
            var action = route.Metadata.GetMetadata<ControllerActionDescriptor>();
            if (action == null)
                // 健康检查和 SignalR 由 ControllerRegistrationTests 单独核验。
            {
                continue;
            }

            Assert.False(action.ControllerTypeInfo.Name.EndsWith("ServiceController", StringComparison.OrdinalIgnoreCase),
                $"{host} 的公开控制器不应使用 ServiceController 后缀 {action.ControllerTypeInfo.FullName}");
            var current = route.RoutePattern.RawText!.TrimStart('/');
            var handler = action.ControllerTypeInfo.FullName + "." + action.MethodInfo.Name;
            foreach (var verb in route.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods)
            {
                var (target, impact) = Plan(host, current);
                endpoints.Add(new Endpoint(host, verb, current, target, handler, impact));
            }
        }
    }

    [Theory]
    [InlineData("Web.Api", "api/GameAppFeatureSwitch/Page", "api/GameFeatureSwitch/Page")]
    [InlineData("Web.Api", "api/GameAppRemoteConfigKey/Detail", "api/GameRemoteConfigKey/Detail")]
    [InlineData("Web.Api", "api/GameUser/Add", "api/GameAccount/Create")]
    [InlineData("Web.Api", "api/SystemCache/Value/{key}", "api/SystemCache/Value/{key}")]
    [InlineData("Client.Api", "api/GameUserMisc/RandomRobots", "api/GamePlayerRobot/Random")]
    [InlineData("Client.Api", "api/GameAdWebHook/AdMobNotify/{packageId:long}", "api/GameAdWebHook/AdMobNotify/{packageId:long}")]
    [InlineData("Hub.Api", "api/FeatureSwitchSync/Sync", "api/GameFeatureSwitch/Sync")]
    [InlineData("Hub.Api", "api/PackageBuildReport/Report", "api/GamePackageBuild/Report")]
    public void MigrationPreservesParametersAndFixedProtocols(string host, string route, string expected)
    {
        Assert.Equal(expected, Plan(host, route).Target);
    }

    private static void AssertUnique(IEnumerable<Endpoint> endpoints, Func<Endpoint, string> route)
    {
        var keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var endpoint in endpoints)
        {
            var key = $"{endpoint.Host} {endpoint.Verb} {route(endpoint)}";
            Assert.True(keys.TryAdd(key, endpoint.Handler), $"路由冲突 {key}，涉及 {keys[key]} 和 {endpoint.Handler}");
        }
    }

    private static (string Target, string Impact) Plan(string host, string route)
    {
        if (host == "Client.Api" && ClientApiEndpointCoverageMatrix.ByKey.Values.Any(item => item.Route == route && item.IsPublicCallback))
        {
            return (route, "渠道回调固定");
        }

        if (host == "Web.Api" && route is "swagger/checkUrl" or "swagger/submitUrl")
        {
            return (route, "Swagger 认证固定");
        }

        var segments = route.Split('/');
        Assert.True(segments.Length >= 3 && segments[0] == "api", route);

        static string Capitalize(string value)
        {
            return char.ToUpperInvariant(value[0]) + value[1..];
        }

        var module = Capitalize(segments[1]);
        var action = Capitalize(segments[2]);
        (segments[1], segments[2]) = (module, action) switch
        {
            ("GameUserMisc", "MarkLogout") => ("GamePlayerSession", "Logout"),
            ("GameUserMisc", "RandomRobots") => ("GamePlayerRobot", "Random"),
            ("GameUserRace", "Entry") => ("GamePlayerRace", "Enter"),
            ("GameUserRank", "JoinRank") => ("GamePlayerRank", "Join"),
            ("GameUserRank", "HeartBeat") => ("GamePlayerRank", "Heartbeat"),
            ("GameUserReward", "GetUserRewards") => ("GamePlayerReward", "List"),
            ("GameUserReward", "ReceiveRewards") => ("GamePlayerReward", "Claim"),
            ("GameRedeemCode", "Consume") => ("GamePlayerRedeemCode", "Redeem"),
            ("GameAccount", "ReActive") => (module, "Reactivate"),
            ("GameAccount", _) when action.EndsWith("GameUser", StringComparison.Ordinal) => (module, action[..^"GameUser".Length]),
            _ => (module switch
            {
                "GameUser" => "GameAccount",
                "GameUserSession" => "GamePlayerSession",
                "GameUserArchive" => "GamePlayerArchive",
                "GameUserRank" => "GamePlayerRank",
                "FeatureSwitchSync" or "GameAppFeatureSwitch" => "GameFeatureSwitch",
                "GameAppRemoteConfig" => "GameRemoteConfig",
                "GameAppRemoteConfigKey" => "GameRemoteConfigKey",
                "GameAppRemoteConfigMode" => "GameRemoteConfigMode",
                "GameAppAssetPackage" => "GameAssetPackage",
                "GameAppAssetPackageVersion" => "GameAssetPackageVersion",
                "GameAppAssetPackageVersionHistory" => "GameAssetPackageVersionHistory",
                "PackageBuildReport" => "GamePackageBuild",
                _ => module
            }, action == "Add" ? "Create" : action)
        };
        var target = string.Join('/', segments);
        var impact = host switch
        {
            _ when target == route => "保留",
            "Hub.Api" => "机器凭证范围、验签与调用方",
            "Web.Api" when target.Equals(route, StringComparison.OrdinalIgnoreCase) => "仅大小写，核对权限与生成客户端",
            "Web.Api" => "权限、菜单与生成客户端",
            _ => "客户端与签名原文"
        };
        return (target, impact);
    }

    private static string Render(List<Endpoint> endpoints)
    {
        var report = new StringBuilder("# 三宿主接口迁移清单\n\n");
        report.AppendLine("目标路径为迁移提案。仅列 MVC 业务端点，保留 HTTP 方法、路径参数和渠道回调。纯大小写变化在 ASP.NET Core 中通常仍可匹配，签名需要按实际请求原文核验。");
        report.AppendLine("\n| 宿主 | 总数 | 保留 | 仅大小写 | 路径调整 |\n|---|---:|---:|---:|---:|");
        foreach (var group in endpoints.GroupBy(item => item.Host))
        {
            var unchanged = group.Count(item => item.Current == item.Target);
            var renamed = group.Count(item => !item.Current.Equals(item.Target, StringComparison.OrdinalIgnoreCase));
            report.AppendLine($"| {group.Key} | {group.Count()} | {unchanged} | {group.Count() - unchanged - renamed} | {renamed} |");
        }

        report.AppendLine("\n## 迁移顺序与验收\n");
        report.AppendLine("1. 先核对账号、玩家及业务数据归属。路径改名不改变 UserId、PlayerId 或数据库映射。");
        report.AppendLine("2. 管理端按业务模块同步路由约定、授权键、菜单、OpenAPI、Vue 客户端和页面，验证权限边界和真实浏览器交互。");
        report.AppendLine("3. 客户端同步调用方与请求签名，验证会话隔离和旧路径退役。固定支付与广告回调不参与改名。");
        report.AppendLine("4. Hub 同步修改中间件路径分支、凭证范围和机器调用方，验证正确签名、错误凭证和越权请求。");
        report.AppendLine("5. 非大小写变更验收旧路径返回 404。检查当前与目标集合时按宿主、HTTP 方法和路径忽略大小写去重。");
        report.AppendLine("\n用独占 PostgreSQL 测试环境运行 ThreeHostRouteInventoryTests，设置 GAMEFRAMEX_WRITE_ROUTE_INVENTORY=1 可在测试输出目录生成 three-host-route-inventory.md。");
        foreach (var group in endpoints.GroupBy(item => item.Host))
        {
            report.AppendLine($"\n## {group.Key}\n\n| 方法 | 当前路径 | 目标路径 | 影响 | 当前处理方法 |\n|---|---|---|---|---|");
            foreach (var item in group.OrderBy(item => item.Current, StringComparer.Ordinal).ThenBy(item => item.Verb, StringComparer.Ordinal))
            {
                report.AppendLine($"| {item.Verb} | `/{item.Current}` | `/{item.Target}` | {item.Impact} | `{item.Handler}` |");
            }
        }

        return report.ToString();
    }
}