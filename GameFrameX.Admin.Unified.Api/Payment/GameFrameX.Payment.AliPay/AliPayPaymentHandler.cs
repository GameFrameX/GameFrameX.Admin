using System.Globalization;
using Aop.Api;
using Aop.Api.Domain;
using Aop.Api.Request;
using GameFrameX.Foundation.Json;
using GameFrameX.Foundation.Logger;
using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.Abstract.Interface;
using GameFrameX.Payment.Abstract.Models;

namespace GameFrameX.Payment.AliPay;

/// <summary>
/// 支付宝支付渠道处理器：通过支付宝 APP 支付下单接口生成客户端调起所需的订单信息，并以主动查单的方式验证支付结果。
/// 所有失败都以失败结果返回，不向调用方抛出渠道或网络异常。
/// </summary>
/// <remarks>
/// Alipay payment channel handler: creates the order information that the client needs to invoke Alipay APP payment, and verifies the payment result by actively querying the order.
/// Every failure is returned as a failed result; channel and network exceptions are not thrown to the caller.
/// </remarks>
public class AliPayPaymentHandler : IPaymentChannelHandler
{
    /// <summary>
    /// 支付渠道名称。
    /// </summary>
    /// <remarks>
    /// Gets the payment channel name, used as the routing key of the handler.
    /// </remarks>
    /// <value>支付渠道名称 / Payment channel name</value>
    public string ChannelName
    {
        get { return "alipay"; }
    }

    /// <summary>
    /// 创建订单：以 APP 支付（alipay.trade.app.pay）生成已签名的调起参数串，订单金额按最小货币单位（分）换算为两位小数的元字符串，
    /// 订单号用作商户订单号，支付超时为 30 分钟。配置类型不匹配、必填配置缺失或支付宝返回错误时返回携带错误信息的失败结果。
    /// 本方法不使用 <paramref name="input"/>、<paramref name="user"/> 与 <paramref name="httpClient"/>。
    /// </summary>
    /// <remarks>
    /// Creates an order: builds the signed parameter string for APP payment (alipay.trade.app.pay), converts the order amount from minor currency units (cents) to a yuan string with two decimals,
    /// uses the order ID as the merchant order number and sets the payment timeout to 30 minutes. Returns a failed result carrying the error message when the option setting type mismatches,
    /// a required setting is missing or Alipay returns an error.
    /// <paramref name="input"/>, <paramref name="user"/> and <paramref name="httpClient"/> are not used.
    /// </remarks>
    /// <param name="entity">订单实体 / Order entity</param>
    /// <param name="input">渠道特定的下单输入参数；本实现不使用 / Channel-specific order creation input; not used by this implementation</param>
    /// <param name="user">下单用户信息；本实现不使用 / Purchasing user information; not used by this implementation</param>
    /// <param name="httpClient">HTTP客户端；本实现不使用 / HTTP client; not used by this implementation</param>
    /// <param name="optionSetting">支付配置，必须是 <see cref="AliPayOptionSetting"/> / Payment option setting; must be an <see cref="AliPayOptionSetting"/></param>
    /// <returns>订单创建结果，成功时 Token 为已签名的调起参数串；失败时携带错误信息 / The order creation result, whose Token is the signed parameter string on success and which carries the error message on failure</returns>
    public Task<PaymentChannelCreateOrderResponse> CreateOrderAsync(IGameOrderBase entity, object input, object user, HttpClient httpClient, IPaymentOptionSetting optionSetting)
    {
        var settings = optionSetting as AliPayOptionSetting;
        if (settings == null)
        {
            return Task.FromResult(PaymentChannelCreateOrderResponse.Fail("配置类型错误"));
        }

        try
        {
            var validationError = ValidateSettings(settings);
            if (!string.IsNullOrEmpty(validationError))
            {
                return Task.FromResult(PaymentChannelCreateOrderResponse.Fail(validationError));
            }

            var merchantPrivateKey = NormalizePrivateKey(settings.AliPayMerchantPrivateKey);
            IAopClient client = new DefaultAopClient(settings.AliPayGatewayUrl, settings.AliPayAppId, merchantPrivateKey, settings.AliPayFormat, "1.0", settings.AliPaySignType, settings.AliPayPublicKey, settings.AliPayCharset, false);

            var request = new AlipayTradeAppPayRequest();
            var model = new AlipayTradeAppPayModel
            {
                Body = entity.Sku,
                Subject = entity.Sku,
                OutTradeNo = entity.OrderId,
                TimeoutExpress = "30m",
                TotalAmount = FormatAmount(entity.Amount),
                ProductCode = settings.AliPayProductCode,
                PassbackParams = JsonHelper.Serialize(new
                {
                    playerId = entity.PlayerId,
                    entity.AreaId,
                    entity.OrderId,
                }),
            };

            request.SetBizModel(model);
            request.SetNotifyUrl(settings.AliPayNotifyUrl);
            request.SetReturnUrl(settings.AliPayReturnUrl);

            var response = client.SdkExecute(request);
            if (response.IsError)
            {
                LogHelper.Error($"支付宝下单失败: {response.Code} {response.Msg} {response.SubCode} {response.SubMsg}");
                return Task.FromResult(PaymentChannelCreateOrderResponse.Fail($"支付宝下单失败: {response.SubMsg ?? response.Msg}"));
            }

            var output = new AlipayCreateOrderResponse
            {
                IsNeedPay = true,
                OrderId = entity.OrderId,
                Sku = entity.Sku,
                PlayerId = entity.PlayerId,
                Token = response.Body,
            };

            return Task.FromResult(PaymentChannelCreateOrderResponse.Success(entity, output));
        }
        catch (Exception ex)
        {
            LogHelper.Error("支付宝创建订单异常", ex);
            return Task.FromResult(PaymentChannelCreateOrderResponse.Fail($"支付宝创建订单异常: {ex.Message}"));
        }
    }

