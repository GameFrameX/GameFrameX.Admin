using System.Reflection;
using GameFrameX.Application.PlayerCenter.GamePenalty;
using GameFrameX.Application.SeedData.System;
using GameFrameX.Core.Api;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.Enum;
using Microsoft.AspNetCore.Mvc.Routing;

namespace GameFrameX.Core.Tests.System;

/// <summary>
/// 种子按钮 Permission 与活端点目录对账守护。
/// <para>
/// Permission 现由 <see cref="MenuSeedRouteName.Of{TController}(string)"/> 按路由命名规则唯一事实源推导，
/// 本测试从 MVC 读取全量活端点路由（与 ApiEndpointCatalogSync 同口径），对 BuildData() 全部按钮 Permission
/// 逐条对账：未命中即种子/端点漂移，红灯并给出可定位清单—— 式服务改名、端点下线、
/// 动作模板改动都逃不过本测试。
/// </para>
/// </summary>
[Collection("MenuSeedCatalog")]
public class MenuSeedPermissionRouteReconciliationTests
{
    /// <summary>
    /// 豁免清单：端点已下线或动作语义被替代的历史按钮，保留字面量（前端 v-auth 仍按 Key 消费）。
    /// 新增条目必须附原因；端点恢复后条目会因「死条目」断言被清出。
    /// </summary>
    private static readonly string[] LegacyOrphanAllowlist =
    {
        "gamePaymentConfig:copyNotifyUrl" // 端点下线，前端改从详情复制
    };

    [Fact]
    public void EverySeedPermissionResolvesToLiveEndpointOrAllowlisted()
    {
        var liveRoutes = BuildLiveRoutes();

        var permissions = GlobalMenuSeedData.BuildData()
            .Where(u => u.Type == MenuTypeEnum.Button && !string.IsNullOrWhiteSpace(u.Permission))
            .Select(u => u.Permission!)
            .Distinct()
            .ToList();

        var missing = permissions
            .Where(p => !LegacyOrphanAllowlist.Contains(p))
            .Where(p => !liveRoutes.Contains(ApiEndpointIdentity.RouteNameToRoutePath(p).ToLowerInvariant()))
            .ToList();

        Assert.True(missing.Count == 0,
            $"种子 Permission 漂移 {missing.Count} 条（无对应活端点且不在豁免清单）——服务改名请改用 MenuSeedRouteName.Of&lt;T&gt; 拼接，端点下线请清理按钮或登记豁免：\n{string.Join("\n", missing)}");
    }

    [Fact]
    public void LegacyOrphanAllowlistHasNoDeadEntries()
    {
        var permissions = GlobalMenuSeedData.BuildData()
            .Where(u => !string.IsNullOrWhiteSpace(u.Permission))
            .Select(u => u.Permission!)
            .ToHashSet();

        var dead = LegacyOrphanAllowlist.Where(a => !permissions.Contains(a)).ToList();
        Assert.True(dead.Count == 0,
            $"豁免清单存在死条目（种子已不再使用，请移除）：{string.Join(", ", dead)}");
    }

    /// <summary>
    /// 契约样例：Of&lt;T&gt; 输出与手写规范形态逐字符一致（含 CRUD 模板路由与参数化路由两类代表）。
    /// </summary>
    [Fact]
    public void MenuSeedRouteNameOfProducesCanonicalRouteNames()
    {
        Assert.Equal("gamePenalty:detail", MenuSeedRouteName.Of<GamePenaltyController>(nameof(GamePenaltyController.DetailAsync)));
        Assert.Equal("user:ownRoleList:{userId}", MenuSeedRouteName.Of<UserController>(nameof(UserController.OwnRoleListAsync)));
    }

    [Theory]
    [InlineData("application:add")]
    [InlineData("gameLoginConfiguration:updatePolicy")]
    [InlineData("applicationMember:page")]
    [InlineData("applicationMember:grantableRoles")]
    [InlineData("applicationMember:grant")]
    [InlineData("applicationMember:revoke")]
    public void ApplicationButtonPermissionMatchesStableKey(string key)
    {
        var button = Assert.Single(GlobalMenuSeedData.BuildData(), menu => menu.Type == MenuTypeEnum.Button && menu.Key == key);
        Assert.Equal(key, button.Permission);
    }

    private static HashSet<string> BuildLiveRoutes()
    {
        return Architecture.AdminEndpointGoldenSnapshotTests.Actions.Value
            .Select(action => action.AttributeRouteInfo!.Template!.ToLowerInvariant())
            .ToHashSet(StringComparer.Ordinal);
    }
}
