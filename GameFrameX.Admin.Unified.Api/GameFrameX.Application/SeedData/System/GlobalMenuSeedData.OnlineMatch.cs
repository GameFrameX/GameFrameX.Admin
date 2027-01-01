using GameFrameX.Core.Api;
using GameFrameX.Core.Const.MenuSeed;
using GameFrameX.Core.Enum;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Application.GmCenter.Match;
using GameFrameX.Core.Api;

namespace GameFrameX.Application.SeedData.System;

/// <summary>
/// Online 匹配观测域菜单种子（partial；由 <see cref="GlobalMenuSeedData.BuildData"/> 聚合；change /）。
/// <para>
/// 容器 route:onlineCenter 由 的 <see cref="GlobalMenuSeedData.OnlineMenus"/>（GlobalMenuSeedData.Online.cs）提供；
/// 本文件只落匹配观测三页（队列总览/失败原因/异常 Ticket）+ 三查询按钮，不动既有行（并行 change 泳道纪律）。
/// 区服运行状态只读观测菜单。
/// </para>
/// </summary>
public partial class GlobalMenuSeedData
{
    private static IEnumerable<GlobalMenuEntity> OnlineMatchMenus()
    {
        return new GlobalMenuEntity[]
        {
            new()
            {
                Id = StableSeedId.Menu("route:onlineMatchQueueOverview"),
                Key = "route:onlineMatchQueueOverview",
                Pid = StableSeedId.Menu("route:gmCenter"),
                Type = MenuTypeEnum.Menu,
                Name = "matchQueueOverview",
                Path = "/application/:applicationId/gmCenter/matchQueueOverview",
                Component = "/application/gmCenter/matchQueueOverview/index",
                Redirect = null,
                Permission = null,
                Title = "匹配队列总览",
                TitleCode = "message.menu.onlineMatchQueueOverview",
                Icon = "fa-solid fa-chart-line",
                OutLink = null,
                IsIframe = false,
                IsHide = false,
                IsKeepAlive = true,
                IsAffix = false,
                OrderNo = 600,
                IsEnabled = true,
                Remark = null,
                CreatedTime = 1789344000,
                UpdateTime = 1789344000,
                SuperAdminOnly = false,
                AllowAdminWhenSuperAdminOnly = false,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("route:onlineMatchFailureReason"),
                Key = "route:onlineMatchFailureReason",
                Pid = StableSeedId.Menu("route:gmCenter"),
                Type = MenuTypeEnum.Menu,
                Name = "matchFailureReason",
                Path = "/application/:applicationId/gmCenter/matchFailureReason",
                Component = "/application/gmCenter/matchFailureReason/index",
                Redirect = null,
                Permission = null,
                Title = "匹配失败原因",
                TitleCode = "message.menu.onlineMatchFailureReason",
                Icon = "fa-solid fa-triangle-exclamation",
                OutLink = null,
                IsIframe = false,
                IsHide = false,
                IsKeepAlive = true,
                IsAffix = false,
                OrderNo = 610,
                IsEnabled = true,
                Remark = null,
                CreatedTime = 1789344000,
                UpdateTime = 1789344000,
                SuperAdminOnly = false,
                AllowAdminWhenSuperAdminOnly = false,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("route:onlineMatchAbnormalTicket"),
                Key = "route:onlineMatchAbnormalTicket",
                Pid = StableSeedId.Menu("route:gmCenter"),
                Type = MenuTypeEnum.Menu,
                Name = "matchAbnormalTicket",
                Path = "/application/:applicationId/gmCenter/matchAbnormalTicket",
                Component = "/application/gmCenter/matchAbnormalTicket/index",
                Redirect = null,
                Permission = null,
                Title = "异常Ticket查询",
                TitleCode = "message.menu.onlineMatchAbnormalTicket",
                Icon = "fa-solid fa-ticket",
                OutLink = null,
                IsIframe = false,
                IsHide = false,
                IsKeepAlive = true,
                IsAffix = false,
                OrderNo = 620,
                IsEnabled = true,
                Remark = null,
                CreatedTime = 1789344000,
                UpdateTime = 1789344000,
                SuperAdminOnly = false,
                AllowAdminWhenSuperAdminOnly = false,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("onlineMatchQueueOverview:overview"),
                Key = "onlineMatchQueueOverview:overview",
                Pid = StableSeedId.Menu("route:onlineMatchQueueOverview"),
                Type = MenuTypeEnum.Button,
                Name = null,
                Path = null,
                Component = null,
                Redirect = null,
                Permission = MenuSeedRouteName.Of<OnlineMatchQueueQueryController>(nameof(OnlineMatchQueueQueryController.OverviewAsync)),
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
                CreatedTime = 1789344000,
                UpdateTime = 1789344000,
                SuperAdminOnly = false,
                AllowAdminWhenSuperAdminOnly = false,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("onlineMatchFailureReason:failurePage"),
                Key = "onlineMatchFailureReason:failurePage",
                Pid = StableSeedId.Menu("route:onlineMatchFailureReason"),
                Type = MenuTypeEnum.Button,
                Name = null,
                Path = null,
                Component = null,
                Redirect = null,
                Permission = MenuSeedRouteName.Of<OnlineMatchTicketQueryController>(nameof(OnlineMatchTicketQueryController.FailurePageAsync)),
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
                CreatedTime = 1789344000,
                UpdateTime = 1789344000,
                SuperAdminOnly = false,
                AllowAdminWhenSuperAdminOnly = false,
                IsDeleted = false
            },
            new()
            {
                Id = StableSeedId.Menu("onlineMatchAbnormalTicket:abnormalPage"),
                Key = "onlineMatchAbnormalTicket:abnormalPage",
                Pid = StableSeedId.Menu("route:onlineMatchAbnormalTicket"),
                Type = MenuTypeEnum.Button,
                Name = null,
                Path = null,
                Component = null,
                Redirect = null,
                Permission = MenuSeedRouteName.Of<OnlineMatchTicketQueryController>(nameof(OnlineMatchTicketQueryController.AbnormalPageAsync)),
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
                CreatedTime = 1789344000,
                UpdateTime = 1789344000,
                SuperAdminOnly = false,
                AllowAdminWhenSuperAdminOnly = false,
                IsDeleted = false
            }
        };
    }
}