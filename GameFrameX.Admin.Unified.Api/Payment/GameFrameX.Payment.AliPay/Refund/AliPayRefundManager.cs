// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
//
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using System.Globalization;
using Aop.Api;
using Aop.Api.Domain;
using Aop.Api.Request;
using GameFrameX.Foundation.Logger;
using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.Abstract.Models;

namespace GameFrameX.Payment.AliPay.Refund;

/// <summary>
/// 支付宝退款管理器：通过统一收单交易退款（alipay.trade.refund）发起退款，通过退款查询（alipay.trade.fastpay.refund.query）查询退款状态。
/// <para>全额退款：退款请求号 out_request_no 取商户订单号，同一订单重复退款时支付宝按幂等语义返回原退款结果。</para>
/// <para>支付宝 SDK 为同步调用，本管理器将其包装为已完成的 Task 返回。</para>
/// </summary>
/// <remarks>
/// Alipay refund manager: initiates refunds through the unified trade refund API (alipay.trade.refund) and queries refund status through the refund query API (alipay.trade.fastpay.refund.query).
/// <para>Full refund: the refund request number out_request_no is the merchant order number, so a repeated refund of the same order makes Alipay return the original refund result idempotently.</para>
/// <para>The Alipay SDK is synchronous; this manager wraps its calls in completed tasks.</para>
/// </remarks>
public sealed class AliPayRefundManager : IRefundManager
{
    /// <summary>
    /// 支付渠道名称。
    /// </summary>
    /// <remarks>
    /// Gets the payment channel name, used as the routing key of the refund manager.
    /// </remarks>
    /// <value>支付渠道名称 / Payment channel name</value>
    public string ChannelName
    {
        get { return "alipay"; }
    }

    /// <summary>
    /// 获取是否支持商家主动发起退款；支付宝支持。
    /// </summary>
    /// <remarks>
    /// Gets a value indicating whether the merchant can initiate refunds proactively; Alipay supports it.
    /// </remarks>
    /// <value>是否支持主动退款 / Whether proactive refunds are supported</value>
    public bool SupportsProactiveRefund
    {
        get { return true; }
    }

    /// <summary>
    /// 发起支付宝全额退款：按商户订单号退款，金额由最小货币单位（分）换算为两位小数的元字符串，描述为空时使用默认退款原因。
    /// 配置类型不匹配或商户订单号为空时返回携带错误信息的失败结果；支付宝返回错误时失败结果附带渠道原始响应。
    /// 本方法不使用 <paramref name="httpClient"/>。
    /// </summary>
    /// <remarks>
    /// Initiates a full Alipay refund: refunds by merchant order number, converts the amount from minor currency units (cents) to a yuan string with two decimals, and uses a default reason when the description is empty.
    /// Returns a failed result carrying the error message when the option setting type mismatches or the merchant order number is empty; when Alipay returns an error, the failed result carries the raw channel response.
    /// <paramref name="httpClient"/> is not used.
    /// </remarks>
    /// <param name="context">退款上下文 / Refund order context</param>
    /// <param name="optionSetting">支付配置，必须是 <see cref="AliPayOptionSetting"/> / Payment option setting; must be an <see cref="AliPayOptionSetting"/></param>
    /// <param name="httpClient">HTTP客户端；本实现不使用 / HTTP client; not used by this implementation</param>
    /// <returns>退款发起结果，成功时携带支付宝交易号与渠道原始响应 / The refund initiation result, which carries the Alipay trade number and the raw channel response on success</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="context"/> 或 <paramref name="optionSetting"/> 为 null 时抛出 / Thrown when <paramref name="context"/> or <paramref name="optionSetting"/> is null</exception>
    public Task<PaymentChannelRefundResponse> RefundAsync(RefundOrderContext context, IPaymentOptionSetting optionSetting, HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(optionSetting);
        ArgumentNullException.ThrowIfNull(context);

        if (optionSetting is not AliPayOptionSetting settings)
        {
            return Task.FromResult(PaymentChannelRefundResponse.Fail("支付宝退款配置类型错误"));
        }

        if (string.IsNullOrWhiteSpace(context.OutTradeNo))
        {
            return Task.FromResult(PaymentChannelRefundResponse.Fail("支付宝退款失败：商户订单号（outTradeNo）为空"));
        }

        try
        {
            IAopClient client = new DefaultAopClient(
                settings.AliPayGatewayUrl,
                settings.AliPayAppId,
                NormalizePrivateKey(settings.AliPayMerchantPrivateKey),
                settings.AliPayFormat,
                "1.0",
                settings.AliPaySignType,
                settings.AliPayPublicKey,
                settings.AliPayCharset,
                false);

            var request = new AlipayTradeRefundRequest();
            var model = new AlipayTradeRefundModel
            {
                OutTradeNo = context.OutTradeNo,
                RefundAmount = FormatAmount(context.Amount),
                RefundReason = string.IsNullOrWhiteSpace(context.Description) ? "商家退款" : context.Description,
                // 全额退款幂等键：同单号重复退款（如管理员重试）支付宝按幂等语义返回原退款结果
                OutRequestNo = context.OutTradeNo,
            };
            request.SetBizModel(model);

            var response = client.Execute(request);
            if (response.IsError)
            {
                LogHelper.Error($"支付宝退款失败: {response.Code} {response.Msg} {response.SubCode} {response.SubMsg}");
                return Task.FromResult(PaymentChannelRefundResponse.Fail(
                    $"支付宝退款失败: {response.SubMsg ?? response.Msg} (code={response.Code}, subCode={response.SubCode})", response.Body));
            }

            return Task.FromResult(PaymentChannelRefundResponse.Success(response.TradeNo ?? string.Empty, response.Body));
        }
        catch (Exception ex)
        {
            LogHelper.Error("支付宝退款异常", ex);
            return Task.FromResult(PaymentChannelRefundResponse.Fail($"支付宝退款异常: {ex.Message}"));
        }
    }

