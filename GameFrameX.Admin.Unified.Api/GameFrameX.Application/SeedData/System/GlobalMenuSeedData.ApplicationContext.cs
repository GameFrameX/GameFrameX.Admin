using GameFrameX.Application.CommerceCenter.GameOrder;
using GameFrameX.Core.Const.MenuSeed;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;

namespace GameFrameX.Application.SeedData.System;

public partial class GlobalMenuSeedData
{
    /// <summary>应用与全局导航分开组织；菜单本身不产生应用成员关系或动作授权。</summary>
    private static void ApplyApplicationContextMenus(List<GlobalMenuEntity> menus)
    {
        menus.Add(ContextPage("applicationManagement", "system", "/system/applications", "/system/application/index", "应用管理", "message.menu.applicationManagement", 120));
        menus.Add(ContextPage("applicationMembers", "system", "/system/applicationMembers", "/system/application/member", "应用成员", "message.menu.applicationMembers", 125));
        menus.Add(ContextPage("applicationAudit", "audit", "/audit/application", "/audit/application/index", "应用审计", "message.router.applicationAudit", 100));
        menus.Add(ContextPage("globalAudit", "audit", "/audit/global", "/audit/global/index", "全局审计", "message.router.globalAudit", 110));
        menus.Add(ContextButton("application:add", "applicationManagement", "创建应用"));
        menus.Add(ContextButton("gameOrderEntity:export", "gameOrderEntity", "导出订单", MenuSeedRouteName.Of<GameOrderService>(nameof(GameOrderService.ExportAsync))));
        menus.Add(ContextButton("applicationMember:page", "applicationMembers", "查询应用成员", titleCode: "message.menu.scopedAction.applicationMember.page"));
        menus.Add(ContextButton("applicationMember:grantableRoles", "applicationMembers", "查看可授予的应用角色", titleCode: "message.menu.scopedAction.applicationMember.grantableRoles"));
        menus.Add(ContextButton("applicationMember:grant", "applicationMembers", "授予应用成员角色", titleCode: "message.menu.scopedAction.applicationMember.grant"));
        menus.Add(ContextButton("applicationMember:revoke", "applicationMembers", "撤销应用成员角色", titleCode: "message.menu.scopedAction.applicationMember.revoke"));

        foreach (var menu in menus)
        {
            if (menu.Key is "route:systemVisLog" or "route:systemOpLog" or "route:systemExLog" or "route:systemDiffLog")
            {
                // 保留旧路由身份用于历史链接鉴权，隐藏旧侧栏入口；旧地址永远只属于应用审计。
                menu.IsHide = true;
                menu.Pid = StableSeedId.Menu("route:applicationAudit");
            }
            if (menu.Type != MenuTypeEnum.Button || menu.Key == null) continue;
            if (menu.Key.StartsWith("systemLogOp:", StringComparison.Ordinal)
                || menu.Key.StartsWith("systemLogVis:", StringComparison.Ordinal)
                || menu.Key.StartsWith("systemLogEx:", StringComparison.Ordinal)
                || menu.Key.StartsWith("systemLogDiff:", StringComparison.Ordinal))
                menu.Pid = StableSeedId.Menu("route:applicationAudit");
            if (menu.Key.StartsWith("globalLog", StringComparison.Ordinal))
            {
                menu.Pid = StableSeedId.Menu("route:globalAudit");
                menu.IsHide = false;
            }
        }
    }

    private static GlobalMenuEntity ContextPage(string name, string parent, string path, string component, string title, string titleCode, int order)
    {
        return new GlobalMenuEntity
        {
            Id = StableSeedId.Menu("route:" + name), Key = "route:" + name,
            Pid = StableSeedId.Menu("route:" + parent), Type = MenuTypeEnum.Menu,
            Name = name, Path = path, Component = component, Title = title, TitleCode = titleCode,
            Icon = "fa-solid fa-layer-group", IsKeepAlive = false, OrderNo = order,
            IsEnabled = true, IsDeleted = false, CreatedTime = 1706499485,
        };
    }

    private static GlobalMenuEntity ContextButton(string key, string parent, string title, string? permission = null, string? titleCode = null)
    {
        return new GlobalMenuEntity
        {
            Id = StableSeedId.Menu(key), Key = key, Pid = StableSeedId.Menu("route:" + parent),
            Type = MenuTypeEnum.Button, Permission = permission ?? key, Title = title, TitleCode = titleCode, OrderNo = 100,
            IsEnabled = true, IsDeleted = false, CreatedTime = 1706499485,
        };
    }
}
