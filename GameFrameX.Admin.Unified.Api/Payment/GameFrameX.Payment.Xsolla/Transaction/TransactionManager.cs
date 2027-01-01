using GameFrameX.Foundation.Json;
// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！
using System.Text;
using GameFrameX.Payment.Xsolla.Models;
using GameFrameX.Payment.Xsolla.Option;
using System.Text.Json;

namespace GameFrameX.Payment.Xsolla.Transaction;

/// <summary>
/// Xsolla 交易管理器：调用 Xsolla 交易接口按外部订单 ID 或交易 ID 查询交易，并判断交易状态。
/// </summary>
/// <remarks>
/// Xsolla transaction manager: queries transactions by external order ID or by transaction ID through the Xsolla transaction API and evaluates transaction statuses.
/// <para>Requests use snake_case property naming and go to the sandbox or production host depending on the sandbox flag.</para>
/// </remarks>
public class TransactionManager
{
    internal static readonly JsonSerializerOptions ProtocolOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true
    };

    static TransactionManager()
    {
        ProtocolOptions.MakeReadOnly(true);
    }

    private const string BaseUrl = "https://api.xsolla.com";
    private const string SandboxBaseUrl = "https://sandbox-api.xsolla.com";

    /// <summary>
    /// 根据外部订单 ID 查询交易列表，最多返回 10 条。
    /// </summary>
    /// <remarks>
    /// Queries the transaction list by external order ID, returning at most 10 transactions.
    /// <para>Returns <c>null</c> when the response body is JSON null. Any error (a failed request, an unexpected status code or invalid JSON) is wrapped in an <see cref="Exception"/> and thrown.</para>
    /// </remarks>
    /// <param name="httpClient">HTTP客户端 / HTTP client</param>
    /// <param name="externalId">外部订单 ID，即游戏侧订单号 / External order ID, which is the order number on the game side</param>
    /// <param name="optionSetting">Xsolla 支付配置 / Xsolla option setting</param>
    /// <param name="isSandbox">是否为沙盒环境，决定请求的主机 / Whether the sandbox environment is used, which decides the request host</param>
    /// <returns>交易查询结果；响应为 JSON null 时返回 <c>null</c> / The transaction query result; <c>null</c> when the response is JSON null</returns>
    /// <exception cref="Exception">当请求失败、状态码非成功或响应无法反序列化时抛出，内部异常为原始原因 / Thrown when the request fails, the status code is not a success or the response cannot be deserialized; the inner exception is the original cause</exception>
    public async Task<XsollaTransactionResponse?> FindTransactionsByExternalIdAsync(HttpClient httpClient, string externalId, XsollaPayOptionSetting optionSetting, bool isSandbox = false)
    {
        try
        {
            var baseUrl = isSandbox ? SandboxBaseUrl : BaseUrl;
            var url = $"{baseUrl}/v2/project/{optionSetting.XsollaPaymentProjectId}/transactions";

            // external_id 需做 URL 转义；固定只取前 10 条。
            var queryParams = new List<string>
            {
                $"external_id={Uri.EscapeDataString(externalId)}",
                "limit=10", // 限制返回数量
                "offset=0" // 偏移量
            };

            var fullUrl = $"{url}?{string.Join("&", queryParams)}";

            // 凭证按 UTF-8 编码；API 密钥为 ASCII 时与其它接口使用的 ASCII 编码结果一致。
            var request = new HttpRequestMessage(HttpMethod.Get, fullUrl);
            request.Headers.Add("Authorization", $"Basic {GetBasicAuthHeader(optionSetting.XsollaPaymentMerchantId, optionSetting.XsollaPaymentApiKey)}");
            request.Headers.Add("Accept", "application/json");

            var response = await httpClient.SendAsync(request);

            if (response.IsSuccessStatusCode)
            {
                var jsonContent = await response.Content.ReadAsStringAsync();
                var transactionResponse = JsonHelper.Deserialize<XsollaTransactionResponse>(jsonContent, ProtocolOptions);

                return transactionResponse;
            }
            else
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                throw new HttpRequestException($"Xsolla API请求失败: {response.StatusCode}, 内容: {errorContent}");
            }
        }
        catch (Exception ex)
        {
            throw new Exception($"查询Xsolla交易时发生错误: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// 根据交易 ID 查询单个交易信息。
    /// </summary>
    /// <remarks>
    /// Gets a single transaction by transaction ID.
    /// <para>Returns <c>null</c> when the transaction does not exist (HTTP 404) or the response body is JSON null. Any other error is wrapped in an <see cref="Exception"/> and thrown.</para>
    /// </remarks>
    /// <param name="httpClient">HTTP客户端 / HTTP client</param>
    /// <param name="transactionId">Xsolla 交易 ID / Xsolla transaction ID</param>
    /// <param name="optionSetting">Xsolla 支付配置 / Xsolla option setting</param>
    /// <param name="isSandbox">是否为沙盒环境，决定请求的主机 / Whether the sandbox environment is used, which decides the request host</param>
    /// <returns>交易信息；交易不存在时返回 <c>null</c> / The transaction; <c>null</c> when the transaction does not exist</returns>
    /// <exception cref="Exception">当请求失败、状态码既非成功也非 404 或响应无法反序列化时抛出，内部异常为原始原因 / Thrown when the request fails, the status code is neither a success nor 404, or the response cannot be deserialized; the inner exception is the original cause</exception>
    public async Task<XsollaTransaction?> GetTransactionByIdAsync(HttpClient httpClient, long transactionId, XsollaPayOptionSetting optionSetting, bool isSandbox = false)
    {
        try
        {
            var baseUrl = isSandbox ? SandboxBaseUrl : BaseUrl;
            var url = $"{baseUrl}/v2/project/{optionSetting.XsollaPaymentProjectId}/transactions/{transactionId}";

            var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("Authorization", $"Basic {GetBasicAuthHeader(optionSetting.XsollaPaymentMerchantId, optionSetting.XsollaPaymentApiKey)}");
            request.Headers.Add("Accept", "application/json");

            var response = await httpClient.SendAsync(request);

            if (response.IsSuccessStatusCode)
            {
                var jsonContent = await response.Content.ReadAsStringAsync();
                var transaction = JsonHelper.Deserialize<XsollaTransaction>(jsonContent, ProtocolOptions);

                return transaction;
            }
            else
            {
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    return null; // 交易不存在
                }
                else
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    throw new HttpRequestException($"Xsolla API请求失败: {response.StatusCode}, 内容: {errorContent}");
                }
            }
        }
        catch (Exception ex)
        {
            throw new Exception($"查询Xsolla交易详情时发生错误: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// 验证交易状态是否为成功（done 或 paid，忽略大小写）。
    /// </summary>
    /// <remarks>
    /// Validates whether the transaction status is a success (done or paid, case-insensitive).
    /// </remarks>
    /// <param name="transaction">交易信息，可为 <c>null</c> / The transaction; may be <c>null</c></param>
    /// <returns>交易为 <c>null</c> 或状态不是成功状态时返回 <c>false</c>，否则返回 <c>true</c> / <c>false</c> when the transaction is <c>null</c> or its status is not a success status; otherwise <c>true</c></returns>
    public static bool IsTransactionSuccessful(XsollaTransaction transaction)
    {
        if (transaction == null)
        {
            return false;
        }

        // Xsolla的成功状态通常为 "done" 或 "paid"
        return transaction.Status.Equals("done", StringComparison.OrdinalIgnoreCase) ||
               transaction.Status.Equals("paid", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 验证交易是否已完成（包括成功和失败的最终状态：done、paid、canceled、rejected、refunded）。
    /// </summary>
    /// <remarks>
    /// Validates whether the transaction has reached a final state, successful or not (done, paid, canceled, rejected or refunded).
    /// </remarks>
    /// <param name="transaction">交易信息，可为 <c>null</c> / The transaction; may be <c>null</c></param>
    /// <returns>交易为 <c>null</c> 或状态不是最终状态时返回 <c>false</c>，否则返回 <c>true</c> / <c>false</c> when the transaction is <c>null</c> or its status is not a final status; otherwise <c>true</c></returns>
    public static bool IsTransactionCompleted(XsollaTransaction transaction)
    {
        if (transaction == null)
        {
            return false;
        }

        var completedStatuses = new[] { "done", "paid", "canceled", "rejected", "refunded" };
        return completedStatuses.Contains(transaction.Status.ToLowerInvariant());
    }

    /// <summary>
    /// 生成 Basic 认证头。
    /// </summary>
    /// <remarks>
    /// Builds the Basic authorization credential.
    /// </remarks>
    /// <param name="merchantId">商户ID / Merchant ID</param>
    /// <param name="apiKey">API密钥 / API key</param>
    /// <returns>Base64编码的认证字符串 / The Base64-encoded credential</returns>
    private static string GetBasicAuthHeader(int merchantId, string apiKey)
    {
        var credentials = $"{merchantId}:{apiKey}";
        var encodedCredentials = Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials));
        return encodedCredentials;
    }
}