    /// <summary>
    /// 查询支付宝退款状态（alipay.trade.fastpay.refund.query）：按商户订单号与退款请求号查询，二者均取自退款上下文的商户订单号，并在提供时附带支付宝交易号。
    /// 退款状态为 REFUND_SUCCESS 时归一为已退款，其余状态归一为未知；支付宝返回交易或退款不存在时归一为无退款记录并视为查询成功。
    /// 配置类型不匹配或商户订单号为空时返回失败结果。
    /// </summary>
    /// <remarks>
    /// Queries the Alipay refund status (alipay.trade.fastpay.refund.query): queries by merchant order number and refund request number, both taken from the merchant order number of the refund context, and adds the Alipay trade number when provided.
    /// The status REFUND_SUCCESS is normalized to refunded and any other status to unknown; when Alipay reports that the trade or the refund does not exist, the status is normalized to none and the query counts as successful.
    /// Returns a failed result when the option setting type mismatches or the merchant order number is empty.
    /// </remarks>
    /// <param name="context">退款上下文 / Refund order context</param>
    /// <param name="optionSetting">支付配置，必须是 <see cref="AliPayOptionSetting"/> / Payment option setting; must be an <see cref="AliPayOptionSetting"/></param>
    /// <param name="httpClient">HTTP客户端；本实现不使用 / HTTP client; not used by this implementation</param>
    /// <returns>退款查询结果；失败时携带错误信息 / The refund query result, which carries the error message on failure</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="context"/> 或 <paramref name="optionSetting"/> 为 null 时抛出 / Thrown when <paramref name="context"/> or <paramref name="optionSetting"/> is null</exception>
    public Task<PaymentChannelRefundQueryResponse> QueryRefundAsync(RefundOrderContext context, IPaymentOptionSetting optionSetting, HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(optionSetting);
        ArgumentNullException.ThrowIfNull(context);

        if (optionSetting is not AliPayOptionSetting settings)
        {
            return Task.FromResult(PaymentChannelRefundQueryResponse.Fail("支付宝退款查询配置类型错误"));
        }

        if (string.IsNullOrWhiteSpace(context.OutTradeNo))
        {
            return Task.FromResult(PaymentChannelRefundQueryResponse.Fail("支付宝退款查询失败：商户订单号（outTradeNo）为空"));
        }

        try
        {
            IAopClient client = new DefaultAopClient(
                settings.AliPayGatewayUrl,
                settings.AliPayAppId,
                NormalizePrivateKey(settings.AliPayMerchantPrivateKey),
                settings.AliPayFormat,
                "1.0",
                settings.AliPaySignType,
                settings.AliPayPublicKey,
                settings.AliPayCharset,
                false);

            var request = new AlipayTradeFastpayRefundQueryRequest();
            var model = new AlipayTradeFastpayRefundQueryModel
            {
                OutTradeNo = context.OutTradeNo,
                OutRequestNo = context.OutTradeNo,
                TradeNo = context.TransactionId,
            };
            request.SetBizModel(model);

            var response = client.Execute(request);
            if (response.IsError)
            {
                // ACQ.TRADE_NOT_EXIST：退款不存在（未发起过退款），归一为 None 而非查询失败
                if (string.Equals(response.SubCode, "ACQ.TRADE_NOT_EXIST", StringComparison.Ordinal) || string.Equals(response.SubCode, "ACQ.REFUND_NOT_EXIST", StringComparison.Ordinal))
                {
                    return Task.FromResult(PaymentChannelRefundQueryResponse.Success(RefundChannelStatusEnum.None, response.Body));
                }

                LogHelper.Error($"支付宝退款查询失败: {response.Code} {response.Msg} {response.SubCode} {response.SubMsg}");
                return Task.FromResult(PaymentChannelRefundQueryResponse.Fail(
                    $"支付宝退款查询失败: {response.SubMsg ?? response.Msg} (code={response.Code}, subCode={response.SubCode})", response.Body));
            }

            var status = string.Equals(response.RefundStatus, "REFUND_SUCCESS", StringComparison.Ordinal) ? RefundChannelStatusEnum.Refunded : RefundChannelStatusEnum.Unknown;
            return Task.FromResult(PaymentChannelRefundQueryResponse.Success(status, response.Body));
        }
        catch (Exception ex)
        {
            LogHelper.Error("支付宝退款查询异常", ex);
            return Task.FromResult(PaymentChannelRefundQueryResponse.Fail($"支付宝退款查询异常: {ex.Message}"));
        }
    }

