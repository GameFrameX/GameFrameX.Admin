using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Core.Const.MenuSeed;
using GameFrameX.Core.Service.Application;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;

namespace GameFrameX.Application.SeedData.System;

public partial class GlobalMenuSeedData
{
    /// <summary>应用管理、成员授权及审计页面的菜单种子。</summary>
    private static IEnumerable<GlobalMenuEntity> ApplicationContextMenus()
    {
        return new GlobalMenuEntity[]
        {
            new()
            {
                Id = StableSeedId.Menu("route:applicationManagement"),
                Key = "route:applicationManagement",
                Pid = StableSeedId.Menu("route:system"),
                Type = MenuTypeEnum.Menu,
                Name = "applicationManagement",
                Path = "/system/applications",
                Component = "/system/application/index",
                Title = "应用管理",
                TitleCode = "message.menu.applicationManagement",
                Icon = "fa-solid fa-layer-group",
                IsHide = false,
                IsKeepAlive = false,
                OrderNo = 120,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("route:applicationMembers"),
                Key = "route:applicationMembers",
                Pid = StableSeedId.Menu("route:system"),
                Type = MenuTypeEnum.Menu,
                Name = "applicationMembers",
                Path = "/system/applicationMembers",
                Component = "/system/application/member",
                Title = "应用成员",
                TitleCode = "message.menu.applicationMembers",
                Icon = "fa-solid fa-layer-group",
                IsHide = false,
                IsKeepAlive = false,
                OrderNo = 125,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("route:applicationAudit"),
                Key = "route:applicationAudit",
                Pid = StableSeedId.Menu("route:audit"),
                Type = MenuTypeEnum.Menu,
                Name = "applicationAudit",
                Path = "/audit/application",
                Component = "/audit/application/index",
                Title = "应用审计",
                TitleCode = "message.router.applicationAudit",
                Icon = "fa-solid fa-layer-group",
                IsHide = false,
                IsKeepAlive = false,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("route:globalAudit"),
                Key = "route:globalAudit",
                Pid = StableSeedId.Menu("route:audit"),
                Type = MenuTypeEnum.Menu,
                Name = "globalAudit",
                Path = "/audit/global",
                Component = "/audit/global/index",
                Title = "全局审计",
                TitleCode = "message.router.globalAudit",
                Icon = "fa-solid fa-layer-group",
                IsHide = false,
                IsKeepAlive = false,
                OrderNo = 110,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("application:add"),
                Key = "application:add",
                Pid = StableSeedId.Menu("route:applicationManagement"),
                Type = MenuTypeEnum.Button,
                Permission = MenuSeedRouteName.Of<ApplicationController>(nameof(ApplicationController.AddAsync)),
                Title = "创建应用",
                IsHide = false,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("application:updateLoginSettings"),
                Key = "application:updateLoginSettings",
                Pid = StableSeedId.Menu("route:applicationManagement"),
                Type = MenuTypeEnum.Button,
                Permission = MenuSeedRouteName.Of<ApplicationController>(nameof(ApplicationController.UpdateLoginSettingsAsync)),
                Title = "设置应用登录方式",
                IsHide = false,
                IsKeepAlive = true,
                OrderNo = 101,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("gamePlayerOrder:export"),
                Key = "gamePlayerOrder:export",
                Pid = StableSeedId.Menu("route:gamePlayerOrder"),
                Type = MenuTypeEnum.Button,
                Permission = MenuSeedRouteName.Of<GamePlayerOrderController>(nameof(GamePlayerOrderController.ExportAsync)),
                Title = "导出订单",
                IsHide = false,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("applicationMember:page"),
                Key = "applicationMember:page",
                Pid = StableSeedId.Menu("route:applicationMembers"),
                Type = MenuTypeEnum.Button,
                Permission = MenuSeedRouteName.Of<ApplicationMemberController>(nameof(ApplicationMemberController.PageAsync)),
                Title = "查询应用成员",
                TitleCode = "message.menu.scopedAction.applicationMember.page",
                IsHide = false,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("applicationMember:grantableRoles"),
                Key = "applicationMember:grantableRoles",
                Pid = StableSeedId.Menu("route:applicationMembers"),
                Type = MenuTypeEnum.Button,
                Permission = MenuSeedRouteName.Of<ApplicationMemberController>(nameof(ApplicationMemberController.GrantableRolesAsync)),
                Title = "查看可授予的应用角色",
                TitleCode = "message.menu.scopedAction.applicationMember.grantableRoles",
                IsHide = false,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("applicationMember:grant"),
                Key = "applicationMember:grant",
                Pid = StableSeedId.Menu("route:applicationMembers"),
                Type = MenuTypeEnum.Button,
                Permission = MenuSeedRouteName.Of<ApplicationMemberController>(nameof(ApplicationMemberController.GrantAsync)),
                Title = "授予应用成员角色",
                TitleCode = "message.menu.scopedAction.applicationMember.grant",
                IsHide = false,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("applicationMember:revoke"),
                Key = "applicationMember:revoke",
                Pid = StableSeedId.Menu("route:applicationMembers"),
                Type = MenuTypeEnum.Button,
                Permission = MenuSeedRouteName.Of<ApplicationMemberController>(nameof(ApplicationMemberController.RevokeAsync)),
                Title = "撤销应用成员角色",
                TitleCode = "message.menu.scopedAction.applicationMember.revoke",
                IsHide = false,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            }
        };
    }
}