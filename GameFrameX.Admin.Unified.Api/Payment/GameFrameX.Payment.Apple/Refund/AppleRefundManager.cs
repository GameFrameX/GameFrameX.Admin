// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
//
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.Abstract.Models;
using GameFrameX.Payment.Apple.AppStoreServer;
using GameFrameX.Payment.Apple.AppStoreServer.Models;
using GameFrameX.Payment.Apple.Option;

namespace GameFrameX.Payment.Apple.Refund;

/// <summary>
/// Apple 退款管理器。Apple 的退款由用户发起、App Store 裁决，没有供商家发起退款的接口，
/// 因此 <see cref="RefundAsync"/> 固定返回失败结果。
/// <para>支持的能力只有两项，都通过 App Store Server API 完成：按交易号查询退款历史，
/// 以及在用户申请退款时上报消费信息以协助 Apple 裁决。</para>
/// </summary>
/// <remarks>
/// <para>Apple refund manager. Refunds are requested by the user and decided by the App Store, and Apple offers no API for a merchant to initiate a refund, so <see cref="RefundAsync"/> always returns a failed result.</para>
/// <para>Only two capabilities are supported, both through the App Store Server API: looking up the refund history by transaction ID, and reporting consumption information when the user requests a refund to help Apple decide.</para>
/// </remarks>
public sealed class AppleRefundManager : IRefundManager
{
    /// <summary>
    /// 获取支付渠道名称，固定为 <c>apple</c>。
    /// </summary>
    /// <remarks>
    /// Gets the payment channel name, which is always <c>apple</c>.
    /// </remarks>
    /// <value>支付渠道名称 / Payment channel name</value>
    public string ChannelName
    {
        get { return "apple"; }
    }

    /// <summary>
    /// 获取渠道是否支持商家主动退款。Apple 不支持，固定为 <c>false</c>。
    /// </summary>
    /// <remarks>
    /// Gets whether the channel supports merchant-initiated refunds. Apple does not, so this is always <c>false</c>.
    /// </remarks>
    /// <value>不支持，固定为 <c>false</c> / Not supported; always <c>false</c></value>
    public bool SupportsProactiveRefund
    {
        get { return false; }
    }

    /// <summary>
    /// 发起商家退款。Apple 不支持商家主动退款，本方法不调用任何接口，固定返回说明原因的失败结果。
    /// </summary>
    /// <remarks>
    /// Initiates a merchant refund. Apple does not support merchant-initiated refunds, so this method calls no endpoint and always returns a failed result that explains why.
    /// </remarks>
    /// <param name="context">退款订单上下文 / Refund order context</param>
    /// <param name="optionSetting">支付配置，本方法未使用 / Option setting; unused by this method</param>
    /// <param name="httpClient">HTTP 客户端，本方法未使用 / HTTP client; unused by this method</param>
    /// <returns>固定为失败结果 / Always a failed result</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="context"/> 为 null 时抛出 / Thrown when <paramref name="context"/> is null</exception>
    public Task<PaymentChannelRefundResponse> RefundAsync(RefundOrderContext context, IPaymentOptionSetting optionSetting, HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(context);

        return Task.FromResult(PaymentChannelRefundResponse.Fail(
            "Apple 不支持商家主动发起退款（Apple 政策：退款由用户发起、App Store 裁决）；可通过退款历史查询确认退款状态，或调用消费信息上报辅助 Apple 裁决"));
    }

    /// <summary>
    /// 查询退款历史。以上下文中的交易号作为原始交易号调用 App Store Server API 的退款历史查询接口：
    /// 有退款记录时状态为已退款，没有记录时为无退款。未分页拉取，只依据首批结果判断。
    /// 配置类型不符、交易号为空或 Apple 接口调用失败均返回失败结果。
    /// </summary>
    /// <remarks>
    /// Queries the refund history. The transaction ID from the context is used as the original transaction ID to call the refund history lookup endpoint of the App Store Server API: the status is refunded when refund records exist, and none when there are no records. Pages are not followed; only the first batch is inspected. A wrong option setting type, an empty transaction ID or a failed Apple API call returns a failed result.
    /// </remarks>
    /// <param name="context">退款订单上下文，其交易号按 Apple 原始交易号使用，沙盒标记决定目标环境 / Refund order context; its transaction ID is used as the Apple original transaction ID and its sandbox flag selects the target environment</param>
    /// <param name="optionSetting">支付配置，必须是 <see cref="ApplePaymentOptionSetting"/> / Option setting; must be an <see cref="ApplePaymentOptionSetting"/></param>
    /// <param name="httpClient">HTTP 客户端 / HTTP client</param>
    /// <returns>查询成功时为已退款或无退款的查询结果；否则为带失败原因的失败结果 / A query result with the refunded or none status on success; otherwise a failed result with the failure reason</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="context"/>、<paramref name="optionSetting"/> 或 <paramref name="httpClient"/> 为 null 时抛出 / Thrown when <paramref name="context"/>, <paramref name="optionSetting"/> or <paramref name="httpClient"/> is null</exception>
    public async Task<PaymentChannelRefundQueryResponse> QueryRefundAsync(RefundOrderContext context, IPaymentOptionSetting optionSetting, HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(optionSetting);
        ArgumentNullException.ThrowIfNull(context);

        if (optionSetting is not ApplePaymentOptionSetting settings)
        {
            return PaymentChannelRefundQueryResponse.Fail("Apple 退款查询配置类型错误");
        }

        if (string.IsNullOrWhiteSpace(context.TransactionId))
        {
            return PaymentChannelRefundQueryResponse.Fail("Apple 退款查询失败：交易号（originalTransactionId）为空");
        }

        var apiClient = CreateApiClient(settings, context.IsSandbox, httpClient);

        try
        {
            var history = await apiClient.GetRefundHistory(context.TransactionId, null);
            var signedTransactionCount = history?.SignedTransactions?.Count ?? 0;
            var status = signedTransactionCount > 0 ? RefundChannelStatusEnum.Refunded : RefundChannelStatusEnum.None;
            var raw = $"transactionId={context.TransactionId}, refundCount={signedTransactionCount}, hasMore={history?.HasMore}";
            return PaymentChannelRefundQueryResponse.Success(status, raw);
        }
        catch (ApiException ex)
        {
            return PaymentChannelRefundQueryResponse.Fail($"Apple 退款历史查询失败：transactionId={context.TransactionId}, httpStatus={ex.HttpStatusCode}, apiError={ex.ApiError}, {ex.ErrorMessage}");
        }
    }

