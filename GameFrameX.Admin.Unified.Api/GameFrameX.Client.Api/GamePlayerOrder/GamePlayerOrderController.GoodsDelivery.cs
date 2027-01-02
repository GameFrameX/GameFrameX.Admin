using GameFrameX.Core.Logging;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Foundation.Json;
using System.Globalization;
using System.Text;
using System.Text.Json;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Client.Api.GamePlayerOrder.WeChatMiniGame;
using GameFrameX.Client.Api.Services.PublicCallback;
using GameFrameX.Core.Middleware;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Payment.WechatMiniGame;
using Microsoft.AspNetCore.Mvc;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePlayerOrder;

public partial class GamePlayerOrderController
{
    /// <summary>
    /// 道具直购发货推送验真：先校验微信消息推送签名（安全模式还要解密并核对 微信应用标识），再校验 PayEventSig，
    /// 最后把支付事实按官方字段落库。只有事实已持久记录才回包成功；未绑定或金额不符时按官方约定返回失败让微信重试，由对账补齐。
    /// 验签与载荷解析由渠道程序集的 WeChatMiniGameDeliveryPushVerifier 完成，本动作只做 HTTP 读写与落库。
    /// </summary>
    /// <returns>微信约定的应答 JSON / WeChat acknowledgement JSON</returns>
    [PublicCallbackEndpoint("wechat", "payment")]
    [RequestSizeLimit(65536)]
    [HttpPost(PaymentCallbackRoute.Template)]
    public async Task<IActionResult> NotifyGoodsDelivery()
    {
        ClientRequestTrace.Current?.Step("解析微信推送分包");
        var package = await ResolvePushPackageAsync();
        if (package == null)
        {
            return NotFound();
        }

        ClientRequestTrace.Current?.Step("加载消息推送凭据");
        var credentials = _miniGame.PushCredentials(package.ApplicationId, package.Id)
            .Where(c => !string.IsNullOrWhiteSpace(c.MessagePushToken))
            .DistinctBy(c => new { c.AppId, c.MessagePushToken, c.MessagePushEncodingAesKey }).ToList();
        if (credentials.Count == 0)
        {
            return NotFound();
        }

        string body;
        using (var reader = new StreamReader(Request.Body, Encoding.UTF8))
        {
            ClientRequestTrace.Current?.Step("读取发货通知");
            body = await reader.ReadToEndAsync(HttpContext.RequestAborted);
        }

        ClientRequestTrace.Current?.Step("验证推送签名与解密消息");
        var attempts = credentials.Select(c => new
        {
            Options = c,
            Push = WeChatMiniGameDeliveryPushVerifier.VerifyPush(c, body, Request.Query[WeChatCallbackQueryFields.Timestamp].ToString(),
                Request.Query[WeChatCallbackQueryFields.Nonce].ToString(), Request.Query[WeChatCallbackQueryFields.Signature].ToString(), Request.Query[WeChatCallbackQueryFields.MessageSignature].ToString())
        }).ToList();
        if (attempts.Count == 1 && !attempts[0].Push.Success)
        {
            return DeliveryFailure(attempts[0].Push.Failure!);
        }

        var matches = attempts.Where(m => m.Push.Success).ToList();
        if (matches.Count != 1)
        {
            return DeliveryFailure("消息推送凭据无法唯一确定");
        }

        var options = matches[0].Options;
        var push = matches[0].Push;

        // 外层验签完成。此处只提取定位信息，支付事实仍须原单对应的 PayEventSig 完整核验。
        string? orderId;
        try
        {
            ClientRequestTrace.Current?.Step("解析发货事件");
            using (var message = JsonDocument.Parse(push.Message!))
            {
                var root = message.RootElement;
                if (root.GetProperty(WeChatMiniGameDeliveryFields.Event).GetString() != WeChatMiniGameDeliveryEvents.InGameDeliveryEvent)
                {
                    return DeliveryFailure("不支持的事件类型");
                }

                if (!root.TryGetProperty(WeChatMiniGameDeliveryFields.MiniGame, out var miniGame))
                {
                    return DeliveryFailure("缺少 MiniGame 节点");
                }

                using (var payload = JsonDocument.Parse(miniGame.GetProperty(WeChatMiniGameDeliveryFields.Payload).GetString() ?? ""))
                {
                    orderId = payload.RootElement.GetProperty(WeChatMiniGameDeliveryFields.ExternalTradeNumber).GetString();
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return DeliveryFailure("发货载荷解析失败");
        }

        if (string.IsNullOrWhiteSpace(orderId) || options.PackageId is not > 0)
        {
            return DeliveryFailure("订单标识缺失");
        }

        var sourcePackage = options.PackageId.Value;
        var app = options.ApplicationId;
        ClientRequestTrace.Current?.Step("查询发货原单");
        var order = await PRepository.AsSugarClient().Queryable<GamePlayerOrderEntity>().FirstAsync(x =>
            x.ApplicationId == app && x.SourcePackageId == sourcePackage && x.OrderId == orderId && x.PayChannel == "wechatminigame");
        if (order == null)
        {
            _logger?.LogWarning("小游戏支付推送无法绑定原单，应用 {ApplicationId} 来源包 {PackageId} 单号摘要 {OrderDigest}", app, sourcePackage, OrderDigest(orderId));
            return DeliveryFailure("订单不匹配");
        }

        ClientRequestTrace.Current?.Step("核对支付配置修订", $"OrderId={order.OrderId} 状态={order.Status}");
        if (order.ChannelConfigRevision is not > 0 || order.ChannelConfigRevision != order.PaymentConfigVersionId)
        {
            return DeliveryFailure("原单支付配置修订不匹配");
        }

        ClientRequestTrace.Current?.Step("校验原单商户配置");
        var payment = _miniGame.FindBound(app, sourcePackage, order.EffectivePackageId, order.Environment, order.ChannelConfigRevision);
        if (payment == null || payment.AppId != options.AppId || payment.MessagePushToken != options.MessagePushToken ||
            payment.MessagePushEncodingAesKey != options.MessagePushEncodingAesKey || payment.MerchantScope != order.MerchantScope)
        {
            return DeliveryFailure("订单商户不匹配");
        }

        ClientRequestTrace.Current?.Step("核验发货支付事实");
        var delivery = WeChatMiniGameDeliveryPushVerifier.VerifyDelivery(payment, push.Message!);
        if (!delivery.Success || delivery.Fact == null)
        {
            return DeliveryFailure(delivery.Failure!);
        }

        var applicationId = options.ApplicationId;
        var fact = new GamePlayerOrderPaymentFact
        {
            Channel = "wechatminigame",
            SourcePackageId = sourcePackage,
            MerchantScope = payment.MerchantScope,
            OutTradeNo = delivery.Fact.OutTradeNo,
            ProviderTransactionId = delivery.Fact.TransactionId,
            ProductId = delivery.Fact.ProductId,
            PayerDigest = delivery.Fact.PayerDigest,
            AmountMinor = delivery.Fact.AmountMinor,
            Currency = "CNY",
            // The signed goods-delivery event has no payment completion timestamp.
            PaidAt = 0
        };
        ClientRequestTrace.Current?.Step("确认小游戏支付");
        var outcome = await _paymentService.ConfirmPaidAsync(applicationId, delivery.Fact.Environment, fact);
        if (outcome.Result == ChannelTransactionResult.Confirmed || outcome.Result == ChannelTransactionResult.Duplicate)
        {
            return outcome.Order?.Status == GamePlayerOrderStatusEnum.Shipped ? DeliverySuccess() : DeliveryFailure("等待游戏服持久回执");
        }

        // 未绑定、金额不符或串单：按官方约定返回失败，微信会在其重试窗口内再次投递；对账负责最终补齐。
        return DeliveryFailure("支付事实未确认：" + outcome.Result);
    }

    /// <summary>Verify WeChat's URL registration challenge on the same callback URL.</summary>
    [PublicCallbackEndpoint("wechat", "payment")]
    [HttpGet(PaymentCallbackRoute.Template)]
    public async Task<IActionResult> NotifyGoodsDelivery([FromRoute(Name = PublicCallbackRouteContext.PackageRouteKey)] long packageId)
    {
        ClientRequestTrace.Current?.Step("解析微信推送分包");
        var package = await ResolvePushPackageAsync(packageId);
        var options = package == null ? null : _miniGame.FindForPackage(package.ApplicationId, packageId);
        ClientRequestTrace.Current?.Step("校验微信推送地址");
        var timestamp = Request.Query[WeChatCallbackQueryFields.Timestamp].ToString();
        var nonce = Request.Query[WeChatCallbackQueryFields.Nonce].ToString();
        var echo = Request.Query[WeChatCallbackQueryFields.EchoString].ToString();
        if (options == null || Request.Query[WeChatCallbackQueryFields.EchoString].Count != 1 ||
            !WeChatMiniGameDeliveryPushVerifier.VerifyUrlChallenge(options, timestamp, nonce, echo, Request.Query[WeChatCallbackQueryFields.Signature].ToString()))
        {
            return StatusCode(403);
        }

        Response.Headers.CacheControl = "no-store";
        return Content(echo, "text/plain", Encoding.UTF8);
    }

    private async Task<GameAppPackageEntity?> ResolvePushPackageAsync(long? boundPackageId = null)
    {
        var database = PRepository.AsSugarClient();
        var packageId = boundPackageId ??
                        (long.TryParse(Request.RouteValues[PublicCallbackRouteContext.PackageRouteKey]?.ToString(), out var parsed) ? parsed : 0);
        var package = packageId > 0
            ? await database.Queryable<GameAppPackageEntity>().FirstAsync(row => row.Id == packageId && row.IsEnabled == true && row.IsDeleted == false)
            : null;
        if (HttpContext.Request.RouteValues.TryGetValue(PublicCallbackRouteContext.ApplicationRouteKey, out var app) &&
            (!long.TryParse(app?.ToString(), out var id) || package?.ApplicationId != id))
        {
            return null;
        }

        return package;
    }

    private static IActionResult DeliverySuccess()
    {
        ClientRequestTrace.Current?.Write("发货通知应答 ErrCode=0");
        return new ContentResult { Content = "{\"ErrCode\":0,\"ErrMsg\":\"Success\"}", ContentType = "application/json", StatusCode = 200 };
    }

    private static IActionResult DeliveryFailure(string reason)
    {
        ClientRequestTrace.Current?.Write($"发货通知应答 ErrCode=99999 原因={reason}");
        var payload = JsonHelper.Serialize(new { ErrCode = 99999, ErrMsg = reason }, JsonSerializerOptions.Default);
        return new ContentResult { Content = payload, ContentType = "application/json", StatusCode = 200 };
    }

    private static string OrderDigest(string orderId)
    {
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(orderId)));
    }
}