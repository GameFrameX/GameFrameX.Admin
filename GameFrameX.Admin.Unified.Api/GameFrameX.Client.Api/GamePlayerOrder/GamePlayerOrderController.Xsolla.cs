using GameFrameX.Core.Logging;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Core.Localization.Errors;
using GameFrameX.Core.Service.Application;
using GameFrameX.Client.Api.Services.PublicCallback;
using System.Text;
using System.Text.Json;
using GameFrameX.Client.Api.Integrations.Payment.Dto.Xsolla;
using GameFrameX.Client.Api.Services;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Json;
using GameFrameX.Payment.Xsolla.Option;
using GameFrameX.Client.Api.Integrations.Payment;

namespace GameFrameX.Client.Api.GamePlayerOrder;

/// <summary>
///     程序版本控制器
/// </summary>
public partial class GamePlayerOrderController
{
    /// <summary>
    /// 通知发货
    /// 文档地址：https://developers.xsolla.com/zh/webhooks/overview/#section/Webhook
    /// </summary>
    /// <returns></returns>
    [PublicCallbackEndpoint("xsolla", "payment")]
    [HttpPost(PaymentCallbackRoute.Template)]
    public async Task<HttpJsonResultData<BaseOperationAckResponse>> NotifyXsolla()
    {
        using (var reader = new StreamReader(Request.Body, Encoding.UTF8))
        {
            ClientRequestTrace.Current?.Step("读取 Xsolla 通知");
            var body = await reader.ReadToEndAsync();
            var authorization = Request.Headers.Authorization;
            if (authorization.Count <= 0)
            {
                // 签名校验失败
                Response.StatusCode = 400;
                LogHelper.InfoConsole("签名校验失败--没有签名");
                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
            }

            var signature = authorization[0]?.Replace("Signature ", string.Empty).Trim();

            ClientRequestTrace.Current?.Step("匹配 Xsolla 配置并验签");
            var xsollaPayOptionSetting = CallbackVersions.Accept(HttpContext, _paymentChannelFactory.GetOptionSettings("xsolla")
                .OfType<XsollaPayOptionSetting>()
                .Where(setting =>
                    !string.IsNullOrWhiteSpace(setting.XsollaPaymentWebHookSecretKey) &&
                    Sha1Helper.VerifyHash($"{body}{setting.XsollaPaymentWebHookSecretKey}", signature, Encoding.ASCII)));
            if (xsollaPayOptionSetting == null)
            {
                Response.StatusCode = 400;
                LogHelper.InfoConsole("签名校验失败--没有可用的Xsolla支付配置或签名不匹配");
                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
            }

            var xsollaWebHook = XsollaWebHookRequest.Parse<XsollaWebHookRequest>(body);
            if (xsollaWebHook != null)
            {
                switch (xsollaWebHook.NotificationType)
                {
                    // 用户验证
                    // https://developers.xsolla.com/zh/webhooks/operation/user-validation/
                    case "user_validation":
                    {
                        var userValidationInput = XsollaWebHookRequest.Parse<XsollaWebHookUserValidationRequest>(body);
                        if (userValidationInput != null && long.TryParse(userValidationInput.User.Id, out var userId))
                        {
                            // 用户验证
                            ClientRequestTrace.Current?.Step("查询支付角色");
                            var gamePlayerEntity = await _gamePlayerService.GetAsync(m => m.Id == userId);
                            ClientRequestTrace.Current?.Step("解析回调分包");
                            var package = await CommerceOwnership.CallbackPackageAsync(PRepository.AsSugarClient(), HttpContext);
                            if (gamePlayerEntity == null || package == null
                                                         || !await ApplicationResourceQuery.ContainsAreaAsync(PRepository.AsSugarClient(), package.ApplicationId, gamePlayerEntity.AreaId))
                            {
                                // 用户角色ID不存在
                                Response.StatusCode = 400;
                                LogHelper.InfoConsole("用户角色ID不存在");
                                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                            }
                        }
                        else
                        {
                            // 用户角色ID不存在
                            Response.StatusCode = 400;
                            LogHelper.InfoConsole("用户角色ID不存在");
                            return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                        }
                    }
                        break;
                    // 游戏服务 支付成功
                    case "order_paid":
                    {
                        var xsollaWebHookOrderPaidInput = XsollaWebHookRequest.Parse<XsollaWebHookOrderPaidRequest>(body);
                        if (xsollaWebHookOrderPaidInput != null && long.TryParse(xsollaWebHookOrderPaidInput.User.ExternalId, out var userId))
                        {
                            // 用户验证
                            ClientRequestTrace.Current?.Step("查询支付角色");
                            var gamePlayerEntity = await _gamePlayerService.GetAsync(m => m.Id == userId);
                            if (gamePlayerEntity == null)
                            {
                                // 用户角色ID不存在
                                Response.StatusCode = 400;
                                LogHelper.InfoConsole($"用户角色ID不存在 -{userId}");
                                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                            }

                            if (!TryParsePaymentId(TryGetXsollaExternalId(body), out var localOrderId))
                            {
                                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                            }

                            ClientRequestTrace.Current?.Step("查询渠道订单");
                            var gamePlayerOrder = await PRepository.GetSingleAsync(m => m.Id == localOrderId);
                            ClientRequestTrace.Current?.Step("核对回调订单归属");
                            if (!await CommerceOwnership.OrderMatchesAsync(PRepository.AsSugarClient(), HttpContext, gamePlayerOrder)
                                || gamePlayerOrder.PayChannel != "xsolla"
                                || gamePlayerOrder.IsSandbox == true != (xsollaWebHookOrderPaidInput.Order.Mode != "default")
                                || gamePlayerOrder.PlayerId != userId.ToString())
                            {
                                // 订单信息找不到
                                Response.StatusCode = 400;
                                LogHelper.InfoConsole($"订单信息找不到 -{xsollaWebHookOrderPaidInput.Order.Id}");
                                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                            }

                            // 金额（主单位）与币种交给统一支付确认核心精确核对：小数部分非零直接拒绝，不四舍五入。
                            if (!decimal.TryParse(xsollaWebHookOrderPaidInput.Order.Amount, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var xsollaAmountYuan))
                            {
                                Response.StatusCode = 400;
                                LogHelper.Warning($"Xsolla回调金额格式无效 - orderId:{gamePlayerOrder.Id}, amount:{xsollaWebHookOrderPaidInput.Order.Amount}");
                                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                            }

                            ClientRequestTrace.Current?.Step("解析回调分包");
                            var package = await CommerceOwnership.CallbackPackageAsync(PRepository.AsSugarClient(), HttpContext);
                            if (package == null)
                            {
                                Response.StatusCode = 400;
                                LogHelper.Warning($"Xsolla回调分包无效 - orderId:{gamePlayerOrder.Id}");
                                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                            }

                            var fact = new GamePlayerOrderPaymentFact
                            {
                                Channel = "xsolla",
                                MerchantScope = gamePlayerOrder.MerchantScope ?? string.Empty,
                                SourcePackageId = gamePlayerOrder.SourcePackageId,
                                EffectivePackageId = package.Id,
                                OutTradeNo = gamePlayerOrder.OrderId,
                                ProviderTransactionId = xsollaWebHookOrderPaidInput.Order.Id.ToString(),
                                AmountYuan = xsollaAmountYuan,
                                Currency = xsollaWebHookOrderPaidInput.Order.Currency ?? string.Empty,
                                RawPayloadJson = JsonHelper.Serialize(new { localOrderId, xsollaWebHookOrderPaidInput.Order.Id, xsollaWebHookOrderPaidInput.Order.Amount })
                            };
                            GamePlayerOrderPaymentOutcome outcome;
                            try
                            {
                                ClientRequestTrace.Current?.Step("确认渠道支付");
                                outcome = await _paymentService.ConfirmPaidAsync(package.ApplicationId, gamePlayerOrder.Environment ?? string.Empty, fact);
                            }
                            catch (ArgumentException)
                            {
                                Response.StatusCode = 400;
                                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                            }

                            if (outcome.Result is not (ChannelTransactionResult.Confirmed or ChannelTransactionResult.Duplicate))
                            {
                                Response.StatusCode = 400;
                                LogHelper.Warning($"Xsolla回调支付确认未通过 - orderId:{gamePlayerOrder.Id}, result={outcome.Result}, reason={outcome.Reason}");
                                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                            }

                            // 检查是否是沙盒模式 
                            if (xsollaWebHookOrderPaidInput.Order.Mode != "default")
                            {
                                // 沙盒模式
                                // 检查账号是否是沙盒用户
                                if (gamePlayerOrder.IsSandbox is true)
                                    // 是沙盒用户
                                {
                                    return await SendOutGoods(outcome.Order ?? gamePlayerOrder);
                                }

                                // 不是沙盒用户
                                Response.StatusCode = 400;
                                LogHelper.InfoConsole($"不是沙盒用户 -{xsollaWebHookOrderPaidInput.Order.Id}");
                                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                            }

                            // 发货
                            return await SendOutGoods(outcome.Order ?? gamePlayerOrder);
                        }

                        // 用户角色ID不存在
                        Response.StatusCode = 400;
                        LogHelper.InfoConsole($"用户角色ID不存在 -{xsollaWebHookOrderPaidInput?.User.ExternalId}");
                        return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                    }
                    // 游戏服务 支付取消
                    case "order_canceled":
                    case "order_cancelled":
                    {
                        ClientRequestTrace.Current?.Step("处理 Xsolla 取消通知");
                        return await HandleXsollaCancellationAsync(body, xsollaWebHook.NotificationType);
                    }
                    // 订阅 付款
                    case "payment":
                    // 取消订阅时
                    case "cancel_subscription":
                    // 当用户创建订阅时
                    case "create_subscription":
                    // 当订阅状态设置为非续订时
                    case "non_renewal_subscription":
                    // 如果订阅中的某些参数（plan_id、date_next_charge）发生更改，以及每次订阅续订时
                    case "update_subscription":
                    {
                        return HandleUnsupportedXsollaSubscriptionNotification(body, xsollaWebHook.NotificationType);
                    }
                    // 退款
                    case "refund":
                    {
                        var refundOrderId = TryGetXsollaOrderId(body);
                        var refundExternalId = TryGetXsollaExternalId(body);
                        if (!string.IsNullOrWhiteSpace(refundOrderId))
                        {
                            if (!TryParsePaymentId(refundExternalId, out var id))
                            {
                                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                            }

                            ClientRequestTrace.Current?.Step("查询渠道订单");
                            var gamePlayerOrder = await PRepository.GetSingleAsync(m => m.Id == id && m.ProviderTransactionId == refundOrderId && m.PayChannel == "xsolla");
                            if (gamePlayerOrder != null && !await CommerceOwnership.OrderMatchesAsync(PRepository.AsSugarClient(), HttpContext, gamePlayerOrder))
                            {
                                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                            }

                            if (gamePlayerOrder != null)
                            {
                                return await RefundOrderAsync(gamePlayerOrder.Id, $"Xsolla refund: externalId={refundExternalId}");
                            }
                        }
                    }
                        break;
                }
            }
        }

        return HttpJsonResultData<BaseOperationAckResponse>.Success();
    }

