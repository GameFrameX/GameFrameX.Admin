using GameFrameX.Core.Api;
using GameFrameX.Core.Const.MenuSeed;
using GameFrameX.Core.Enum;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Application.Platform.TimeJob.GameTimeJob;
using GameFrameX.Core.Api;

namespace GameFrameX.Application.SeedData.System;

/// <summary>
/// 任务与自动化 域菜单种子（partial；由 <see cref="GlobalMenuSeedData.BuildData"/> 聚合）。
/// </summary>
public partial class GlobalMenuSeedData
{
    private static IEnumerable<GlobalMenuEntity> AutomationMenus()
    {
        return new GlobalMenuEntity[]
        {
            new()
            {
                Id = StableSeedId.Menu("route:gameTimeJobEntity"),
                Key = "route:gameTimeJobEntity",
                Pid = StableSeedId.Menu("route:system"),
                Type = MenuTypeEnum.Menu,
                Name = "gameTimeJobEntity",
                Path = "/application/:applicationId/system/gameTimeJobEntity",
                Component = "/application/system/gameTimeJobEntity/index",
                Redirect = null,
                Permission = null,
                Title = "定时任务",
                TitleCode = "message.menu.gameTimeJobEntity",
                Icon = "fa-solid fa-stopwatch",
                OutLink = null,
                IsIframe = false,
                IsHide = false,
                IsKeepAlive = true,
                IsAffix = false,
                OrderNo = 7000,
                IsEnabled = true,
                Remark = null,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                AllowAdminWhenSuperAdminOnly = false,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("gameTimeJobEntity:page"),
                Key = "gameTimeJobEntity:page",
                Pid = StableSeedId.Menu("route:gameTimeJobEntity"),
                Type = MenuTypeEnum.Button,
                Name = null,
                Path = null,
                Component = null,
                Redirect = null,
                Permission = MenuSeedRouteName.Of<GameTimeJobController>(nameof(GameTimeJobController.PageAsync)),
                Title = "查询",
                TitleCode = null,
                Icon = null,
                OutLink = null,
                IsIframe = false,
                IsHide = false,
                IsKeepAlive = true,
                IsAffix = false,
                OrderNo = 100,
                IsEnabled = true,
                Remark = null,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                AllowAdminWhenSuperAdminOnly = false,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("gameTimeJobEntity:detail"),
                Key = "gameTimeJobEntity:detail",
                Pid = StableSeedId.Menu("route:gameTimeJobEntity"),
                Type = MenuTypeEnum.Button,
                Name = null,
                Path = null,
                Component = null,
                Redirect = null,
                Permission = MenuSeedRouteName.Of<GameTimeJobController>(nameof(GameTimeJobController.DetailAsync)),
                Title = "详情",
                TitleCode = null,
                Icon = null,
                OutLink = null,
                IsIframe = false,
                IsHide = false,
                IsKeepAlive = true,
                IsAffix = false,
                OrderNo = 110,
                IsEnabled = true,
                Remark = null,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                AllowAdminWhenSuperAdminOnly = false,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("gameTimeJobEntity:add"),
                Key = "gameTimeJobEntity:add",
                Pid = StableSeedId.Menu("route:gameTimeJobEntity"),
                Type = MenuTypeEnum.Button,
                Name = null,
                Path = null,
                Component = null,
                Redirect = null,
                Permission = MenuSeedRouteName.Of<GameTimeJobController>(nameof(GameTimeJobController.AddAsync)),
                Title = "增加",
                TitleCode = null,
                Icon = null,
                OutLink = null,
                IsIframe = false,
                IsHide = false,
                IsKeepAlive = true,
                IsAffix = false,
                OrderNo = 120,
                IsEnabled = true,
                Remark = null,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                AllowAdminWhenSuperAdminOnly = false,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("gameTimeJobEntity:update"),
                Key = "gameTimeJobEntity:update",
                Pid = StableSeedId.Menu("route:gameTimeJobEntity"),
                Type = MenuTypeEnum.Button,
                Name = null,
                Path = null,
                Component = null,
                Redirect = null,
                Permission = MenuSeedRouteName.Of<GameTimeJobController>(nameof(GameTimeJobController.UpdateAsync)),
                Title = "编辑",
                TitleCode = null,
                Icon = null,
                OutLink = null,
                IsIframe = false,
                IsHide = false,
                IsKeepAlive = true,
                IsAffix = false,
                OrderNo = 130,
                IsEnabled = true,
                Remark = null,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                AllowAdminWhenSuperAdminOnly = false,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("gameTimeJobEntity:delete"),
                Key = "gameTimeJobEntity:delete",
                Pid = StableSeedId.Menu("route:gameTimeJobEntity"),
                Type = MenuTypeEnum.Button,
                Name = null,
                Path = null,
                Component = null,
                Redirect = null,
                Permission = MenuSeedRouteName.Of<GameTimeJobController>(nameof(GameTimeJobController.DeleteAsync)),
                Title = "删除",
                TitleCode = null,
                Icon = null,
                OutLink = null,
                IsIframe = false,
                IsHide = false,
                IsKeepAlive = true,
                IsAffix = false,
                OrderNo = 140,
                IsEnabled = true,
                Remark = null,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                AllowAdminWhenSuperAdminOnly = false,
                IsDeleted = false
            }
        };
    }
}