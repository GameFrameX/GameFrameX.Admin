using GameFrameX.Core.Const.MenuSeed;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;

namespace GameFrameX.Application.SeedData.System;

/// <summary>
/// 内容运营 / 奖励模板菜单种子。
/// </summary>
public partial class GlobalMenuSeedData
{
    private static IEnumerable<GlobalMenuEntity> ContentRewardTemplateMenus()
    {
        return new GlobalMenuEntity[]
        {
            new()
            {
                Id = StableSeedId.Menu("route:rewardTemplate"),
                Key = "route:rewardTemplate",
                Pid = StableSeedId.Menu("route:noticeCenter"),
                Type = MenuTypeEnum.Dir,
                Name = "rewardTemplate",
                Path = "/application/:applicationId/noticeCenter/reward",
                Title = "奖励模板",
                TitleCode = "message.menu.rewardTemplate",
                Icon = "fa-solid fa-gift",
                IsHide = false,
                OrderNo = 300,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                IsEnabled = true,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("route:gameRewardTemplateGroupEntity"),
                Key = "route:gameRewardTemplateGroupEntity",
                Pid = StableSeedId.Menu("route:rewardTemplate"),
                Type = MenuTypeEnum.Menu,
                Name = "gameRewardTemplateGroupEntity",
                Path = "/application/:applicationId/noticeCenter/reward/gameRewardTemplateGroupEntity",
                Component = "/application/noticeCenter/reward/gameRewardTemplateGroupEntity/index",
                Title = "奖励模板分组",
                TitleCode = "message.menu.gameRewardTemplateGroupEntity",
                Icon = "fa-solid fa-folder-open",
                IsHide = false,
                OrderNo = 100,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                IsEnabled = true,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("route:gameRewardTemplateEntity"),
                Key = "route:gameRewardTemplateEntity",
                Pid = StableSeedId.Menu("route:rewardTemplate"),
                Type = MenuTypeEnum.Menu,
                Name = "gameRewardTemplateEntity",
                Path = "/application/:applicationId/noticeCenter/reward/gameRewardTemplateEntity",
                Component = "/application/noticeCenter/reward/gameRewardTemplateEntity/index",
                Title = "奖励模板",
                TitleCode = "message.menu.gameRewardTemplateEntity",
                Icon = "fa-solid fa-gift",
                IsHide = false,
                OrderNo = 200,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                IsEnabled = true,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("gameRewardTemplateGroupEntity:page"),
                Key = "gameRewardTemplateGroupEntity:page",
                Pid = StableSeedId.Menu("route:gameRewardTemplateGroupEntity"),
                Type = MenuTypeEnum.Button,
                Permission = "gameRewardTemplateGroup:page",
                Title = "查询",
                IsHide = false,
                OrderNo = 100,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                IsEnabled = true,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("gameRewardTemplateGroupEntity:detail"),
                Key = "gameRewardTemplateGroupEntity:detail",
                Pid = StableSeedId.Menu("route:gameRewardTemplateGroupEntity"),
                Type = MenuTypeEnum.Button,
                Permission = "gameRewardTemplateGroup:detail",
                Title = "详情",
                IsHide = false,
                OrderNo = 110,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                IsEnabled = true,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("gameRewardTemplateGroupEntity:Select"),
                Key = "gameRewardTemplateGroupEntity:Select",
                Pid = StableSeedId.Menu("route:gameRewardTemplateGroupEntity"),
                Type = MenuTypeEnum.Button,
                Permission = "gameRewardTemplateGroup:Select",
                Title = "选择",
                IsHide = false,
                OrderNo = 115,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                IsEnabled = true,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("gameRewardTemplateGroupEntity:add"),
                Key = "gameRewardTemplateGroupEntity:add",
                Pid = StableSeedId.Menu("route:gameRewardTemplateGroupEntity"),
                Type = MenuTypeEnum.Button,
                Permission = "gameRewardTemplateGroup:add",
                Title = "新增",
                IsHide = false,
                OrderNo = 120,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                IsEnabled = true,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("gameRewardTemplateGroupEntity:update"),
                Key = "gameRewardTemplateGroupEntity:update",
                Pid = StableSeedId.Menu("route:gameRewardTemplateGroupEntity"),
                Type = MenuTypeEnum.Button,
                Permission = "gameRewardTemplateGroup:update",
                Title = "编辑",
                IsHide = false,
                OrderNo = 130,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                IsEnabled = true,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("gameRewardTemplateGroupEntity:delete"),
                Key = "gameRewardTemplateGroupEntity:delete",
                Pid = StableSeedId.Menu("route:gameRewardTemplateGroupEntity"),
                Type = MenuTypeEnum.Button,
                Permission = "gameRewardTemplateGroup:delete",
                Title = "删除",
                IsHide = false,
                OrderNo = 140,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                IsEnabled = true,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("gameRewardTemplateEntity:page"),
                Key = "gameRewardTemplateEntity:page",
                Pid = StableSeedId.Menu("route:gameRewardTemplateEntity"),
                Type = MenuTypeEnum.Button,
                Permission = "gameRewardTemplate:page",
                Title = "查询",
                IsHide = false,
                OrderNo = 100,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                IsEnabled = true,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("gameRewardTemplateEntity:detail"),
                Key = "gameRewardTemplateEntity:detail",
                Pid = StableSeedId.Menu("route:gameRewardTemplateEntity"),
                Type = MenuTypeEnum.Button,
                Permission = "gameRewardTemplate:detail",
                Title = "详情",
                IsHide = false,
                OrderNo = 110,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                IsEnabled = true,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("gameRewardTemplateEntity:Select"),
                Key = "gameRewardTemplateEntity:Select",
                Pid = StableSeedId.Menu("route:gameRewardTemplateEntity"),
                Type = MenuTypeEnum.Button,
                Permission = "gameRewardTemplate:Select",
                Title = "选择",
                IsHide = false,
                OrderNo = 115,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                IsEnabled = true,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("gameRewardTemplateEntity:CopySnapshot"),
                Key = "gameRewardTemplateEntity:CopySnapshot",
                Pid = StableSeedId.Menu("route:gameRewardTemplateEntity"),
                Type = MenuTypeEnum.Button,
                Permission = "gameRewardTemplate:CopySnapshot",
                Title = "复制快照",
                IsHide = false,
                OrderNo = 118,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                IsEnabled = true,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("gameRewardTemplateEntity:add"),
                Key = "gameRewardTemplateEntity:add",
                Pid = StableSeedId.Menu("route:gameRewardTemplateEntity"),
                Type = MenuTypeEnum.Button,
                Permission = "gameRewardTemplate:add",
                Title = "新增",
                IsHide = false,
                OrderNo = 120,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                IsEnabled = true,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("gameRewardTemplateEntity:update"),
                Key = "gameRewardTemplateEntity:update",
                Pid = StableSeedId.Menu("route:gameRewardTemplateEntity"),
                Type = MenuTypeEnum.Button,
                Permission = "gameRewardTemplate:update",
                Title = "编辑",
                IsHide = false,
                OrderNo = 130,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                IsEnabled = true,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("gameRewardTemplateEntity:delete"),
                Key = "gameRewardTemplateEntity:delete",
                Pid = StableSeedId.Menu("route:gameRewardTemplateEntity"),
                Type = MenuTypeEnum.Button,
                Permission = "gameRewardTemplate:delete",
                Title = "删除",
                IsHide = false,
                OrderNo = 140,
                CreatedTime = 1774228858,
                UpdateTime = 1774228858,
                SuperAdminOnly = false,
                IsEnabled = true,
                IsDeleted = false
            }
        };
    }
}