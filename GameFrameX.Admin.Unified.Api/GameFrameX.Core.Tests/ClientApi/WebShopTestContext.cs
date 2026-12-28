using GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;
using GameFrameX.Client.Api.GameWebShop;
using GameFrameX.Client.Api.GameWebShop.Dto;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Json;
using GameFrameX.Entity.System;
using System.Globalization;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 网页商城测试上下文：与生产同构的控制器（回调内联投递共用账本、投递器与假游戏服）、Buy 同口径的预创建订单、
/// 按易支付 MD5 口径签名的回调请求。供 <see cref="ClientApiWebShopEndpointTests"/> 与 <see cref="WebShopFulfillmentTests"/> 共用。
/// </summary>
internal static class WebShopTestContext
{
    public const string SignKey = "sign-secret";

    /// <summary>建表并植入区服、角色、商品（道具 ConfigId 90011）、商城商品与分包支付配置。</summary>
    public static void SeedShop(this ClientApiTestDb db)
    {
        db.SeedAreaClassify(10);
        db.SeedArea(2001, 10);
        db.SeedRole(3001, 1001, 2001);
        db.SeedGoods(11, configId: 90011);
        db.SeedWebShop(5001, "6.50", ItemJson());
        db.SeedSystemConfig("web_shop_params:" + CommerceTestContext.PackageId, ConfigJson());
        db.InitBusinessTables(
            typeof(GameWebShopEntity),
            typeof(GameRoleEntity),
            typeof(GameAreaEntity),
            typeof(GameOrderEntity),
            typeof(GameGoodsEntity),
            typeof(SystemConfigEntity),
            typeof(GameOrderFulfillmentEntity),
            typeof(GameOrderChannelTransactionEntity));
    }

    /// <summary>与 Client.Api 注册同构的投递器：回调内联投递与后台领取共用同一时钟与假游戏服。</summary>
    public static FulfillmentDispatcher CreateDispatcher(ClientApiTestDb db, HttpMessageHandler handler, TimeProvider clock, FulfillmentIntentService intents, FulfillmentOptions? options = null)
    {
        return new FulfillmentDispatcher(db.MainDb, new FulfillmentClient(new ClientApiTestHttpClientFactory(handler)), options ?? new FulfillmentOptions(), clock, intents);
    }

    /// <summary>生产同构的控制器，并挂上默认分包上下文。</summary>
    public static GameWebShopController CreateController(ClientApiTestDb db, HttpMessageHandler handler, TimeProvider clock, FulfillmentIntentService intents, FulfillmentDispatcher dispatcher)
    {
        var controller = new GameWebShopController(
            new HttpClient(handler, false),
            db.Repository<GameWebShopEntity>(),
            db.Repository<GameRoleEntity>(),
            db.Repository<GameAreaEntity>(),
            db.Repository<GameOrderEntity>(),
            db.Repository<SystemConfigEntity>(),
            intents,
            dispatcher);
        CommerceTestContext.Attach(controller, db);
        return controller;
    }

    /// <summary>Buy 同口径的预创建订单：Content 是奖励快照，道具 Id 为游戏侧 ConfigId。</summary>
    public static async Task<GameOrderEntity> SeedUnpaidOrderAsync(ClientApiTestDb db, OrderStatusEnum status = OrderStatusEnum.Unpaid, string orderId = "800000000000001",
        string playerId = "3001", long areaId = 2001, string accountId = "1001", bool isSandbox = false)
    {
        var order = new GameOrderEntity
        {
            ApplicationId = db.TestApplication.Id,
            SourcePackageId = CommerceTestContext.PackageId,
            EffectivePackageId = CommerceTestContext.PackageId,
            OrderId = orderId,
            PlayerId = playerId,
            AreaId = areaId,
            Sku = 5001,
            AccountId = accountId,
            Amount = 650,
            IsSandbox = isSandbox ? true : null,
            Status = status,
            Content = JsonHelper.Serialize(new PlayerCreateOrderResponse
            {
                RoleId = 3001,
                Sku = 5001,
                Amount = 650,
                IsNeedPay = true,
                RewardsItem = new List<PropertyItemResponse> { new() { Id = 90011, ItemId = 11, Count = 2, }, },
            }),
            Channel = "聚支付平台",
            PayChannel = "网页支付",
            Platform = "web",
            AdventureSuffix = string.Empty,
        };
        await db.MainDb.Insertable(order).ExecuteCommandAsync();
        return order;
    }

    /// <summary>按易支付 MD5 口径构造带正确签名的回调请求；overrideSign 用于伪造签名场景。</summary>
    public static GameWebShopEntityBuyNotifyRequest SignedNotify(string outTradeNo, decimal money = 6.50m, string? overrideSign = null, string tradeStatus = "TRADE_SUCCESS")
    {
        var request = new GameWebShopEntityBuyNotifyRequest
        {
            Pid = 1001,
            TradeNo = "provider-" + outTradeNo,
            OutTradeNo = outTradeNo,
            Type = "alipay",
            Name = "Shop-5001",
            Money = money,
            TradeStatus = tradeStatus,
            Param = "{\"RoleId\":\"3001\",\"AreaId\":\"2001\",\"ShopId\":\"5001\"}",
            SignType = "MD5",
        };
        request.Sign = overrideSign ?? GameWebShopController.CreateMd5Sign(SignParameters(request), SignKey);
        return request;
    }

    /// <summary>与 NotifyWebShop 验签侧同口径重建回传业务参数字典（money 用 invariant 无尾零格式，排除 sign/sign_type）。</summary>
    public static Dictionary<string, string> SignParameters(GameWebShopEntityBuyNotifyRequest request)
    {
        return new Dictionary<string, string>
        {
            { "pid", request.Pid.ToString(CultureInfo.InvariantCulture) },
            { "trade_no", request.TradeNo },
            { "out_trade_no", request.OutTradeNo },
            { "type", request.Type },
            { "name", request.Name },
            { "money", request.Money.ToString(CultureInfo.InvariantCulture) },
            { "trade_status", request.TradeStatus },
            { "param", request.Param },
        };
    }

    public static string ItemJson()
    {
        return JsonHelper.Serialize(new[] { new PropertyItemResponse { Id = 11, ItemId = 11, Count = 2, }, });
    }

    public static string ConfigJson(string notifyUrl = "https://client.example.test")
    {
        return JsonHelper.Serialize(new GameWebConfig
        {
            Pid = "pid",
            Type = "alipay",
            Sign = SignKey,
            NotifyUrl = notifyUrl,
            ReturnUrl = "https://client.example.test/return",
        });
    }
}
