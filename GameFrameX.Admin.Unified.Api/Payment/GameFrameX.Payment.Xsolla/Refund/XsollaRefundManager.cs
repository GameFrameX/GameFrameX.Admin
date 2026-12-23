// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
//
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using System.Text;
using System.Text.Json;
using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.Abstract.Models;
using GameFrameX.Payment.Xsolla.Option;
using GameFrameX.Payment.Xsolla.Reports.Transactions;

namespace GameFrameX.Payment.Xsolla.Refund;

/// <summary>
/// Xsolla 退款管理器：按渠道交易号发起全额退款，并通过交易报表查询退款状态。
/// <para>主动退款调用 <c>PUT https://api.xsolla.com/merchant/v2/merchants/{merchantId}/reports/transactions/{transactionId}/refund</c>，使用 Basic 认证。</para>
/// <para>鉴权头挂在请求消息上而不是 <see cref="HttpClient.DefaultRequestHeaders"/>，这样工厂复用的 <see cref="HttpClient"/> 不会叠加 Authorization 头。</para>
/// </summary>
/// <remarks>
/// Xsolla refund manager: initiates full refunds by channel transaction ID and queries the refund status through the transaction report.
/// <para>A proactive refund calls <c>PUT https://api.xsolla.com/merchant/v2/merchants/{merchantId}/reports/transactions/{transactionId}/refund</c> with Basic authentication.</para>
/// <para>The Authorization header is attached to the request message rather than to <see cref="HttpClient.DefaultRequestHeaders"/>, so an <see cref="HttpClient"/> reused by a factory does not accumulate Authorization headers.</para>
/// </remarks>
public sealed class XsollaRefundManager : IRefundManager
{
    /// <summary>
    /// 支付渠道名称，固定为 "xsolla"。
    /// </summary>
    /// <remarks>
    /// Gets the payment channel name, fixed to "xsolla".
    /// </remarks>
    /// <value>支付渠道名称 / Payment channel name</value>
    public string ChannelName
    {
        get { return "xsolla"; }
    }

    /// <summary>
    /// 是否支持商家主动发起退款。Xsolla 支持，固定为 <c>true</c>。
    /// </summary>
    /// <remarks>
    /// Gets a value indicating whether merchant-initiated refunds are supported. Xsolla supports them, so this is always <c>true</c>.
    /// </remarks>
    /// <value>是否支持商家主动发起退款 / Whether merchant-initiated refunds are supported</value>
    public bool SupportsProactiveRefund
    {
        get { return true; }
    }