    /// <summary>
    /// 验证支付回执：不解析通知报文，而是按商户订单号主动查询支付宝订单（alipay.trade.query），
    /// 交易状态为 TRADE_SUCCESS 或 TRADE_FINISHED 时视为支付成功，其余状态返回携带当前状态的失败结果。
    /// 验证结果中的金额取订单实体的金额（分换算为元），未与支付宝返回的金额比对。配置类型不匹配或查询异常时同样返回失败结果。
    /// </summary>
    /// <remarks>
    /// Verifies the payment receipt: instead of parsing the notification body, it actively queries the Alipay order by merchant order number (alipay.trade.query).
    /// The payment counts as successful when the trade status is TRADE_SUCCESS or TRADE_FINISHED; any other status returns a failed result carrying the current status.
    /// The amount in the verification result is taken from the order entity (cents converted to yuan) and is not compared with the amount returned by Alipay. A mismatched option setting type or a query exception also returns a failed result.
    /// </remarks>
    /// <param name="entity">订单实体，其订单号作为查询用的商户订单号 / Order entity whose order ID is used as the merchant order number of the query</param>
    /// <param name="transactionData">交易数据；本实现不使用 / Transaction data; not used by this implementation</param>
    /// <param name="httpClient">HTTP客户端；本实现不使用 / HTTP client; not used by this implementation</param>
    /// <param name="optionSetting">支付配置，必须是 <see cref="AliPayOptionSetting"/> / Payment option setting; must be an <see cref="AliPayOptionSetting"/></param>
    /// <returns>验证结果；失败时携带错误信息 / The verification result, which carries the error message on failure</returns>
    public Task<PaymentChannelVerifyReceiptResponse> VerifyReceiptAsync(IGameOrderBase entity, ITransactionData transactionData, HttpClient httpClient, IPaymentOptionSetting optionSetting)
    {
        var settings = optionSetting as AliPayOptionSetting;
        if (settings == null)
        {
            return Task.FromResult(new PaymentChannelVerifyReceiptResponse { IsSuccess = false, ErrorMessage = "配置类型错误", });
        }

        try
        {
            IAopClient client = new DefaultAopClient(
                settings.AliPayGatewayUrl,
                settings.AliPayAppId,
                settings.AliPayMerchantPrivateKey,
                settings.AliPayFormat,
                "1.0",
                settings.AliPaySignType,
                settings.AliPayPublicKey,
                settings.AliPayCharset,
                false
            );

            var request = new AlipayTradeQueryRequest();
            request.BizContent = JsonHelper.Serialize(new
            {
                out_trade_no = entity.OrderId,
            });

            var response = client.Execute(request);

            if (response.IsError)
            {
                LogHelper.Error($"支付宝查询订单失败: {response.Code} {response.Msg} {response.SubCode} {response.SubMsg}");
                return Task.FromResult(new PaymentChannelVerifyReceiptResponse { IsSuccess = false, ErrorMessage = $"查询失败: {response.SubMsg ?? response.Msg}", });
            }

            // 交易状态：WAIT_BUYER_PAY（交易创建，等待买家付款）、TRADE_CLOSED（未付款交易超时关闭，或支付完成后全额退款）、TRADE_SUCCESS（交易支付成功）、TRADE_FINISHED（交易结束，不可退款）
            if (response.TradeStatus == "TRADE_SUCCESS" || response.TradeStatus == "TRADE_FINISHED")
            {
                var result = new AliPayVerifyReceiptResponse
                {
                    IsSuccess = true,
                    OrderId = entity.OrderId,
                    Sku = entity.Sku,
                    PlayerId = entity.PlayerId,
                    ChannelTransactionId = response.TradeNo ?? string.Empty,
                    MerchantOrderId = entity.OrderId,
                    AccountId = entity.AccountId,
                    Amount = entity.Amount / 100m,
                    Currency = entity.Country,
                    IsSandbox = entity.IsSandbox,
                    OrderStatus = response.TradeStatus,
                    IdempotencyKey = response.TradeNo ?? entity.OrderId,
                    TradeNo = response.TradeNo ?? string.Empty, // 支付宝交易号
                };
                return Task.FromResult(PaymentChannelVerifyReceiptResponse.Success(entity, result));
            }

            return Task.FromResult(PaymentChannelVerifyReceiptResponse.Fail($"订单状态: {response.TradeStatus}"));
        }
        catch (Exception ex)
        {
            LogHelper.Error("支付宝验证订单异常", ex);
            return Task.FromResult(PaymentChannelVerifyReceiptResponse.Fail($"验证异常: {ex.Message}"));
        }
    }

