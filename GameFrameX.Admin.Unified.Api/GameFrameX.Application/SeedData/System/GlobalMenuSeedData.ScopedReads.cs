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
        foreach (var controller in new[] { "globalLogOperation", "globalLogException", "globalLogVisit", "globalLogDiff" })
        {
            foreach (var action in new[] { "page", "clear", "export" })
            {
                if (action == "export" && controller is "globalLogVisit" or "globalLogDiff") continue;
                yield return ScopedReadButton(controller, action);
            }
        }
        foreach (var action in new[] { "keyList", "keysByPrefixKey", "value", "delete", "deleteByPreKey" })
            yield return ScopedReadButton("systemCache", action);
        foreach (var action in new[] { "keyList", "keysByPrefixKey", "value", "delete", "deleteByPreKey" })
            yield return ScopedReadButton("globalCache", action);
        foreach (var action in new[] { "platformPage", "platformDownload" })
            yield return ScopedReadButton("file", action);
        foreach (var action in new[] { "page", "jobTriggerList" })
            yield return ScopedReadButton("globalSystemJob", action);
    }

    private static GlobalMenuEntity ScopedReadButton(string controller, string action)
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
            }, Title = key, IsHide = true, IsEnabled = true, IsDeleted = false,
            SuperAdminOnly = false, OrderNo = 100, CreatedTime = 1706499485,
        };
    }
}
