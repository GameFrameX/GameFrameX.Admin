// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
//
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.Abstract.Models;
using GameFrameX.Payment.Google.Option;

namespace GameFrameX.Payment.Google.Refund;

/// <summary>
/// Google Play 退款管理器。Android Publisher API 没有商家主动退款端点（退款在 Google Play Console 或由 Google 支持处理），
/// 因此主动退款与消费信息上报都返回显式失败结果；退款状态通过已作废交易查询判断。
/// </summary>
/// <remarks>
/// Google Play refund manager. The Android Publisher API has no merchant-initiated refund endpoint (refunds are handled in the Google Play Console or by Google support),
/// so proactive refunds and consumption information reports both return an explicit failure result; the refund status is derived from the voided purchase query.
/// </remarks>
public sealed class GoogleRefundManager : IRefundManager
{
    /// <summary>
    /// 支付渠道名称，固定为 "google"，与 <see cref="GooglePaymentOptionSetting"/> 上的渠道标注一致。
    /// </summary>
    /// <remarks>
    /// Gets the payment channel name, which is fixed to "google" and aligned with the channel attribute on <see cref="GooglePaymentOptionSetting"/>.
    /// </remarks>
    /// <value>支付渠道名称 / Payment channel name</value>
    public string ChannelName
    {
        get { return "google"; }
    }

    /// <summary>
    /// 是否支持商家主动发起退款。Google Play 官方未提供退款接口，固定为 false。
    /// </summary>
    /// <remarks>
    /// Gets a value indicating whether merchant-initiated refunds are supported. Google Play offers no refund API, so this is always false.
    /// </remarks>
    /// <value>固定为 <c>false</c> / Always <c>false</c></value>
    public bool SupportsProactiveRefund
    {
        get { return false; }
    }

    /// <summary>
    /// 发起商家主动退款。Google Play 官方无退款接口，始终返回携带说明的失败结果，不调用任何接口。
    /// </summary>
    /// <remarks>
    /// Initiates a merchant refund. Google Play offers no refund API, so this always returns a failed result carrying an explanation and calls no API.
    /// </remarks>
    /// <param name="context">渠道退款入参聚合；不能为 null / Refund input aggregate; must not be null</param>
    /// <param name="optionSetting">渠道支付配置，当前实现未使用 / Channel option setting, currently unused</param>
    /// <param name="httpClient">HTTP 客户端，当前实现未使用 / HTTP client, currently unused</param>
    /// <returns>始终为失败的退款发起结果 / Always a failed refund initiation result</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="context"/> 为 null 时抛出 / Thrown when <paramref name="context"/> is null</exception>
    public Task<PaymentChannelRefundResponse> RefundAsync(RefundOrderContext context, IPaymentOptionSetting optionSetting, HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(context);

        return Task.FromResult(PaymentChannelRefundResponse.Fail(
            "Google Play 不支持商家主动发起退款（官方未提供退款 API，需在 Google Play Console 或由 Google 用户支持处理）；可通过作废交易查询确认退款状态"));
    }

