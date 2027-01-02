using GameFrameX.Core.Logging;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Core.Localization.Errors;
using GameFrameX.Client.Api.Services.PublicCallback;
using Aop.Api.Util;
using GameFrameX.Client.Api.Services;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Json;
using GameFrameX.Payment.AliPay;
using GameFrameX.Client.Api.Integrations.Payment;

namespace GameFrameX.Client.Api.GamePlayerOrder;

public partial class GamePlayerOrderController
{
    /// <summary>支付宝国内结算币种：回调事实以它与订单币种核对。</summary>
    private const string AliPayCurrency = "CNY";

    /// <summary>
    /// 支付宝异步通知
    /// </summary>
    /// <returns></returns>
    [PublicCallbackEndpoint("alipay", "payment")]
    [HttpPost(PaymentCallbackRoute.Template)]
    public async Task<HttpJsonResultData<BaseOperationAckResponse>> NotifyAliPay()
    {
        var data = GetAliPayNotifyParameters();

        ClientRequestTrace.Current?.Step("匹配支付宝配置并验签");
        var aliPayOptionSetting = CallbackVersions.Accept(HttpContext, _paymentChannelFactory.GetOptionSettings("alipay")
            .OfType<AliPayOptionSetting>()
            .Where(setting => VerifyAliPayCallbackSign(data, setting)));
        if (aliPayOptionSetting == null)
        {
            LogHelper.Warning("支付宝支付配置未找到或回调签名验证失败");
            return HttpJsonResultData<BaseOperationAckResponse>.Error(AuthErrorCode.SignatureVerifyFailed, ErrorLocalizer.Localize(AuthErrorCode.SignatureVerifyFailed));
        }

        var tradeStatus = GetAliPayNotifyValue(data, AliPayNotificationFields.TradeStatus);
        if (tradeStatus == "TRADE_SUCCESS" || tradeStatus == "TRADE_FINISHED")
        {
            var outTradeNo = GetAliPayNotifyValue(data, AliPayNotificationFields.MerchantOrderNumber);
            if (!TryParsePaymentId(outTradeNo, out var orderId) ||
                GetAliPayNotifyValue(data, AliPayNotificationFields.PassbackParameters) != outTradeNo ||
                GetAliPayNotifyValue(data, "app_id") != aliPayOptionSetting.GetApplicationIdentifier() || // c406-keep（D2.5 支付宝原始通知 app_id 字段，C426 历史协议键）
                string.IsNullOrWhiteSpace(GetAliPayNotifyValue(data, AliPayNotificationFields.TransactionNumber)))
            {
                LogHelper.Warning($"支付宝回调订单号无效 - {outTradeNo}");
                return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
            }

            using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
            {
                var httpJsonResult = HttpJsonResultData<BaseOperationAckResponse>.Success();
                ClientRequestTrace.Current?.Step("查询渠道订单");
                var gamePlayerOrder = await PRepository.GetSingleAsync(m => m.Id == orderId, cts.Token);
                ClientRequestTrace.Current?.Step("核对回调订单归属");
                if (!await CommerceOwnership.OrderMatchesAsync(PRepository.AsSugarClient(), HttpContext, gamePlayerOrder))
                {
                    LogHelper.InfoConsole($"订单信息找不到 - {orderId}");
                    return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                }

                // 金额与渠道事实交给统一支付确认核心精确核对（total_amount 元 → 分，小数部分非零直接拒绝）。
                var totalAmountStr = GetAliPayNotifyValue(data, AliPayNotificationFields.TotalAmount);
                if (!decimal.TryParse(totalAmountStr, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var totalAmountYuan))
                {
                    LogHelper.Warning($"支付宝回调金额格式无效 - orderId:{orderId}, total_amount:{totalAmountStr}");
                    Response.StatusCode = 400;
                    return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                }

                ClientRequestTrace.Current?.Step("查询支付角色");
                var gamePlayerEntity = await _gamePlayerService.GetAsync(m => m.Id == long.Parse(gamePlayerOrder.PlayerId));
                if (gamePlayerEntity == null)
                {
                    LogHelper.InfoConsole($"用户角色ID不存在 - {orderId}");
                    return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                }

                ClientRequestTrace.Current?.Step("解析回调分包");
                var package = await CommerceOwnership.CallbackPackageAsync(PRepository.AsSugarClient(), HttpContext);
                if (package == null)
                {
                    LogHelper.Warning($"支付宝回调分包无效 - orderId:{orderId}");
                    Response.StatusCode = 400;
                    return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                }

                // 认领、金额、归属、状态推进与意图创建都走统一支付确认核心；适配层只保留验签、回执解析与应答契约。
                var fact = new GamePlayerOrderPaymentFact
                {
                    Channel = "alipay",
                    MerchantScope = gamePlayerOrder.MerchantScope ?? string.Empty,
                    SourcePackageId = package.Id,
                    OutTradeNo = gamePlayerOrder.OrderId,
                    ProviderTransactionId = GetAliPayNotifyValue(data, AliPayNotificationFields.TransactionNumber),
                    AmountYuan = totalAmountYuan,
                    Currency = AliPayCurrency,
                    RawPayloadJson = JsonHelper.Serialize(new { outTradeNo, totalAmountStr })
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
                    LogHelper.Warning($"支付宝回调支付确认未通过 - orderId:{orderId}, result={outcome.Result}, reason={outcome.Reason}");
                    Response.StatusCode = 400;
                    return HttpJsonResultData<BaseOperationAckResponse>.Error(CommonErrorCode.ParameterValidationFailed, ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed));
                }

                // 发货：并发回调由核心的认领竞争仲裁，账本按意图键幂等，不会重复发放。
                httpJsonResult = await SendOutGoods(outcome.Order ?? gamePlayerOrder);
                return httpJsonResult;
            }
        }

        return HttpJsonResultData<BaseOperationAckResponse>.Success();
    }

    /// <summary>
    /// 验证支付宝回调签名
    /// 使用支付宝官方 RSA/RSA2 签名算法验证回调参数的完整性
    /// </summary>
    private bool VerifyAliPayCallbackSign(IDictionary<string, string> data, AliPayOptionSetting aliPayOptionSetting)
    {
        if (!data.TryGetValue(AliPayNotificationFields.Signature, out var sign) || string.IsNullOrWhiteSpace(sign))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(aliPayOptionSetting.AliPayPublicKey))
        {
            LogHelper.Warning("支付宝公钥未配置，无法验证回调签名");
            return false;
        }

        var signType = GetAliPayNotifyValue(data, AliPayNotificationFields.SignatureType);
        if (string.IsNullOrWhiteSpace(signType))
        {
            signType = aliPayOptionSetting.AliPaySignType;
        }

        return AlipaySignature.RSACheckV1(
            data,
            aliPayOptionSetting.AliPayPublicKey,
            aliPayOptionSetting.AliPayCharset,
            signType,
            false);
    }

    private Dictionary<string, string> GetAliPayNotifyParameters()
    {
        if (Request.HasFormContentType)
        {
            return Request.Form.ToDictionary(x => x.Key, x => x.Value.ToString());
        }

        return Request.Query.ToDictionary(x => x.Key, x => x.Value.ToString());
    }

    private static string GetAliPayNotifyValue(IDictionary<string, string> data, string key)
    {
        return data.TryGetValue(key, out var value) ? value : string.Empty;
    }
}