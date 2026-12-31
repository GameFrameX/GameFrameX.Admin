using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Client.Api.GameWebShop;
using GameFrameX.Client.Api.GameWebShop.Dto;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.System;
using GameFrameX.Foundation.Json;
using Microsoft.Extensions.Options;
using System.Globalization;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 网页商城测试上下文：与生产同构的控制器（回调内联投递共用账本、投递器与假游戏服；建单与支付确认走统一核心）、
/// Buy 同口径的预创建订单、按易支付 MD5 口径签名的回调请求。供 <see cref="ClientApiWebShopEndpointTests"/> 与 <see cref="WebShopFulfillmentTests"/> 共用。
/// </summary>
internal static class WebShopTestContext
{
    public const string SignKey = "sign-secret";

    /// <summary>zlpay 结算币种，与控制器一致。</summary>
    public const string Currency = "CNY";

    /// <summary>建表并植入区服、角色、商品（道具 ConfigId 90011）、商城商品与分包支付配置。</summary>
    public static void SeedShop(this ClientApiTestDb db)
    {
        db.SeedAreaClassify(10);
        db.SeedArea(2001, 10);
        db.SeedPlayer(3001, 1001, 2001);
        db.SeedGoods(11, configId: 90011);
        db.SeedWebShop(5001, "6.50", ItemJson());
        db.SeedSystemConfig("web_shop_params:" + CommerceTestContext.PackageId, ConfigJson());
        db.InitBusinessTables(
            typeof(GameWebShopEntity),
            typeof(GamePlayerEntity),
            typeof(GameAreaEntity),
            typeof(GamePlayerOrderEntity),
            typeof(GameGoodsEntity),
            typeof(SystemConfigEntity),
            typeof(GamePlayerOrderFulfillmentEntity),
            typeof(GamePlayerOrderChannelTransactionEntity));
    }

    /// <summary>与 Client.Api 注册同构的投递器：回调内联投递与后台领取共用同一时钟与假游戏服。</summary>
    public static GamePlayerOrderFulfillmentDispatcher CreateDispatcher(ClientApiTestDb db, HttpMessageHandler handler, TimeProvider clock, GamePlayerOrderFulfillmentIntentService intents, FulfillmentOptions? options = null)
    {
        return new GamePlayerOrderFulfillmentDispatcher(db.MainDb, new FulfillmentClient(new ClientApiTestHttpClientFactory(handler), FulfillmentTestOptions.Signed), options ?? new FulfillmentOptions(), clock, intents);
    }

    /// <summary>统一支付确认事务核心（Client.Api 注册同构）。</summary>
    public static GamePlayerOrderPaymentService CreatePaymentService(ClientApiTestDb db, TimeProvider clock)
    {
        return new GamePlayerOrderPaymentService(db.MainDb, clock);
    }

    /// <summary>生产同构的控制器，并挂上默认分包上下文。</summary>
    public static GameWebShopController CreateController(ClientApiTestDb db, HttpMessageHandler handler, TimeProvider clock, GamePlayerOrderFulfillmentIntentService intents, GamePlayerOrderFulfillmentDispatcher dispatcher)
    {
        var controller = new GameWebShopController(
            new HttpClient(handler, false),
            db.Repository<GameWebShopEntity>(),
            db.Repository<GamePlayerEntity>(),
            db.Repository<GameAreaEntity>(),
            db.Repository<GamePlayerOrderEntity>(),
            db.Repository<SystemConfigEntity>(),
            intents,
            dispatcher,
            CreatePaymentService(db, clock),
            clock);
        CommerceTestContext.Attach(controller, db);
        return controller;
    }

    /// <summary>Buy 同口径的预创建订单：Content 是奖励快照，道具 Id 为游戏侧 ConfigId，币种 CNY，摘要与 Buy 同口径计算。</summary>
    public static async Task<GamePlayerOrderEntity> SeedUnpaidOrderAsync(ClientApiTestDb db, GamePlayerOrderStatusEnum status = GamePlayerOrderStatusEnum.Unpaid, string orderId = "800000000000001",
        string playerId = "3001", long areaId = 2001, string accountId = "1001", bool isSandbox = false, bool verified = true, string currency = Currency)
    {
        var content = SnapshotJson();
        var order = new GamePlayerOrderEntity
        {
            ApplicationId = db.TestApplication.Id,
            SourcePackageId = CommerceTestContext.PackageId,
            EffectivePackageId = CommerceTestContext.PackageId,
            OrderId = orderId,
            PlayerId = playerId,
            AreaId = areaId,
            ProductId = "5001",
            AccountId = accountId,
            Amount = 650,
            Status = status,
            IsSandbox = isSandbox ? true : null,
            Content = content,
            GrantDigest = verified ? FulfillmentItems.CanonicalDigest(content) : string.Empty,
            Currency = currency,
            Channel = "聚支付平台",
            PayChannel = "网页支付",
            Platform = "web",
            AdventureSuffix = string.Empty,
        };
        await db.MainDb.Insertable(order).ExecuteCommandAsync();
        return order;
    }

    /// <summary>预创建订单的奖励快照原文（与 Buy 写入形状一致）。</summary>
    public static string SnapshotJson(long playerId = 3001, long configId = 90011, long count = 2)
    {
        return JsonHelper.Serialize(new GamePlayerOrderRewardSnapshot
        {
            PlayerId = playerId,
            ProductId = "5001",
            Amount = 650,
            IsNeedPay = true,
            RewardsItem = new List<GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto.PropertyItemResponse> { new() { Id = configId, ItemId = 11, Count = count, }, },
        });
    }

    /// <summary>按易支付 MD5 口径构造带正确签名的回调请求；overrideSign 用于伪造签名场景。</summary>
    public static GameWebShopBuyNotifyRequest SignedNotify(string outTradeNo, decimal money = 6.50m, string? overrideSign = null, string tradeStatus = "TRADE_SUCCESS", string tradeNo = "")
    {
        var request = new GameWebShopBuyNotifyRequest
        {
            Pid = 1001,
            TradeNo = tradeNo.Length == 0 ? "provider-" + outTradeNo : tradeNo,
            OutTradeNo = outTradeNo,
            Type = "alipay",
            Name = "Shop-5001",
            Money = money,
            TradeStatus = tradeStatus,
            Param = "{\"PlayerId\":\"3001\",\"AreaId\":\"2001\",\"ShopId\":\"5001\"}",
            SignType = "MD5",
        };
        request.Sign = overrideSign ?? GameWebShopController.CreateMd5Sign(SignParameters(request), SignKey);
        return request;
    }

    /// <summary>与 NotifyWebShop 验签侧同口径重建回传业务参数字典（money 用 invariant 无尾零格式，排除 sign/sign_type）。</summary>
    public static Dictionary<string, string> SignParameters(GameWebShopBuyNotifyRequest request)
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
        return JsonHelper.Serialize(new[] { new GameFrameX.Client.Api.GameWebShop.Dto.PropertyItemResponse { Id = 11, ItemId = 11, Count = 2, }, });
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
