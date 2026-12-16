using GameFrameX.Core.Service.Cache;
using GameFrameX.Core.Api;
using GameFrameX.Core.Const.MenuSeed;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;

namespace GameFrameX.Application.SeedData.System;

public partial class GlobalMenuSeedData
{
    /// <summary>独立入口使用显式动作目录，不经自动隐藏按钮继承业务读权；可见菜单由界面层另行组织。</summary>
    private static IEnumerable<GlobalMenuEntity> ScopedReadPermissionMenus()
    {
        yield return ScopedReadButton("globalLogOperation", "page", "查询操作日志");
        yield return ScopedReadButton("globalLogOperation", "clear", "清空操作日志");
        yield return ScopedReadButton("globalLogOperation", "export", "导出操作日志");

        yield return ScopedReadButton("globalLogException", "page", "查询异常日志");
        yield return ScopedReadButton("globalLogException", "clear", "清空异常日志");
        yield return ScopedReadButton("globalLogException", "export", "导出异常日志");

        yield return ScopedReadButton("globalLogVisit", "page", "查询访问日志");
        yield return ScopedReadButton("globalLogVisit", "clear", "清空访问日志");

        yield return ScopedReadButton("globalLogDiff", "page", "查询差异日志");
        yield return ScopedReadButton("globalLogDiff", "clear", "清空差异日志");

        yield return ScopedReadButton("systemCache", "keyList", "查看应用缓存键");
        yield return ScopedReadButton("systemCache", "keysByPrefixKey", "按前缀查询应用缓存键");
        yield return ScopedReadButton("systemCache", "value", "读取应用缓存值");
        yield return ScopedReadButton("systemCache", "delete", "删除应用缓存条目");
        yield return ScopedReadButton("systemCache", "deleteByPreKey", "按前缀删除应用缓存条目");

        yield return ScopedReadButton("globalCache", "keyList", "查看平台缓存键");
        yield return ScopedReadButton("globalCache", "keysByPrefixKey", "按前缀查询平台缓存键");
        yield return ScopedReadButton("globalCache", "value", "读取平台缓存值");
        yield return ScopedReadButton("globalCache", "delete", "删除平台缓存条目");
        yield return ScopedReadButton("globalCache", "deleteByPreKey", "按前缀删除平台缓存条目");

        yield return ScopedReadButton("file", "platformPage", "查询平台文件");
        yield return ScopedReadButton("file", "platformDownload", "下载平台文件");

        yield return ScopedReadButton("globalSystemJob", "page", "查询平台作业");
        yield return ScopedReadButton("globalSystemJob", "jobTriggerList", "查看平台作业触发器");
    }

    private static GlobalMenuEntity ScopedReadButton(string controller, string action, string title)
    {
        var key = $"{controller}:{action}";
        return new GlobalMenuEntity
        {
            Id = StableSeedId.Menu(key), Key = key, Pid = 0, Type = MenuTypeEnum.Button,
            Permission = key switch
            {
                "systemCache:keysByPrefixKey" => MenuSeedRouteName.Of<SystemCacheService>(nameof(SystemCacheService.GetKeysByPrefixKeyAsync)),
                "systemCache:value" => MenuSeedRouteName.Of<SystemCacheService>(nameof(SystemCacheService.GetValueAsync)),
                "globalCache:keysByPrefixKey" => MenuSeedRouteName.Of<GlobalCacheService>(nameof(GlobalCacheService.KeysByPrefixKeyAsync)),
                "globalCache:value" => MenuSeedRouteName.Of<GlobalCacheService>(nameof(GlobalCacheService.ValueAsync)),
                _ => key,
            },
            Title = title, TitleCode = $"message.menu.scopedAction.{controller}.{action}",
            IsHide = true, IsEnabled = true, IsDeleted = false,
            SuperAdminOnly = false, OrderNo = 100, CreatedTime = 1706499485,
        };
    }
}
