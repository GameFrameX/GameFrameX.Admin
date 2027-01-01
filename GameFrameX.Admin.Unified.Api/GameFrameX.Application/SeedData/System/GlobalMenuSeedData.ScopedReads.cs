using GameFrameX.Core.Service.Cache;
using GameFrameX.Core.Api;
using GameFrameX.Core.Const.MenuSeed;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;

namespace GameFrameX.Application.SeedData.System;

public partial class GlobalMenuSeedData
{
    /// <summary>全局审计、缓存、平台文件及平台作业的按钮种子。</summary>
    private static IEnumerable<GlobalMenuEntity> ScopedReadPermissionMenus()
    {
        return new GlobalMenuEntity[]
        {
            new()
            {
                Id = StableSeedId.Menu("globalLogOperation:page"),
                Key = "globalLogOperation:page",
                Pid = StableSeedId.Menu("route:globalAudit"),
                Type = MenuTypeEnum.Button,
                Permission = "globalLogOperation:page",
                Title = "查询操作日志",
                TitleCode = "message.menu.scopedAction.globalLogOperation.page",
                IsHide = false,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("globalLogOperation:clear"),
                Key = "globalLogOperation:clear",
                Pid = StableSeedId.Menu("route:globalAudit"),
                Type = MenuTypeEnum.Button,
                Permission = "globalLogOperation:clear",
                Title = "清空操作日志",
                TitleCode = "message.menu.scopedAction.globalLogOperation.clear",
                IsHide = false,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("globalLogOperation:export"),
                Key = "globalLogOperation:export",
                Pid = StableSeedId.Menu("route:globalAudit"),
                Type = MenuTypeEnum.Button,
                Permission = "globalLogOperation:export",
                Title = "导出操作日志",
                TitleCode = "message.menu.scopedAction.globalLogOperation.export",
                IsHide = false,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("globalLogException:page"),
                Key = "globalLogException:page",
                Pid = StableSeedId.Menu("route:globalAudit"),
                Type = MenuTypeEnum.Button,
                Permission = "globalLogException:page",
                Title = "查询异常日志",
                TitleCode = "message.menu.scopedAction.globalLogException.page",
                IsHide = false,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("globalLogException:clear"),
                Key = "globalLogException:clear",
                Pid = StableSeedId.Menu("route:globalAudit"),
                Type = MenuTypeEnum.Button,
                Permission = "globalLogException:clear",
                Title = "清空异常日志",
                TitleCode = "message.menu.scopedAction.globalLogException.clear",
                IsHide = false,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("globalLogException:export"),
                Key = "globalLogException:export",
                Pid = StableSeedId.Menu("route:globalAudit"),
                Type = MenuTypeEnum.Button,
                Permission = "globalLogException:export",
                Title = "导出异常日志",
                TitleCode = "message.menu.scopedAction.globalLogException.export",
                IsHide = false,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("globalLogVisit:page"),
                Key = "globalLogVisit:page",
                Pid = StableSeedId.Menu("route:globalAudit"),
                Type = MenuTypeEnum.Button,
                Permission = "globalLogVisit:page",
                Title = "查询访问日志",
                TitleCode = "message.menu.scopedAction.globalLogVisit.page",
                IsHide = false,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("globalLogVisit:clear"),
                Key = "globalLogVisit:clear",
                Pid = StableSeedId.Menu("route:globalAudit"),
                Type = MenuTypeEnum.Button,
                Permission = "globalLogVisit:clear",
                Title = "清空访问日志",
                TitleCode = "message.menu.scopedAction.globalLogVisit.clear",
                IsHide = false,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("globalLogDiff:page"),
                Key = "globalLogDiff:page",
                Pid = StableSeedId.Menu("route:globalAudit"),
                Type = MenuTypeEnum.Button,
                Permission = "globalLogDiff:page",
                Title = "查询差异日志",
                TitleCode = "message.menu.scopedAction.globalLogDiff.page",
                IsHide = false,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("globalLogDiff:clear"),
                Key = "globalLogDiff:clear",
                Pid = StableSeedId.Menu("route:globalAudit"),
                Type = MenuTypeEnum.Button,
                Permission = "globalLogDiff:clear",
                Title = "清空差异日志",
                TitleCode = "message.menu.scopedAction.globalLogDiff.clear",
                IsHide = false,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("systemCache:keyList"),
                Key = "systemCache:keyList",
                Pid = 0,
                Type = MenuTypeEnum.Button,
                Permission = "systemCache:keyList",
                Title = "查看应用缓存键",
                TitleCode = "message.menu.scopedAction.systemCache.keyList",
                IsHide = true,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("systemCache:keysByPrefixKey"),
                Key = "systemCache:keysByPrefixKey",
                Pid = 0,
                Type = MenuTypeEnum.Button,
                Permission = MenuSeedRouteName.Of<SystemCacheController>(nameof(SystemCacheController.GetKeysByPrefixKeyAsync)),
                Title = "按前缀查询应用缓存键",
                TitleCode = "message.menu.scopedAction.systemCache.keysByPrefixKey",
                IsHide = true,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("systemCache:value"),
                Key = "systemCache:value",
                Pid = 0,
                Type = MenuTypeEnum.Button,
                Permission = MenuSeedRouteName.Of<SystemCacheController>(nameof(SystemCacheController.GetValueAsync)),
                Title = "读取应用缓存值",
                TitleCode = "message.menu.scopedAction.systemCache.value",
                IsHide = true,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("systemCache:delete"),
                Key = "systemCache:delete",
                Pid = 0,
                Type = MenuTypeEnum.Button,
                Permission = "systemCache:delete",
                Title = "删除应用缓存条目",
                TitleCode = "message.menu.scopedAction.systemCache.delete",
                IsHide = true,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("systemCache:deleteByPreKey"),
                Key = "systemCache:deleteByPreKey",
                Pid = 0,
                Type = MenuTypeEnum.Button,
                Permission = "systemCache:deleteByPreKey",
                Title = "按前缀删除应用缓存条目",
                TitleCode = "message.menu.scopedAction.systemCache.deleteByPreKey",
                IsHide = true,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("globalCache:keyList"),
                Key = "globalCache:keyList",
                Pid = 0,
                Type = MenuTypeEnum.Button,
                Permission = "globalCache:keyList",
                Title = "查看平台缓存键",
                TitleCode = "message.menu.scopedAction.globalCache.keyList",
                IsHide = true,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("globalCache:keysByPrefixKey"),
                Key = "globalCache:keysByPrefixKey",
                Pid = 0,
                Type = MenuTypeEnum.Button,
                Permission = MenuSeedRouteName.Of<GlobalCacheController>(nameof(GlobalCacheController.KeysByPrefixKeyAsync)),
                Title = "按前缀查询平台缓存键",
                TitleCode = "message.menu.scopedAction.globalCache.keysByPrefixKey",
                IsHide = true,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("globalCache:value"),
                Key = "globalCache:value",
                Pid = 0,
                Type = MenuTypeEnum.Button,
                Permission = MenuSeedRouteName.Of<GlobalCacheController>(nameof(GlobalCacheController.ValueAsync)),
                Title = "读取平台缓存值",
                TitleCode = "message.menu.scopedAction.globalCache.value",
                IsHide = true,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("globalCache:delete"),
                Key = "globalCache:delete",
                Pid = 0,
                Type = MenuTypeEnum.Button,
                Permission = "globalCache:delete",
                Title = "删除平台缓存条目",
                TitleCode = "message.menu.scopedAction.globalCache.delete",
                IsHide = true,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("globalCache:deleteByPreKey"),
                Key = "globalCache:deleteByPreKey",
                Pid = 0,
                Type = MenuTypeEnum.Button,
                Permission = "globalCache:deleteByPreKey",
                Title = "按前缀删除平台缓存条目",
                TitleCode = "message.menu.scopedAction.globalCache.deleteByPreKey",
                IsHide = true,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("file:platformPage"),
                Key = "file:platformPage",
                Pid = 0,
                Type = MenuTypeEnum.Button,
                Permission = "file:platformPage",
                Title = "查询平台文件",
                TitleCode = "message.menu.scopedAction.file.platformPage",
                IsHide = true,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("file:platformDownload"),
                Key = "file:platformDownload",
                Pid = 0,
                Type = MenuTypeEnum.Button,
                Permission = "file:platformDownload",
                Title = "下载平台文件",
                TitleCode = "message.menu.scopedAction.file.platformDownload",
                IsHide = true,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("globalSystemJob:page"),
                Key = "globalSystemJob:page",
                Pid = 0,
                Type = MenuTypeEnum.Button,
                Permission = "globalSystemJob:page",
                Title = "查询平台作业",
                TitleCode = "message.menu.scopedAction.globalSystemJob.page",
                IsHide = true,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            },
            new()
            {
                Id = StableSeedId.Menu("globalSystemJob:jobTriggerList"),
                Key = "globalSystemJob:jobTriggerList",
                Pid = 0,
                Type = MenuTypeEnum.Button,
                Permission = "globalSystemJob:jobTriggerList",
                Title = "查看平台作业触发器",
                TitleCode = "message.menu.scopedAction.globalSystemJob.jobTriggerList",
                IsHide = true,
                IsKeepAlive = true,
                OrderNo = 100,
                IsEnabled = true,
                IsDeleted = false,
                CreatedTime = 1706499485
            }
        };
    }
}