    /// <summary>
    /// 发起 Xsolla 退款（全额）。
    /// </summary>
    /// <remarks>
    /// Initiates a full Xsolla refund.
    /// <para>Amount and currency in the context are not sent; Xsolla refunds the whole transaction. A wrong option setting type, an empty transaction ID or a non-success response returns a failed result instead of throwing.</para>
    /// </remarks>
    /// <param name="context">渠道退款入参聚合，仅使用渠道交易号与退款说明 / Refund input aggregate; only the channel transaction ID and the refund description are used</param>
    /// <param name="optionSetting">渠道支付配置，须为 <see cref="XsollaPayOptionSetting"/> / Channel option setting; must be a <see cref="XsollaPayOptionSetting"/></param>
    /// <param name="httpClient">HTTP 客户端 / HTTP client</param>
    /// <returns>退款发起结果（含渠道原始响应，供审计留档） / The refund initiation result, including the raw channel response for audit records</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="context"/>、<paramref name="optionSetting"/> 或 <paramref name="httpClient"/> 为 null 时抛出 / Thrown when <paramref name="context"/>, <paramref name="optionSetting"/> or <paramref name="httpClient"/> is null</exception>
    /// <exception cref="HttpRequestException">当请求因网络或传输错误失败时抛出 / Thrown when the request fails because of a network or transport error</exception>
    public async Task<PaymentChannelRefundResponse> RefundAsync(RefundOrderContext context, IPaymentOptionSetting optionSetting, HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(optionSetting);
        ArgumentNullException.ThrowIfNull(context);

        if (optionSetting is not XsollaPayOptionSetting settings)
        {
            return PaymentChannelRefundResponse.Fail("Xsolla 退款配置类型错误");
        }

        if (string.IsNullOrWhiteSpace(context.TransactionId))
        {
            return PaymentChannelRefundResponse.Fail("Xsolla 退款失败：渠道交易号（transactionId）为空");
        }

        var request = new HttpRequestMessage(HttpMethod.Put, $"https://api.xsolla.com/merchant/v2/merchants/{settings.XsollaPaymentMerchantId}/reports/transactions/{context.TransactionId}/refund");
        AddBasicAuthorization(request, settings);
        request.Content = new StringContent(new RefundRequest(context.Description).ToString(), Encoding.UTF8, "application/json");

        using (var response = await httpClient.SendAsync(request))
        {
            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                return PaymentChannelRefundResponse.Fail($"Xsolla 退款接口返回失败：HTTP {(int)response.StatusCode}, transactionId={context.TransactionId}, response={body}", body);
            }

            return PaymentChannelRefundResponse.Success(context.TransactionId, body);
        }
    }

    /// <summary>
    /// 查询 Xsolla 交易退款状态：按交易号调用交易报表查询，并把报表中的 status 字段归一为 <see cref="RefundChannelStatusEnum"/>。
    /// </summary>
    /// <remarks>
    /// Queries the Xsolla refund status of a transaction: searches the transaction report by transaction ID and normalizes its status field to <see cref="RefundChannelStatusEnum"/>.
    /// <para>The query always targets the production report endpoint. A wrong option setting type, an empty transaction ID, a non-array response, a response without the transaction or an unparsable response returns a failed result instead of throwing.</para>
    /// </remarks>
    /// <param name="context">渠道退款入参聚合，仅使用渠道交易号 / Refund input aggregate; only the channel transaction ID is used</param>
    /// <param name="optionSetting">渠道支付配置，须为 <see cref="XsollaPayOptionSetting"/> / Channel option setting; must be a <see cref="XsollaPayOptionSetting"/></param>
    /// <param name="httpClient">HTTP 客户端 / HTTP client</param>
    /// <returns>退款状态查询结果 / The refund status query result</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="context"/>、<paramref name="optionSetting"/> 或 <paramref name="httpClient"/> 为 null 时抛出 / Thrown when <paramref name="context"/>, <paramref name="optionSetting"/> or <paramref name="httpClient"/> is null</exception>
    /// <exception cref="HttpRequestException">当报表查询请求因网络或传输错误失败时抛出 / Thrown when the report request fails because of a network or transport error</exception>
    /// <exception cref="InvalidOperationException">当 <paramref name="httpClient"/> 已带有 Authorization 默认请求头、无法再次添加时抛出 / Thrown when <paramref name="httpClient"/> already has an Authorization default request header and it cannot be added again</exception>
    public async Task<PaymentChannelRefundQueryResponse> QueryRefundAsync(RefundOrderContext context, IPaymentOptionSetting optionSetting, HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(optionSetting);
        ArgumentNullException.ThrowIfNull(context);

        if (optionSetting is not XsollaPayOptionSetting settings)
        {
            return PaymentChannelRefundQueryResponse.Fail("Xsolla 退款查询配置类型错误");
        }

        if (string.IsNullOrWhiteSpace(context.TransactionId))
        {
            return PaymentChannelRefundQueryResponse.Fail("Xsolla 退款查询失败：渠道交易号（transactionId）为空");
        }

        var findRequest = new Search.FindRequest
        {
            TransactionId = context.TransactionId,
        };
        var raw = await Search.FindAsync(httpClient, findRequest, settings);

        try
        {
            using (var document = JsonDocument.Parse(raw))
            {
                if (document.RootElement.ValueKind != JsonValueKind.Array)
                {
                    return PaymentChannelRefundQueryResponse.Fail($"Xsolla 退款查询返回非预期结构：{raw}", raw);
                }

                foreach (var element in document.RootElement.EnumerateArray())
                {
                    if (!element.TryGetProperty(XsollaRefundFields.Status, out var statusElement))
                    {
                        continue;
                    }

                    var status = statusElement.GetString();
                    return PaymentChannelRefundQueryResponse.Success(MapStatus(status), raw);
                }

                return PaymentChannelRefundQueryResponse.Fail($"Xsolla 未查到该交易：transactionId={context.TransactionId}", raw);
            }
        }
        catch (JsonException ex)
        {
            return PaymentChannelRefundQueryResponse.Fail($"Xsolla 退款查询响应解析失败: {ex.Message}", raw);
        }
    }

    /// <summary>
    /// 发送消费信息。Xsolla 无此能力，直接返回显式失败结果。
    /// </summary>
    /// <remarks>
    /// Sends consumption information. Xsolla has no such capability, so an explicit failure result is returned.
    /// </remarks>
    /// <param name="context">渠道退款入参聚合，未使用 / Refund input aggregate; unused</param>
    /// <param name="optionSetting">渠道支付配置，未使用 / Channel option setting; unused</param>
    /// <param name="httpClient">HTTP 客户端，未使用 / HTTP client; unused</param>
    /// <returns>固定为携带“不支持消费信息上报”说明的失败结果 / Always a failed result stating that consumption information reporting is not supported</returns>
    public Task<PaymentChannelRefundResponse> SendConsumptionInformationAsync(RefundOrderContext context, IPaymentOptionSetting optionSetting, HttpClient httpClient)
    {
        return Task.FromResult(PaymentChannelRefundResponse.Fail("Xsolla 不支持消费信息上报（该能力仅 Apple App Store Server API 提供）"));
    }

    /// <summary>
    /// Xsolla 交易状态归一：refunded、canceled 映射为 Refunded；partiallyRefunded 映射为 PartiallyRefunded；
    /// awaitingRefund 映射为 Pending；error 映射为 Failed；done、created、processing、review 映射为 None；其余映射为 Unknown。
    /// </summary>
    /// <remarks>
    /// Normalizes an Xsolla transaction status: refunded and canceled map to Refunded; partiallyRefunded maps to PartiallyRefunded;
    /// awaitingRefund maps to Pending; error maps to Failed; done, created, processing and review map to None; anything else maps to Unknown.
    /// </remarks>
    /// <param name="status">Xsolla 报表中的原始交易状态 / The raw transaction status from the Xsolla report</param>
    /// <returns>归一后的渠道退款状态 / The normalized channel refund status</returns>
    private static RefundChannelStatusEnum MapStatus(string? status)
    {
        switch (status)
        {
            case "refunded":
            case "canceled":
                return RefundChannelStatusEnum.Refunded;
            case "partiallyRefunded":
                return RefundChannelStatusEnum.PartiallyRefunded;
            case "awaitingRefund":
                return RefundChannelStatusEnum.Pending;
            case "error":
                return RefundChannelStatusEnum.Failed;
            case "done":
            case "created":
            case "processing":
            case "review":
                return RefundChannelStatusEnum.None;
            default:
                return RefundChannelStatusEnum.Unknown;
        }
    }

    /// <summary>
    /// 为请求添加 Basic 认证头（merchantId:apiKey）。
    /// </summary>
    /// <remarks>
    /// Adds the Basic authorization header (merchantId:apiKey) to the request.
    /// </remarks>
    /// <param name="request">要添加认证头的请求消息 / The request message that receives the authorization header</param>
    /// <param name="settings">提供商户 ID 与 API 密钥的支付配置 / The option setting that supplies the merchant ID and API key</param>
    private static void AddBasicAuthorization(HttpRequestMessage request, XsollaPayOptionSetting settings)
    {
        var base64String = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{settings.XsollaPaymentMerchantId}:{settings.XsollaPaymentApiKey}"));
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", base64String);
    }
}