    private async Task<HttpJsonResultData<BaseOperationAckResponse>> HandleXsollaCancellationAsync(string body, string notificationType)
    {
        var orderId = TryGetXsollaOrderId(body);
        var externalId = TryGetXsollaExternalId(body);
        if (string.IsNullOrWhiteSpace(orderId))
        {
            LogHelper.Warning($"Xsolla取消通知缺少订单号 - type:{notificationType}, externalId:{externalId}");
            return HttpJsonResultData<BaseOperationAckResponse>.Success();
        }

        if (!TryParsePaymentId(externalId, out var id))
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
        }

        ClientRequestTrace.Current?.Step("查询渠道订单");
        var gamePlayerOrder = await PRepository.GetSingleAsync(m => m.Id == id && m.ProviderTransactionId == orderId && m.PayChannel == "xsolla");
        if (gamePlayerOrder != null && !await CommerceOwnership.OrderMatchesAsync(PRepository.AsSugarClient(), HttpContext, gamePlayerOrder))
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
        }

        if (gamePlayerOrder == null)
        {
            LogHelper.Warning($"Xsolla取消通知未找到订单 - type:{notificationType}, orderId:{orderId}, externalId:{externalId}");
            return HttpJsonResultData<BaseOperationAckResponse>.Success();
        }

        return await RefundOrderAsync(gamePlayerOrder.Id, $"Xsolla {notificationType}: externalId={externalId}");
    }

    private static HttpJsonResultData<BaseOperationAckResponse> HandleUnsupportedXsollaSubscriptionNotification(string body, string notificationType)
    {
        if (!PaymentWebhookPolicy.IsXsollaSubscriptionNotification(notificationType))
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Success();
        }

        var orderId = TryGetXsollaOrderId(body);
        var externalId = TryGetXsollaExternalId(body);
        LogHelper.Warning($"Xsolla订阅通知暂未接入权益模型，已显式跳过 - type:{notificationType}, orderId:{orderId}, externalId:{externalId}");
        return HttpJsonResultData<BaseOperationAckResponse>.Success();
    }

    private static string TryGetXsollaOrderId(string body)
    {
        try
        {
            using (var document = JsonDocument.Parse(body))
            {
                if (document.RootElement.TryGetProperty(XsollaNotificationFields.Order, out var orderElement) &&
                    orderElement.TryGetProperty(XsollaNotificationFields.Identifier, out var idElement))
                {
                    return idElement.ValueKind switch
                    {
                        JsonValueKind.Number when idElement.TryGetInt64(out var longValue) => longValue.ToString(),
                        JsonValueKind.String => idElement.GetString() ?? string.Empty,
                        _ => string.Empty
                    };
                }
            }
        }
        catch
        {
            // ignore
        }

        return string.Empty;
    }

    private static string TryGetXsollaExternalId(string body)
    {
        try
        {
            using (var document = JsonDocument.Parse(body))
            {
                if (document.RootElement.TryGetProperty(XsollaNotificationFields.Transaction, out var transactionElement) &&
                    transactionElement.TryGetProperty(XsollaNotificationFields.ExternalIdentifier, out var externalIdElement))
                {
                    return externalIdElement.GetString() ?? string.Empty;
                }
            }
        }
        catch
        {
            // ignore
        }

        return string.Empty;
    }
}