    /// <summary>
    /// 发送消费信息。支付宝不提供该能力，本方法始终返回失败结果。
    /// </summary>
    /// <remarks>
    /// Sends consumption information. Alipay does not provide this capability, so this method always returns a failed result.
    /// </remarks>
    /// <param name="context">退款上下文；本实现不使用 / Refund order context; not used by this implementation</param>
    /// <param name="optionSetting">支付配置；本实现不使用 / Payment option setting; not used by this implementation</param>
    /// <param name="httpClient">HTTP客户端；本实现不使用 / HTTP client; not used by this implementation</param>
    /// <returns>始终为失败的退款结果 / Always a failed refund result</returns>
    public Task<PaymentChannelRefundResponse> SendConsumptionInformationAsync(RefundOrderContext context, IPaymentOptionSetting optionSetting, HttpClient httpClient)
    {
        return Task.FromResult(PaymentChannelRefundResponse.Fail("支付宝不支持消费信息上报（该能力仅 Apple App Store Server API 提供）"));
    }

    /// <summary>
    /// 金额格式化：将最小货币单位（分）换算为两位小数的元字符串，与下单使用同一口径。
    /// </summary>
    /// <remarks>
    /// Formats the amount: converts minor currency units (cents) to a yuan string with two decimals, the same convention as order creation.
    /// </remarks>
    /// <param name="amountInCents">以分表示的金额 / Amount in cents</param>
    /// <returns>两位小数的元金额字符串 / The amount as a yuan string with two decimals</returns>
    private static string FormatAmount(uint amountInCents)
    {
        return (amountInCents / 100m).ToString("0.00", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// 商户私钥归一化：去掉 PEM 头尾与所有空白字符，与下单使用同一口径。
    /// </summary>
    /// <remarks>
    /// Normalizes the merchant private key by stripping the PEM header and footer and all whitespace, the same convention as order creation.
    /// </remarks>
    /// <param name="privateKey">原始商户私钥 / Raw merchant private key</param>
    /// <returns>归一化后的商户私钥 / The normalized merchant private key</returns>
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
}