    /// <summary>
    /// 上报消费信息。向 App Store Server API 发送固定的消费信息（用户已同意、交付状态为已发货、未提供示例内容），
    /// 交易号取自上下文。Apple 确认接收时返回成功，未确认或调用失败时返回失败结果。
    /// 配置类型不符或交易号为空同样返回失败结果。
    /// </summary>
    /// <remarks>
    /// Reports consumption information. Sends a fixed consumption report to the App Store Server API (customer consented, delivery status delivered, no sample content provided) for the transaction ID taken from the context. Returns success when Apple acknowledges the report, and a failed result when it is not acknowledged or the call fails. A wrong option setting type or an empty transaction ID also returns a failed result.
    /// </remarks>
    /// <param name="context">退款订单上下文，其交易号与沙盒标记用于上报 / Refund order context; its transaction ID and sandbox flag are used for the report</param>
    /// <param name="optionSetting">支付配置，必须是 <see cref="ApplePaymentOptionSetting"/> / Option setting; must be an <see cref="ApplePaymentOptionSetting"/></param>
    /// <param name="httpClient">HTTP 客户端 / HTTP client</param>
    /// <returns>上报成功时为携带交易号的结果；否则为带失败原因的失败结果 / A result carrying the transaction ID when the report is accepted; otherwise a failed result with the failure reason</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="context"/>、<paramref name="optionSetting"/> 或 <paramref name="httpClient"/> 为 null 时抛出 / Thrown when <paramref name="context"/>, <paramref name="optionSetting"/> or <paramref name="httpClient"/> is null</exception>
    public async Task<PaymentChannelRefundResponse> SendConsumptionInformationAsync(RefundOrderContext context, IPaymentOptionSetting optionSetting, HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(optionSetting);
        ArgumentNullException.ThrowIfNull(context);

        if (optionSetting is not ApplePaymentOptionSetting settings)
        {
            return PaymentChannelRefundResponse.Fail("Apple 消费信息上报配置类型错误");
        }

        if (string.IsNullOrWhiteSpace(context.TransactionId))
        {
            return PaymentChannelRefundResponse.Fail("Apple 消费信息上报失败：交易号为空");
        }

        var apiClient = CreateApiClient(settings, context.IsSandbox, httpClient);
        var consumptionRequest = new ConsumptionRequest
        {
            CustomerConsented = true,
            ConsumptionPercentage = 100,
            DeliveryStatus = DeliveryStatus.DELIVERED,
            SampleContentProvided = false,
        };

        try
        {
            var accepted = await apiClient.SendConsumptionInformation(context.TransactionId, consumptionRequest);
            if (!accepted)
            {
                return PaymentChannelRefundResponse.Fail($"Apple 消费信息上报未确认成功：transactionId={context.TransactionId}");
            }

            return PaymentChannelRefundResponse.Success(context.TransactionId, $"transactionId={context.TransactionId}, consumptionReported");
        }
        catch (ApiException ex)
        {
            return PaymentChannelRefundResponse.Fail($"Apple 消费信息上报失败：transactionId={context.TransactionId}, httpStatus={ex.HttpStatusCode}, apiError={ex.ApiError}, {ex.ErrorMessage}");
        }
    }

    /// <summary>
    /// 创建 App Store Server API 客户端，凭证取自支付配置，目标环境由沙盒标记决定。
    /// </summary>
    /// <remarks>
    /// Creates the App Store Server API client; credentials come from the option setting and the sandbox flag selects the target environment.
    /// </remarks>
    /// <param name="settings">Apple 支付配置 / Apple option setting</param>
    /// <param name="isSandbox">是否为沙盒环境 / Whether the sandbox environment is used</param>
    /// <param name="httpClient">HTTP 客户端 / HTTP client</param>
    /// <returns>App Store Server API 客户端 / The App Store Server API client</returns>
    private static AppStoreServerApiClient CreateApiClient(ApplePaymentOptionSetting settings, bool isSandbox, HttpClient httpClient)
    {
        return new AppStoreServerApiClient(
            settings.ApplePaymentPrivateKey,
            settings.ApplePaymentApiKeyId,
            settings.ApplePaymentIssuerId,
            settings.ApplePaymentBundleId,
            isSandbox ? ApplePayEnvironment.Sandbox : ApplePayEnvironment.Production,
            httpClient);
    }
}
