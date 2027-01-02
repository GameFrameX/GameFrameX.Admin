using GameFrameX.Core.Logging;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Core.Localization.Errors;
using GameFrameX.Client.Api.Services.PublicCallback;
using System.Text;
using GameFrameX.Client.Api.Services;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Json;
using GameFrameX.Payment.Apple.AppStoreServer;
using GameFrameX.Payment.Apple.AppStoreServer.Models;
using GameFrameX.Payment.Apple.Option;
using GameFrameX.Client.Api.Integrations.Payment;

namespace GameFrameX.Client.Api.GamePlayerOrder;

/// <summary>
///  订单控制器 - Apple Pay 相关
/// </summary>
public partial class GamePlayerOrderController
{
    /// <summary>
    /// 
    /// </summary>
    /// <param name="guid"></param>
    /// <returns></returns>
    private static long GuidToLong(Guid guid)
    {
        // 获取 Guid 的字节数组
        var guidBytes = guid.ToByteArray();

        // 创建一个新的字节数组用于存储重新排列后的字节
        var valueBytes = new byte[8];

        // 根据 LongToGuidExact 中的映射关系，反向重新排列字节
        valueBytes[0] = guidBytes[3];
        valueBytes[1] = guidBytes[2];
        valueBytes[2] = guidBytes[1];
        valueBytes[3] = guidBytes[0];
        valueBytes[4] = guidBytes[5];
        valueBytes[5] = guidBytes[4];
        valueBytes[6] = guidBytes[7];
        valueBytes[7] = guidBytes[6];

        // 将重新排列后的字节数组转换为 long 值
        return BitConverter.ToInt64(valueBytes, 0);
    }