    /// <summary>
    /// 查询 Google 侧退款状态：拉取应用的已作废交易，与 <see cref="RefundOrderContext.TransactionId"/> 逐条比较购买令牌，命中则归一为
    /// <see cref="RefundChannelStatusEnum.Refunded"/>，未命中归一为 <see cref="RefundChannelStatusEnum.None"/> 并在原始响应里注明口径。
    /// 比较只针对购买令牌：传入 Google 订单号时不会命中，结果只代表“未按购买令牌命中”，不代表确定未退款。
    /// 配置类型不符、包名缺失或查询异常都返回失败结果，不抛出。
    /// </summary>
    /// <remarks>
    /// Queries the refund status on the Google side: the voided purchases of the application are fetched and each purchase token is compared with <see cref="RefundOrderContext.TransactionId"/>.
    /// A hit is normalized to <see cref="RefundChannelStatusEnum.Refunded"/>; no hit is normalized to <see cref="RefundChannelStatusEnum.None"/> with the comparison rule stated in the raw response.
    /// The comparison only covers purchase tokens: a Google order number never hits, so the result means "no hit by purchase token" rather than "certainly not refunded".
    /// A wrong option setting type, a missing package name or a query failure returns a failed result instead of throwing.
    /// </remarks>
    /// <param name="context">渠道退款入参聚合，使用其中的渠道交易号；不能为 null / Refund input aggregate whose channel transaction ID is used; must not be null</param>
    /// <param name="optionSetting">渠道支付配置，必须是 <see cref="GooglePaymentOptionSetting"/>；不能为 null / Channel option setting, which must be a <see cref="GooglePaymentOptionSetting"/>; must not be null</param>
    /// <param name="httpClient">HTTP 客户端，当前实现未使用 / HTTP client, currently unused</param>
    /// <returns>退款状态查询结果；失败时携带错误消息 / The refund status query result, which carries the error message on failure</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="context"/> 或 <paramref name="optionSetting"/> 为 null 时抛出 / Thrown when <paramref name="context"/> or <paramref name="optionSetting"/> is null</exception>
    public async Task<PaymentChannelRefundQueryResponse> QueryRefundAsync(RefundOrderContext context, IPaymentOptionSetting optionSetting, HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(optionSetting);
        ArgumentNullException.ThrowIfNull(context);

        if (optionSetting is not GooglePaymentOptionSetting settings)
        {
            return PaymentChannelRefundQueryResponse.Fail("Google 退款查询配置类型错误");
        }

        if (string.IsNullOrWhiteSpace(settings.GooglePaymentPackageName))
        {
            return PaymentChannelRefundQueryResponse.Fail("Google 退款查询失败：应用包名（GooglePaymentPackageName）未配置");
        }

        try
        {
            using (var publisher = new GooglePlayApiManager(settings))
            {
                var voidedPurchases = await publisher.GetVoidedPurchasesAsync(settings.GooglePaymentPackageName);

                foreach (var voidedPurchase in voidedPurchases)
                {
                    // 只能按购买令牌匹配：已作废交易不含可用于比对的其它订单标识。
                    if (voidedPurchase.PurchaseToken == context.TransactionId)
                    {
                        return PaymentChannelRefundQueryResponse.Success(RefundChannelStatusEnum.Refunded,
                            $"purchaseToken 命中已作废交易：transactionId={context.TransactionId}, voidedTimeMillis={voidedPurchase.VoidedTimeMillis}, voidedReason={voidedPurchase.VoidedReason}");
                    }
                }

                return PaymentChannelRefundQueryResponse.Success(RefundChannelStatusEnum.None,
                    $"未在已作废交易中命中 transactionId={context.TransactionId}（注意：Google 按.purchaseToken 匹配，订单未持久化 purchaseToken 时该查询无法精确判断）");
            }
        }
        catch (Exception ex)
        {
            return PaymentChannelRefundQueryResponse.Fail($"Google 作废交易查询失败: {ex.Message}");
        }
    }

    /// <summary>
    /// 发送消费信息。Google Play 不提供该能力，始终返回携带说明的失败结果，不调用任何接口。
    /// </summary>
    /// <remarks>
    /// Sends consumption information. Google Play does not offer this capability, so this always returns a failed result carrying an explanation and calls no API.
    /// </remarks>
    /// <param name="context">渠道退款入参聚合，当前实现未使用 / Refund input aggregate, currently unused</param>
    /// <param name="optionSetting">渠道支付配置，当前实现未使用 / Channel option setting, currently unused</param>
    /// <param name="httpClient">HTTP 客户端，当前实现未使用 / HTTP client, currently unused</param>
    /// <returns>始终为失败的消费信息上报结果 / Always a failed consumption information report result</returns>
    public Task<PaymentChannelRefundResponse> SendConsumptionInformationAsync(RefundOrderContext context, IPaymentOptionSetting optionSetting, HttpClient httpClient)
    {
        return Task.FromResult(PaymentChannelRefundResponse.Fail("Google Play 不支持消费信息上报（该能力仅 Apple App Store Server API 提供）"));
    }
}