    /// <summary>
    /// 校验下单所需的必填配置。
    /// </summary>
    /// <remarks>
    /// Validates the option settings required for creating an order.
    /// </remarks>
    /// <param name="settings">支付配置 / Payment option setting</param>
    /// <returns>第一项缺失配置的提示；全部就绪时为空字符串 / The message of the first missing setting, or an empty string when all are present</returns>
    private static string ValidateSettings(AliPayOptionSetting settings)
    {
        if (string.IsNullOrWhiteSpace(settings.AliPayAppId))
        {
            return "支付宝 AppId 未配置";
        }

        if (string.IsNullOrWhiteSpace(settings.AliPayMerchantPrivateKey))
        {
            return "支付宝商户私钥未配置";
        }

        if (string.IsNullOrWhiteSpace(settings.AliPayPublicKey))
        {
            return "支付宝公钥未配置";
        }

        if (string.IsNullOrWhiteSpace(settings.AliPayNotifyUrl))
        {
            return "支付宝异步通知地址未配置";
        }

        if (string.IsNullOrWhiteSpace(settings.AliPayReturnUrl))
        {
            return "支付宝同步跳转地址未配置";
        }

        return string.Empty;
    }

    private static string NormalizePrivateKey(string privateKey)
    {
        return privateKey
               .Replace("-----BEGIN PRIVATE KEY-----", "")
               .Replace("-----END PRIVATE KEY-----", "")
               .Replace("-----BEGIN RSA PRIVATE KEY-----", "")
               .Replace("-----END RSA PRIVATE KEY-----", "")
               .Replace("\r", "")
               .Replace("\n", "")
               .Replace(" ", "");
    }

    private static string FormatAmount(long amountInCents)
    {
        return (amountInCents / 100m).ToString("0.00", CultureInfo.InvariantCulture);
    }
}