    /// <summary>
    /// 通知发货
    /// 文档地址：https://www.cnblogs.com/zhaoyingjie/p/18000958
    /// </summary>
    /// <returns></returns>
    [PublicCallbackEndpoint("apple", "payment")]
    [HttpPost(PaymentCallbackRoute.Template)]
    public async Task<HttpJsonResultData<BaseOperationAckResponse>> NotifyApple()
    {
        using (var reader = new StreamReader(Request.Body, Encoding.UTF8))
        {
            ClientRequestTrace.Current?.Step("读取苹果通知");
            var body = await reader.ReadToEndAsync();
            try
            {
                if (string.IsNullOrWhiteSpace(body))
                {
                    Response.StatusCode = 400;
                    return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                }

                var applePayNotification = JsonHelper.Deserialize<ResponseBodyV2>(body);
                if (applePayNotification == null || string.IsNullOrWhiteSpace(applePayNotification.SignedPayload))
                {
                    Response.StatusCode = 400;
                    return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                }

                ApplePaymentOptionSetting? applePaymentOptionSetting = null;
                ResponseBodyV2DecodedPayload? applePayNotificationPayload = null;
                string? transactionPayloadJson = null;
                var verified = new List<ApplePaymentOptionSetting>();
                ClientRequestTrace.Current?.Step("校验苹果通知与交易签名");
                foreach (var candidate in _paymentChannelFactory.GetOptionSettings("apple").OfType<ApplePaymentOptionSetting>())
                {
                    if (string.IsNullOrWhiteSpace(candidate.ApplePaymentRootCertificate))
                    {
                        continue;
                    }

                    try
                    {
                        var notificationPayloadJson = AppleJwsVerifier.VerifyAndDecode(applePayNotification.SignedPayload, candidate.ApplePaymentRootCertificate);
                        var candidatePayload = JsonHelper.Deserialize<ResponseBodyV2DecodedPayload>(notificationPayloadJson);
                        if (candidatePayload?.Data == null || string.IsNullOrWhiteSpace(candidatePayload.Data.SignedTransactionInfo))
                        {
                            continue;
                        }

                        transactionPayloadJson = AppleJwsVerifier.VerifyAndDecode(candidatePayload.Data.SignedTransactionInfo, candidate.ApplePaymentRootCertificate);
                        var signedTransaction = JsonHelper.Deserialize<JWSTransactionDecodedPayload>(transactionPayloadJson);
                        if (string.IsNullOrWhiteSpace(candidate.ApplePaymentBundleId) ||
                            candidatePayload.Data.BundleId != candidate.ApplePaymentBundleId ||
                            signedTransaction?.BundleId != candidate.ApplePaymentBundleId)
                        {
                            continue;
                        }

                        applePaymentOptionSetting = candidate;
                        applePayNotificationPayload = candidatePayload;
                        verified.Add(candidate);
                    }
                    catch (Exception ex)
                    {
                        LogHelper.Warning($"Apple JWS 签名验证失败，继续尝试候选配置: {ex.GetType().Name}");
                    }
                }

                applePaymentOptionSetting = CallbackVersions.Accept(HttpContext, verified);
                if (applePaymentOptionSetting == null || applePayNotificationPayload == null || string.IsNullOrWhiteSpace(transactionPayloadJson))
                {
                    LogHelper.Error("Apple支付配置未找到或 JWS 签名验证失败。请检查后台支付配置和 Apple 环境");
                    Response.StatusCode = 400;
                    return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                }


                var transactionInfo = JsonHelper.Deserialize<JWSTransactionDecodedPayload>(transactionPayloadJson);
                if (transactionInfo == null)
                {
                    Response.StatusCode = 400;
                    return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                }

                if (applePayNotificationPayload.NotificationType == NotificationTypeV2.ONE_TIME_CHARGE)
                {
                    var httpJsonResult = HttpJsonResultData<BaseOperationAckResponse>.Success();
                    // 处理一次性购买
                    using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
                    {
                        if (string.IsNullOrWhiteSpace(transactionInfo.TransactionId) ||
                            string.IsNullOrWhiteSpace(transactionInfo.AppAccountToken) ||
                            string.IsNullOrWhiteSpace(transactionInfo.ProductId))
                        {
                            Response.StatusCode = 400;
                            return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                        }

                        if (!Guid.TryParse(transactionInfo.AppAccountToken, out var uuid))
                        {
                            Response.StatusCode = 400;
                            LogHelper.Warning("Apple AppAccountToken 无效");
                            return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                        }

                        var orderId = GuidToLong(uuid);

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

                        if (!string.Equals(gamePlayerOrder.PayChannel, "apple", StringComparison.OrdinalIgnoreCase))
                        {
                            Response.StatusCode = 400;
                            LogHelper.Warning($"Apple交易订单支付渠道不匹配 - orderId:{orderId}, payChannel:{gamePlayerOrder.PayChannel}");
                            return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                        }

                        if (gamePlayerOrder.ProductId != transactionInfo.ProductId)
                        {
                            Response.StatusCode = 400;
                            LogHelper.Warning($"Apple交易商品不匹配 - orderId:{orderId}, productId:{gamePlayerOrder.ProductId}, transactionProductId:{transactionInfo.ProductId}");
                            return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                        }

                        var isSandboxReceipt = transactionInfo.Environment == ApplePayEnvironment.Sandbox;
                        if ((gamePlayerOrder.IsSandbox ?? false) != isSandboxReceipt)
                        {
                            Response.StatusCode = 400;
                            LogHelper.Warning($"Apple交易环境不匹配 - orderId:{orderId}, orderSandbox:{gamePlayerOrder.IsSandbox}, receiptSandbox:{isSandboxReceipt}");
                            return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                        }

                        ClientRequestTrace.Current?.Step("检查交易号重复绑定");
                        var existingOrder = await PRepository.GetSingleAsync(m => m.AppleTransactionId == transactionInfo.TransactionId, cts.Token);
                        if (existingOrder != null && existingOrder.Id != gamePlayerOrder.Id)
                        {
                            Response.StatusCode = 409;
                            LogHelper.Warning($"Apple交易已绑定其他订单 - transactionId:{transactionInfo.TransactionId}, existsOrderId:{existingOrder.Id}, currentOrderId:{gamePlayerOrder.Id}");
                            return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                        }

                        ClientRequestTrace.Current?.Step("查询支付角色");
                        var gamePlayerEntity = await _gamePlayerService.GetAsync(m => m.Id == long.Parse(gamePlayerOrder.PlayerId));
                        if (gamePlayerEntity == null)
                        {
                            // 用户角色ID不存在
                            // Response.StatusCode = 400;
                            LogHelper.InfoConsole($"用户角色ID不存在 -{orderId}");
                            return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                        }

                        if (gamePlayerOrder.IsSandbox != true && isSandboxReceipt)
                        {
                            Response.StatusCode = 400;
                            LogHelper.InfoConsole($"不是沙盒用户 -{orderId}");
                            return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                        }

                        // 认领、金额、归属、状态推进与意图创建都走统一支付确认核心；适配层只保留验签、回执解析与应答契约。
                        // Apple 的 price 是毫单位（milliunits），换算成分后必须整分；币种取交易币种。
                        ClientRequestTrace.Current?.Step("解析回调分包");
                        var package = await CommerceOwnership.CallbackPackageAsync(PRepository.AsSugarClient(), HttpContext);
                        if (package == null)
                        {
                            LogHelper.Warning($"Apple回调分包无效 - orderId:{orderId}");
                            return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                        }

                        var fact = new GamePlayerOrderPaymentFact
                        {
                            Channel = "apple",
                            MerchantScope = gamePlayerOrder.MerchantScope ?? string.Empty,
                            // Apple 是应用级通知：订单来源分包可能是已登记的子包，归属由回调归属校验与订单归属规则判定。
                            SourcePackageId = gamePlayerOrder.SourcePackageId,
                            EffectivePackageId = package.Id,
                            OutTradeNo = gamePlayerOrder.OrderId,
                            ProviderTransactionId = transactionInfo.TransactionId,
                            AmountYuan = transactionInfo.Price.HasValue ? transactionInfo.Price.Value / 1000m : null,
                            Currency = transactionInfo.Currency ?? string.Empty,
                            AppleTransactionId = transactionInfo.TransactionId,
                            AppleOriginalTransactionId = transactionInfo.OriginalTransactionId,
                            AppleReceiptEnvironment = transactionInfo.Environment?.ToString() ?? string.Empty,
                            RawPayloadJson = JsonHelper.Serialize(new { orderId, transactionInfo.TransactionId, transactionInfo.Price, transactionInfo.Currency })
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

                        if (outcome.Contended || (gamePlayerOrder.Status == GamePlayerOrderStatusEnum.Unpaid && outcome.Result == ChannelTransactionResult.Duplicate))
                        {
                            // 同一交易的并发通知：另一路已认领（可能在投递前中断），本次不投递，交由后续投递入口补齐。
                            Response.StatusCode = 409;
                            LogHelper.Warning($"Apple订单已被并发通知认领 - orderId:{orderId}, transactionId:{transactionInfo.TransactionId}");
                            return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                        }

                        if (outcome.Result is not (ChannelTransactionResult.Confirmed or ChannelTransactionResult.Duplicate))
                        {
                            Response.StatusCode = outcome.Result == ChannelTransactionResult.Conflict ? 409 : 400;
                            LogHelper.Warning($"Apple回调支付确认未通过 - orderId:{orderId}, result={outcome.Result}, reason={outcome.Reason}");
                            return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                        }

                        var confirmedOrder = outcome.Order ?? gamePlayerOrder;

                        // 检查是否是沙盒模式

                        if (isSandboxReceipt)
                        {
                            httpJsonResult = await SendOutGoods(confirmedOrder);
                            ClientRequestTrace.Current?.Step("上报苹果消费信息");
                            await AppleConsumptionHandler(transactionInfo, applePaymentOptionSetting);
                            return httpJsonResult;
                        }


                        // 发货
                        httpJsonResult = await SendOutGoods(confirmedOrder);
                        ClientRequestTrace.Current?.Step("上报苹果消费信息");
                        await AppleConsumptionHandler(transactionInfo, applePaymentOptionSetting);
                        return httpJsonResult;
                    }
                }

                if (applePayNotificationPayload.NotificationType == NotificationTypeV2.REFUND)
                {
                    ClientRequestTrace.Current?.Step("查询退款原单");
                    var gamePlayerOrder = await FindAppleOrderAsync(transactionInfo);
                    if (gamePlayerOrder != null && !await CommerceOwnership.OrderMatchesAsync(PRepository.AsSugarClient(), HttpContext, gamePlayerOrder))
                    {
                        return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                    }

                    if (gamePlayerOrder == null)
                    {
                        LogHelper.Warning($"Apple退款通知未找到订单 - transactionId:{transactionInfo.TransactionId}, originalTransactionId:{transactionInfo.OriginalTransactionId}");
                        return HttpJsonResultData<BaseOperationAckResponse>.Success();
                    }

                    return await RefundOrderAsync(gamePlayerOrder.Id, $"Apple refund: revocationReason={transactionInfo.RevocationReason}, revocationType={transactionInfo.RevocationType}");
                }

                if (applePayNotificationPayload.NotificationType is NotificationTypeV2.REFUND_DECLINED or NotificationTypeV2.REFUND_REVERSED)
                {
                    LogHelper.Info($"Apple退款状态通知无需扣除 - type:{applePayNotificationPayload.NotificationType}, transactionId:{transactionInfo.TransactionId}");
                    return HttpJsonResultData<BaseOperationAckResponse>.Success();
                }
            }
            catch (OperationCanceledException)
            {
                LogHelper.Warning("订单验证超时");
                // P1-12 超时返回 5xx，触发 Apple App Store Server Notifications 重试，避免订单状态不一致
                Response.StatusCode = 500;
                return HttpJsonResultData<BaseOperationAckResponse>.Success();
            }
            catch (Exception e)
            {
                ClientRequestTrace.Current?.Failure(e);
                LogHelper.Error($"支付通知处理失败，异常类型={e.GetType().Name}");
                // P1-12 未预期异常返回 5xx，触发重试
                Response.StatusCode = 500;
                return HttpJsonResultData<BaseOperationAckResponse>.Success();
            }
        }

        return HttpJsonResultData<BaseOperationAckResponse>.Success();
    }

    private AppStoreServerApiClient GetAppStoreServerApiClientProduction(ApplePaymentOptionSetting applePaymentOptionSetting)
    {
        var keyId = applePaymentOptionSetting.ApplePaymentApiKeyId;
        var issuerId = applePaymentOptionSetting.ApplePaymentIssuerId;
        var bundleId = applePaymentOptionSetting.ApplePaymentBundleId;
        var privateKey = applePaymentOptionSetting.ApplePaymentPrivateKey;
        return new AppStoreServerApiClient(privateKey, keyId, issuerId, bundleId, ApplePayEnvironment.Production, _httpClient);
    }

    private AppStoreServerApiClient GetAppStoreServerApiClientSandbox(ApplePaymentOptionSetting applePaymentOptionSetting)
    {
        var keyId = applePaymentOptionSetting.ApplePaymentApiKeyId;
        var issuerId = applePaymentOptionSetting.ApplePaymentIssuerId;
        var bundleId = applePaymentOptionSetting.ApplePaymentBundleId;
        var privateKey = applePaymentOptionSetting.ApplePaymentPrivateKey;
        return new AppStoreServerApiClient(privateKey, keyId, issuerId, bundleId, ApplePayEnvironment.Sandbox, _httpClient);
    }

    private async Task<GamePlayerOrderEntity?> FindAppleOrderAsync(JWSTransactionDecodedPayload transactionInfo)
    {
        GamePlayerOrderEntity? gamePlayerOrder = null;
        if (!string.IsNullOrWhiteSpace(transactionInfo.TransactionId))
        {
            gamePlayerOrder = await PRepository.GetSingleAsync(m => m.AppleTransactionId == transactionInfo.TransactionId);
        }

        if (gamePlayerOrder == null && !string.IsNullOrWhiteSpace(transactionInfo.OriginalTransactionId))
        {
            gamePlayerOrder = await PRepository.GetSingleAsync(m => m.AppleOriginalTransactionId == transactionInfo.OriginalTransactionId);
        }

        if (gamePlayerOrder == null &&
            !string.IsNullOrWhiteSpace(transactionInfo.AppAccountToken) &&
            Guid.TryParse(transactionInfo.AppAccountToken, out var uuid))
        {
            var orderId = GuidToLong(uuid);
            gamePlayerOrder = await PRepository.GetSingleAsync(m => m.Id == orderId);
        }

        return gamePlayerOrder;
    }

    /// <summary>
    /// 处理Apple Pay交易
    /// </summary>
    /// <param name="transactionInfo">Apple Pay交易信息</param>
    /// <param name="applePaymentOptionSetting">Apple支付配置</param>
    private async Task<bool> AppleConsumptionHandler(JWSTransactionDecodedPayload transactionInfo, ApplePaymentOptionSetting applePaymentOptionSetting)
    {
        if (transactionInfo == null || string.IsNullOrEmpty(transactionInfo.TransactionId))
        {
            return false;
        }

        if (!IsAppleServerApiConfigured(applePaymentOptionSetting))
        {
            LogHelper.Error("Apple Server API 配置不完整，跳过消费信息上报。请在后台配置中设置 ApiKeyId、IssuerId、BundleId、PrivateKey");
            return false;
        }

        var consumptionRequest = new ConsumptionRequest
        {
            CustomerConsented = true,
            DeliveryStatus = DeliveryStatus.DELIVERED,
            RefundPreference = RefundPreference.DECLINE,
            SampleContentProvided = true
        };

        if (transactionInfo.Environment == ApplePayEnvironment.Sandbox)
        {
            // 沙盒模式
            var appStoreServerApiClientSandbox = GetAppStoreServerApiClientSandbox(applePaymentOptionSetting);
            var isSuccess = await appStoreServerApiClientSandbox.SendConsumptionInformation(transactionInfo.TransactionId, consumptionRequest);
            if (isSuccess is false)
            {
                LogHelper.Error($"Apple Pay 交易处理失败 - {transactionInfo.TransactionId}");
            }

            return isSuccess;
        }
        else
        {
            // 生产模式
            var appStoreServerApiClientProduction = GetAppStoreServerApiClientProduction(applePaymentOptionSetting);
            var isSuccess = await appStoreServerApiClientProduction.SendConsumptionInformation(transactionInfo.TransactionId, consumptionRequest);
            if (isSuccess is false)
            {
                LogHelper.Error($"Apple Pay 交易处理失败 - {transactionInfo.TransactionId}");
            }

            return isSuccess;
        }
    }

    private static bool IsAppleServerApiConfigured(ApplePaymentOptionSetting applePaymentOptionSetting)
    {
        return !string.IsNullOrWhiteSpace(applePaymentOptionSetting.ApplePaymentApiKeyId) &&
               !string.IsNullOrWhiteSpace(applePaymentOptionSetting.ApplePaymentIssuerId) &&
               !string.IsNullOrWhiteSpace(applePaymentOptionSetting.ApplePaymentBundleId) &&
               !string.IsNullOrWhiteSpace(applePaymentOptionSetting.ApplePaymentPrivateKey);
    }
}