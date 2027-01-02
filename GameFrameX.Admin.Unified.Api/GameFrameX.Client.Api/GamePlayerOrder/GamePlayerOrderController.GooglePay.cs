using GameFrameX.Core.Logging;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Core.Localization.Errors;
using GameFrameX.Client.Api.Services.PayVerification;
using GameFrameX.Client.Api.Services.PublicCallback;
using System.Text;
using GameFrameX.Client.Api.Integrations.Payment.Dto.Google;
using GameFrameX.Client.Api.Services;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Json;
using GameFrameX.Payment.Google;
using GameFrameX.Payment.Google.Option;
using GameFrameX.Client.Api.Integrations.Payment;

namespace GameFrameX.Client.Api.GamePlayerOrder;

/// <summary>
///     程序版本控制器
/// </summary>
public partial class GamePlayerOrderController
{
    /// <summary>
    /// 通知发货
    /// 文档地址：https://www.cnblogs.com/zhaoyingjie/p/18000958
    /// </summary>
    /// <returns></returns>
    [PublicCallbackEndpoint("google", "payment")]
    [HttpPost(PaymentCallbackRoute.Template)]
    public async Task<HttpJsonResultData<BaseOperationAckResponse>> NotifyGoogle()
    {
        using (var reader = new StreamReader(Request.Body, Encoding.UTF8))
        {
            ClientRequestTrace.Current?.Step("读取谷歌通知");
            var body = await reader.ReadToEndAsync();
            try
            {
                ClientRequestTrace.Current?.Step("查询谷歌支付配置");
                var googlePaymentOptionSettings = _paymentChannelFactory.GetOptionSettings("google")
                    .OfType<GooglePaymentOptionSetting>()
                    .ToList();
                if (googlePaymentOptionSettings.Count == 0)
                {
                    LogHelper.Warning("Google支付配置未找到，无法处理支付通知");
                    Response.StatusCode = 500;
                    return HttpJsonResultData<BaseOperationAckResponse>.Error(PaymentErrorCode.PayChannelNotSupported, ErrorLocalizer.Localize(PaymentErrorCode.PayChannelNotSupported));
                }

                var authorizationHeader = Request.Headers.Authorization.FirstOrDefault();
                var verified = new List<GooglePaymentOptionSetting>();
                if (!string.IsNullOrEmpty(authorizationHeader))
                {
                    foreach (var candidate in googlePaymentOptionSettings)
                    {
                        ClientRequestTrace.Current?.Step("验证谷歌推送身份");
                        if (await _googlePubSubPushAuthenticator.ValidateAsync(authorizationHeader, new[] { candidate }))
                        {
                            verified.Add(candidate);
                        }
                    }
                }

                if (CallbackVersions.Accept(HttpContext, verified) == null)
                {
                    LogHelper.Warning("Google Pub/Sub push JWT 校验失败，拒绝处理支付通知");
                    Response.StatusCode = 401;
                    return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                }

                googlePaymentOptionSettings = verified;
                ClientRequestTrace.Current?.Step("解析谷歌通知");
                var googleWebHookInput = GoogleWebHookRequest.Parse(body);
                if (googleWebHookInput?.Message == null || string.IsNullOrWhiteSpace(googleWebHookInput.Message.Data))
                {
                    Response.StatusCode = 400;
                    return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                }

                byte[] data;
                try
                {
                    data = Convert.FromBase64String(googleWebHookInput.Message.Data);
                }
                catch (FormatException)
                {
                    Response.StatusCode = 400;
                    return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                }

                var dataJsonStr = Encoding.UTF8.GetString(data);
                var googleWebHookInputGooglePlayNotification = JsonHelper.Deserialize<GoogleWebHookInputGooglePlayNotification>(dataJsonStr);
                if (googleWebHookInputGooglePlayNotification == null)
                {
                    Response.StatusCode = 400;
                    return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                }

                if (googleWebHookInputGooglePlayNotification.VoidedPurchaseNotification != null)
                {
                    var voidedPurchase = googleWebHookInputGooglePlayNotification.VoidedPurchaseNotification;
                    LogHelper.Info($"收到Google Play退款通知，订单ID: {voidedPurchase.OrderId}, 退款原因: {voidedPurchase.VoidedReason}, 退款来源: {voidedPurchase.VoidedSource}");
                    var orderId = voidedPurchase.OrderId;
                    if (string.IsNullOrWhiteSpace(orderId))
                    {
                        return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                    }

                    ClientRequestTrace.Current?.Step("查询渠道订单");
                    var gamePlayerOrder = await PRepository.GetSingleAsync(m => m.OrderId == orderId);
                    if (gamePlayerOrder != null && !await CommerceOwnership.OrderMatchesAsync(PRepository.AsSugarClient(), HttpContext, gamePlayerOrder))
                    {
                        return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                    }

                    if (gamePlayerOrder != null)
                    {
                        return await RefundOrderAsync(gamePlayerOrder.Id, $"Google Play refund: reason={voidedPurchase.VoidedReason}, source={voidedPurchase.VoidedSource}");
                    }

                    return HttpJsonResultData<BaseOperationAckResponse>.Success();
                }

                if (googleWebHookInputGooglePlayNotification.OneTimeProductNotification != null)
                    // 处理一次性购买
                {
                    using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
                    {
                        var oneTimeProductNotification = googleWebHookInputGooglePlayNotification.OneTimeProductNotification;
                        googlePaymentOptionSettings = googlePaymentOptionSettings.Where(setting =>
                            !string.IsNullOrWhiteSpace(setting.GooglePaymentPackageName) &&
                            setting.GooglePaymentPackageName == googleWebHookInputGooglePlayNotification.PackageName).ToList();
                        if (googlePaymentOptionSettings.Count == 0)
                        {
                            return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                        }

                        ClientRequestTrace.Current?.Step("向谷歌核验购买凭据");
                        var verificationResult = await _googlePlayPurchaseService.VerifyPurchaseAsync(googlePaymentOptionSettings,
                            googleWebHookInputGooglePlayNotification.PackageName,
                            oneTimeProductNotification.Sku,
                            oneTimeProductNotification.PurchaseToken);
                        var productPurchase = verificationResult?.Purchase;

                        if (productPurchase?.PurchaseState == 0)
                        {
                            if (CallbackVersions.Accept(HttpContext, new[] { verificationResult!.Setting }) == null ||
                                !TryParsePaymentId(productPurchase.ObfuscatedExternalAccountId, out var orderId))
                            {
                                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                            }

                            ClientRequestTrace.Current?.Step("查询渠道订单");
                            var gamePlayerOrder = await PRepository.GetSingleAsync(m => m.Id == orderId, cts.Token);
                            ClientRequestTrace.Current?.Step("核对回调订单归属");
                            if (!await CommerceOwnership.OrderMatchesAsync(PRepository.AsSugarClient(), HttpContext, gamePlayerOrder))
                            {
                                // 订单信息找不到
                                // Response.StatusCode = 400;
                                LogHelper.InfoConsole($"订单信息找不到 -{orderId}");
                                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                            }

                            ClientRequestTrace.Current?.Step("查询支付角色");
                            var gamePlayerEntity = await _gamePlayerService.GetAsync(m => m.Id == long.Parse(gamePlayerOrder.PlayerId));
                            if (gamePlayerEntity == null)
                            {
                                // 用户角色ID不存在
                                // Response.StatusCode = 400;
                                LogHelper.InfoConsole($"用户角色ID不存在 -{productPurchase.ObfuscatedExternalAccountId}");
                                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                            }

                            if (gamePlayerOrder.IsSandbox == true != productPurchase.PurchaseType is 0)
                            {
                                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                            }

                            // 实付金额与币种来自经购买令牌和订单号核对的 Google Orders 记录。
                            ClientRequestTrace.Current?.Step("解析回调分包");
                            var package = await CommerceOwnership.CallbackPackageAsync(PRepository.AsSugarClient(), HttpContext);
                            if (package == null)
                            {
                                LogHelper.Warning($"Google回调分包无效 - orderId:{gamePlayerOrder.Id}");
                                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                            }

                            var fact = new GamePlayerOrderPaymentFact
                            {
                                Channel = "google",
                                MerchantScope = gamePlayerOrder.MerchantScope ?? string.Empty,
                                SourcePackageId = package.Id,
                                OutTradeNo = gamePlayerOrder.OrderId,
                                ProviderTransactionId = productPurchase.OrderId,
                                AmountYuan = verificationResult.PaidAmount,
                                Currency = verificationResult.Currency,
                                RawPayloadJson = JsonHelper.Serialize(new { localOrderId = orderId, productPurchase.OrderId, productPurchase.ProductId })
                            };
                            GamePlayerOrderPaymentOutcome outcome;
                            try
                            {
                                ClientRequestTrace.Current?.Step("确认渠道支付");
                                outcome = await _paymentService.ConfirmPaidAsync(package.ApplicationId, gamePlayerOrder.Environment ?? string.Empty, fact);
                            }
                            catch (ArgumentException)
                            {
                                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                            }

                            if (outcome.Result is not (ChannelTransactionResult.Confirmed or ChannelTransactionResult.Duplicate))
                            {
                                LogHelper.Warning($"Google回调支付确认未通过 - orderId:{gamePlayerOrder.Id}, result={outcome.Result}, reason={outcome.Reason}");
                                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                            }

                            // 检查是否是沙盒模式
                            if (productPurchase.PurchaseType is 0)
                            {
                                // 沙盒模式
                                // 检查账号是否是沙盒用户
                                if (gamePlayerOrder.IsSandbox is true)
                                {
                                    // 是沙盒用户
                                    var sandboxResult = await SendOutGoods(outcome.Order ?? gamePlayerOrder);
                                    ClientRequestTrace.Current?.Step("检查发货结果并确认谷歌购买");
                                    return await AcknowledgeGooglePurchaseAfterSuccessfulDelivery(sandboxResult, verificationResult, googleWebHookInputGooglePlayNotification.PackageName, oneTimeProductNotification);
                                }

                                // 不是沙盒用户
                                Response.StatusCode = 400;
                                LogHelper.InfoConsole($"不是沙盒用户 - orderId:{gamePlayerOrder.Id}");
                                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                            }

                            // 发货
                            var result = await SendOutGoods(outcome.Order ?? gamePlayerOrder);
                            ClientRequestTrace.Current?.Step("检查发货结果并确认谷歌购买");
                            return await AcknowledgeGooglePurchaseAfterSuccessfulDelivery(result, verificationResult, googleWebHookInputGooglePlayNotification.PackageName, oneTimeProductNotification);
                        }
                        else
                        {
                            LogHelper.Warning("Google 订单未支付或验证结果为空，reason=fact-invalid");
                            return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                Response.StatusCode = 500;
                LogHelper.Warning("订单验证超时");
                return HttpJsonResultData<BaseOperationAckResponse>.Error(GamePlayerOrderOperationErrorCode.VerificationTimeout, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.VerificationTimeout));
            }
            catch (Exception e)
            {
                Response.StatusCode = 500;
                ClientRequestTrace.Current?.Failure(e);
                LogHelper.Error($"支付通知处理失败，异常类型={e.GetType().Name}");
                return HttpJsonResultData<BaseOperationAckResponse>.Error(GamePlayerOrderOperationErrorCode.NotificationFailed, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.NotificationFailed));
            }
        }

        return HttpJsonResultData<BaseOperationAckResponse>.Success();
    }

    private async Task<HttpJsonResultData<BaseOperationAckResponse>> AcknowledgeGooglePurchaseAfterSuccessfulDelivery(
        HttpJsonResultData<BaseOperationAckResponse> deliveryResult,
        GooglePlayPurchaseVerificationResponse? verificationResult,
        string packageName,
        GoogleWebHookInputOneTimeProductNotification notification)
    {
        if (deliveryResult.IsSuccess != true)
        {
            return deliveryResult;
        }

        if (verificationResult == null ||
            verificationResult.Purchase == null ||
            !GooglePlayApiManager.RequiresAcknowledgement(verificationResult.Purchase))
        {
            return deliveryResult;
        }

        var acknowledged = await _googlePlayPurchaseService.AcknowledgePurchaseAsync(verificationResult.Setting,
            packageName,
            notification.Sku,
            notification.PurchaseToken,
            verificationResult.Purchase.OrderId);
        if (acknowledged)
        {
            return deliveryResult;
        }

        Response.StatusCode = 500;
        LogHelper.Warning($"Google Play购买确认失败，将触发Pub/Sub重试 - orderId:{verificationResult?.Purchase?.OrderId}");
        return HttpJsonResultData<BaseOperationAckResponse>.Error(GamePlayerOrderOperationErrorCode.ConfirmationFailed, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.ConfirmationFailed));
    }
}