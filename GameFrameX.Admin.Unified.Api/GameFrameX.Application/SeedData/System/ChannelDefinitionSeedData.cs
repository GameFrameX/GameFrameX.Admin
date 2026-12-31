using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Global;
using GameFrameX.Core.Enum;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Application.SeedData.System;

/// <summary>
/// 渠道定义表种子数据
/// </summary>
public class ChannelDefinitionSeedData : ISqlSugarEntitySeedData<GlobalChannelDefinitionEntity>
{
    /// <summary>
    /// 种子数据
    /// </summary>
    /// <returns></returns>
    public IEnumerable<GlobalChannelDefinitionEntity> HasData()
    {
        // 字段顺序约定：Code / Name / Description / Scope(1=System) / PlatformCode / ChannelType(1=Official,2=Store,3=Ad,4=Custom) / IsSystemLocked / CreatedTime / UpdateTime / CreatedId / CreatedName / IsDeleted / IsDefault / Id
        // 分组（每段之间空行）：缺省 / 官方 / 商店-iOS / 商店-Android 海外 / 商店-Android 国内厂商 / 商店-Android 国内第三方 / 商店-鸿蒙 / 商店-PC 桌面 / 商店-主机 / 商店-游戏聚合 / 商店-小游戏平台 / 广告-国内 / 广告-海外 / 广告-游戏广告网络
        var records = new List<GlobalChannelDefinitionEntity>
        {
            new()
            {
                Code = "default",
                Name = "default",
                Description = "默认缺省渠道",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Official,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = true,
                Id = 31850206682437
            },
            new()
            {
                Code = "official",
                Name = "官方主渠道",
                Description = "平台官方主渠道",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Official,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682500
            },
            new()
            {
                Code = "official-website",
                Name = "官方网站",
                Description = "官网下载入口",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Official,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682501
            },
            new()
            {
                Code = "official-launcher",
                Name = "官方启动器",
                Description = "桌面端启动器",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Windows",
                ChannelType = ChannelTypeEnum.Official,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682502
            },
            new()
            {
                Code = "official-pc-client",
                Name = "官方PC客户端",
                Description = "Windows 官方客户端分发",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Windows",
                ChannelType = ChannelTypeEnum.Official,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682503
            },
            new()
            {
                Code = "official-mac-client",
                Name = "官方Mac客户端",
                Description = "macOS 官方客户端分发",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "MacOS",
                ChannelType = ChannelTypeEnum.Official,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682504
            },
            new()
            {
                Code = "apple-app-store",
                Name = "Apple App Store",
                Description = "苹果应用商店",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "iOS",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682505
            },
            new()
            {
                Code = "google-play",
                Name = "Google Play",
                Description = "谷歌应用商店",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682506
            },
            new()
            {
                Code = "amazon-appstore",
                Name = "Amazon Appstore",
                Description = "亚马逊应用商店",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682507
            },
            new()
            {
                Code = "samsung-galaxy-store",
                Name = "Samsung Galaxy Store",
                Description = "三星应用商店",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682508
            },
            new()
            {
                Code = "huawei-appgallery",
                Name = "华为应用市场",
                Description = "华为安卓应用市场",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682509
            },
            new()
            {
                Code = "xiaomi-market",
                Name = "小米应用商店",
                Description = "小米应用商店",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682510
            },
            new()
            {
                Code = "oppo-market",
                Name = "OPPO 软件商店",
                Description = "OPPO 应用商店",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682511
            },
            new()
            {
                Code = "vivo-market",
                Name = "vivo 应用商店",
                Description = "vivo 应用商店",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682512
            },
            new()
            {
                Code = "honor-market",
                Name = "荣耀应用市场",
                Description = "荣耀应用市场",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682513
            },
            new()
            {
                Code = "meizu-market",
                Name = "魅族应用商店",
                Description = "魅族应用商店",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682514
            },
            new()
            {
                Code = "yyb",
                Name = "应用宝",
                Description = "腾讯应用宝",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682515
            },
            new()
            {
                Code = "360-market",
                Name = "360 手机助手",
                Description = "360 应用商店",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682516
            },
            new()
            {
                Code = "baidu-market",
                Name = "百度手机助手",
                Description = "百度应用商店",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682517
            },
            new()
            {
                Code = "coolapk",
                Name = "酷安",
                Description = "酷安应用市场",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682518
            },
            new()
            {
                Code = "wandoujia",
                Name = "豌豆荚",
                Description = "豌豆荚应用市场",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682519
            },
            new()
            {
                Code = "sogou-market",
                Name = "搜狗应用市场",
                Description = "搜狗应用市场",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682520
            },
            new()
            {
                Code = "huawei-appgallery-harmony",
                Name = "华为鸿蒙应用市场",
                Description = "HarmonyOS 应用市场",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "HarmonyOS",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682521
            },
            new()
            {
                Code = "microsoft-store",
                Name = "Microsoft Store",
                Description = "微软商店",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Windows",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682522
            },
            new()
            {
                Code = "steam",
                Name = "Steam",
                Description = "Steam 游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Windows",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682523
            },
            new()
            {
                Code = "epic-games-store",
                Name = "Epic Games Store",
                Description = "Epic 游戏商店",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Windows",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682524
            },
            new()
            {
                Code = "gog",
                Name = "GOG.com",
                Description = "GOG 游戏 DRM-Free 商店",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Windows",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682525
            },
            new()
            {
                Code = "mac-app-store",
                Name = "Mac App Store",
                Description = "macOS 应用商店",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "MacOS",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682526
            },
            new()
            {
                Code = "ea-app",
                Name = "EA App",
                Description = "EA 游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Windows",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682527
            },
            new()
            {
                Code = "ubisoft-connect",
                Name = "Ubisoft Connect",
                Description = "育碧游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Windows",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682528
            },
            new()
            {
                Code = "battle-net",
                Name = "Battle.net",
                Description = "暴雪战网",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Windows",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682529
            },
            new()
            {
                Code = "riot-client",
                Name = "Riot Client",
                Description = "拳头游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Windows",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682530
            },
            new()
            {
                Code = "itch-io",
                Name = "itch.io",
                Description = "独立游戏分发平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Windows",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682531
            },
            new()
            {
                Code = "playstation-store",
                Name = "PlayStation Store",
                Description = "索尼 PlayStation 商店",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "PlayStation",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682532
            },
            new()
            {
                Code = "xbox-store",
                Name = "Xbox Store",
                Description = "微软 Xbox 商店",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Xbox",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682533
            },
            new()
            {
                Code = "nintendo-eshop",
                Name = "Nintendo eShop",
                Description = "任天堂 eShop 商店",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "NintendoSwitch",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682534
            },
            new()
            {
                Code = "taptap",
                Name = "TapTap",
                Description = "TapTap 国内游戏社区",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682535
            },
            new()
            {
                Code = "taptap-international",
                Name = "TapTap International",
                Description = "TapTap 国际版",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682536
            },
            new()
            {
                Code = "bilibili-game",
                Name = "Bilibili 游戏中心",
                Description = "哔哩哔哩游戏分发",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682537
            },
            new()
            {
                Code = "37yun",
                Name = "37 手游",
                Description = "37 互娱手游平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682538
            },
            new()
            {
                Code = "4399-game",
                Name = "4399 游戏盒",
                Description = "4399 游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682539
            },
            new()
            {
                Code = "netease-game",
                Name = "网易游戏官网",
                Description = "网易游戏官网渠道",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682540
            },
            new()
            {
                Code = "wechat-minigame",
                Name = "微信小游戏",
                Description = "微信小游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "WeChatMiniGame",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682541
            },
            new()
            {
                Code = "qq-minigame",
                Name = "QQ 小游戏",
                Description = "腾讯 QQ 小游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682542
            },
            new()
            {
                Code = "alipay-minigame",
                Name = "支付宝小游戏",
                Description = "支付宝小游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "AlipayMiniGame",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682543
            },
            new()
            {
                Code = "douyin-minigame",
                Name = "抖音小游戏",
                Description = "抖音小游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "DouYinMiniGame",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682544
            },
            new()
            {
                Code = "kuaishou-minigame",
                Name = "快手小游戏",
                Description = "快手小游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "KuaiShouMiniGame",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682545
            },
            new()
            {
                Code = "baidu-minigame",
                Name = "百度小游戏",
                Description = "百度小游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "BaiduMiniGame",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682546
            },
            new()
            {
                Code = "bilibili-minigame",
                Name = "B站小游戏",
                Description = "哔哩哔哩小游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "BilibiliMiniGame",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682547
            },
            new()
            {
                Code = "taobao-minigame",
                Name = "淘宝小游戏",
                Description = "淘宝小游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "TaobaoMiniGame",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682548
            },
            new()
            {
                Code = "jd-minigame",
                Name = "京东小游戏",
                Description = "京东小游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "JingDongMiniGame",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682549
            },
            new()
            {
                Code = "meituan-minigame",
                Name = "美团小游戏",
                Description = "美团小游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "MeituanMiniGame",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682550
            },
            new()
            {
                Code = "huawei-minigame",
                Name = "华为快游戏",
                Description = "华为快游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "HuaweiMiniGame",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682551
            },
            new()
            {
                Code = "oppo-minigame",
                Name = "OPPO 小游戏",
                Description = "OPPO 小游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "OPPOMiniGame",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682552
            },
            new()
            {
                Code = "vivo-minigame",
                Name = "vivo 小游戏",
                Description = "vivo 小游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "VivoMiniGame",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682553
            },
            new()
            {
                Code = "xiaomi-minigame",
                Name = "小米快应用",
                Description = "小米快游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "XiaomiMiniGame",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682554
            },
            new()
            {
                Code = "taptap-minigame",
                Name = "TapTap 小游戏",
                Description = "TapTap 小游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "TapTapMiniGame",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682555
            },
            new()
            {
                Code = "facebook-instant",
                Name = "Facebook Instant Games",
                Description = "Meta 即时游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "FacebookMiniGame",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682556
            },
            new()
            {
                Code = "tiktok-minigame",
                Name = "TikTok Mini Games",
                Description = "TikTok 小游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "TikTokMiniGame",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682557
            },
            new()
            {
                Code = "youtube-playables",
                Name = "YouTube Playables",
                Description = "YouTube 即玩小游戏",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "YouTubeMiniGame",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682558
            },
            new()
            {
                Code = "crazygames",
                Name = "CrazyGames",
                Description = "CrazyGames 网页游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "WebGL",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682559
            },
            new()
            {
                Code = "poki",
                Name = "Poki",
                Description = "Poki 网页游戏平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "WebGL",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682560
            },
            new()
            {
                Code = "discord-activities",
                Name = "Discord Activities",
                Description = "Discord 活动小游戏",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "DiscordMiniGame",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682561
            },
            new()
            {
                Code = "google-play-instant",
                Name = "Google Play Instant",
                Description = "Google Play 即点即玩",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Store,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682562
            },
            new()
            {
                Code = "oceanengine",
                Name = "巨量引擎",
                Description = "字节巨量引擎广告（抖音/今日头条）",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682563
            },
            new()
            {
                Code = "tencent-ads",
                Name = "腾讯广告",
                Description = "腾讯广告（广点通）",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682564
            },
            new()
            {
                Code = "baidu-ads",
                Name = "百度营销",
                Description = "百度搜索/信息流广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682565
            },
            new()
            {
                Code = "kuaishou-ads",
                Name = "磁力引擎",
                Description = "快手磁力引擎广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682566
            },
            new()
            {
                Code = "uc-ads",
                Name = "UC 汇川",
                Description = "阿里 UC 汇川广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682567
            },
            new()
            {
                Code = "weibo-ads",
                Name = "微博粉丝通",
                Description = "微博粉丝通广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682568
            },
            new()
            {
                Code = "xiaohongshu-ads",
                Name = "小红书蒲公英",
                Description = "小红书蒲公英广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682569
            },
            new()
            {
                Code = "zhihu-ads",
                Name = "知乎广告",
                Description = "知乎广告平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682570
            },
            new()
            {
                Code = "bilibili-ads",
                Name = "Bilibili 起飞",
                Description = "哔哩哔哩起飞广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682571
            },
            new()
            {
                Code = "meta-ads",
                Name = "Meta Ads",
                Description = "Meta 广告（Facebook/Instagram）",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682572
            },
            new()
            {
                Code = "google-ads",
                Name = "Google Ads",
                Description = "Google 搜索/展示/UAC 广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682573
            },
            new()
            {
                Code = "tiktok-ads",
                Name = "TikTok Ads",
                Description = "TikTok 国际版广告平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682574
            },
            new()
            {
                Code = "apple-search-ads",
                Name = "Apple Search Ads",
                Description = "Apple App Store 搜索广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "iOS",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682575
            },
            new()
            {
                Code = "twitter-ads",
                Name = "X (Twitter) Ads",
                Description = "X/Twitter 广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682576
            },
            new()
            {
                Code = "discord-ads",
                Name = "Discord Ads",
                Description = "Discord 广告平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682577
            },
            new()
            {
                Code = "linkedin-ads",
                Name = "LinkedIn Ads",
                Description = "LinkedIn 职场广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682578
            },
            new()
            {
                Code = "pinterest-ads",
                Name = "Pinterest Ads",
                Description = "Pinterest 广告平台",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682579
            },
            new()
            {
                Code = "reddit-ads",
                Name = "Reddit Ads",
                Description = "Reddit 社区广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682580
            },
            new()
            {
                Code = "microsoft-ads",
                Name = "Microsoft Ads",
                Description = "微软 Bing/Windows 广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Windows",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682581
            },
            new()
            {
                Code = "admob",
                Name = "Google AdMob",
                Description = "Google 移动应用广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "Android",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682582
            },
            new()
            {
                Code = "unity-ads",
                Name = "Unity Ads",
                Description = "Unity 游戏内广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682583
            },
            new()
            {
                Code = "applovin",
                Name = "AppLovin",
                Description = "AppLovin 移动广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682584
            },
            new()
            {
                Code = "ironsource",
                Name = "ironSource",
                Description = "ironSource 移动广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682585
            },
            new()
            {
                Code = "chartboost",
                Name = "ChartBoost",
                Description = "ChartBoost 游戏内广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682586
            },
            new()
            {
                Code = "vungle",
                Name = "Vungle",
                Description = "Vungle 视频广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682587
            },
            new()
            {
                Code = "adcolony",
                Name = "AdColony",
                Description = "AdColony 视频广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682588
            },
            new()
            {
                Code = "mintegral",
                Name = "Mintegral",
                Description = "汇量科技 Mintegral 广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682589
            },
            new()
            {
                Code = "pangle",
                Name = "Pangle",
                Description = "字节海外 Pangle 广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682590
            },
            new()
            {
                Code = "meta-audience-network",
                Name = "Meta Audience Network",
                Description = "Meta Audience Network 广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682591
            },
            new()
            {
                Code = "appnext",
                Name = "AppNext",
                Description = "AppNext 推荐广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682592
            },
            new()
            {
                Code = "tapjoy",
                Name = "Tapjoy",
                Description = "Tapjoy 激励 Offerwall 广告",
                Scope = ChannelScopeEnum.System,

                PlatformCode = "all",
                ChannelType = ChannelTypeEnum.Ad,
                IsSystemLocked = true,
                CreatedTime = 1706584872,
                UpdateTime = 1706617241,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = false,
                Id = 31850206682593
            }
        };

        #region 处理 JsonIgnore 的Property

        #endregion

        // 后处理数据的特殊字段
        //for (int i = 0; i < records.Count; i++) { }

        return records;
    }
}