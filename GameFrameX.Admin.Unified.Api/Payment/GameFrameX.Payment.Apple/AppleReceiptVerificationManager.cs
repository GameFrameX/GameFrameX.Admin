using GameFrameX.Foundation.Json;
using GameFrameX.Payment.Apple.Option;
using System.Text;
using System.Text.Json;
using GameFrameX.Payment.Apple.Models.Receipt;
using GameFrameX.Payment.Apple.Models.Verification;

namespace GameFrameX.Payment.Apple;

/// <summary>
/// Apple 收据验证管理器。调用 Apple verifyReceipt 接口校验 StoreKit 1 收据，并提供状态、Bundle ID 与交易记录的读取辅助方法。
/// </summary>
/// <remarks>
/// Apple receipt verification manager. It calls the Apple verifyReceipt endpoint to verify a StoreKit 1 receipt and provides helpers for reading the status, bundle ID and in-app purchase records.
/// </remarks>
public class AppleReceiptVerificationManager
{
    private readonly ApplePaymentOptionSetting _paymentSettings;
    private const string ProductionUrl = "https://buy.itunes.apple.com/verifyReceipt";
    private const string SandboxUrl = "https://sandbox.itunes.apple.com/verifyReceipt";

    /// <summary>
    /// 初始化 <see cref="AppleReceiptVerificationManager"/>。
    /// </summary>
    /// <remarks>
    /// Initializes an <see cref="AppleReceiptVerificationManager"/>.
    /// </remarks>
    /// <param name="settings">Apple 支付配置，提供共享密钥、Bundle ID 与运行环境 / Apple option setting that supplies the shared secret, bundle ID and environment</param>
    /// <exception cref="ArgumentNullException">当 <paramref name="settings"/> 为 null 时抛出 / Thrown when <paramref name="settings"/> is null</exception>
    public AppleReceiptVerificationManager(ApplePaymentOptionSetting settings)
    {
        _paymentSettings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    /// <summary>
    /// 向 Apple verifyReceipt 接口提交 Base64 收据。请求体携带收据数据、共享密钥，并要求排除历史续期交易。
    /// 按支付配置的环境选择接口地址；生产环境返回状态码 21007（收据来自沙盒）时自动改向沙盒接口重试一次。
    /// 不判断响应内容是否有效，原样返回反序列化后的结果。
    /// </summary>
    /// <remarks>
    /// Submits the Base64 receipt to the Apple verifyReceipt endpoint. The request body carries the receipt data and the shared secret, and asks Apple to exclude old renewals. The endpoint is chosen by the configured environment; when production answers with status 21007 (sandbox receipt), the request is retried once against the sandbox endpoint. The response content is not judged; the deserialized result is returned as is.
    /// </remarks>
    /// <param name="receiptData">Base64 编码的收据数据 / Base64-encoded receipt data</param>
    /// <param name="httpClient">HTTP 客户端 / HTTP client</param>
    /// <returns>Apple 的验证响应；响应内容为 JSON <c>null</c> 时为 null / Apple's verification response; null when the response content is JSON <c>null</c></returns>
    /// <exception cref="JsonException">当响应内容不是合法 JSON 或无法转换为验证响应时抛出 / Thrown when the response content is not valid JSON or cannot be converted to the verification response</exception>
    /// <exception cref="HttpRequestException">当请求因网络或 HTTP 错误失败时抛出 / Thrown when the request fails because of a network or HTTP error</exception>
    /// <exception cref="TaskCanceledException">当请求超时或被取消时抛出 / Thrown when the request times out or is canceled</exception>
    public async Task<AppleReceiptVerificationResponse?> VerifyReceiptAsync(string receiptData, HttpClient httpClient)
    {
        var requestData = new
        {
            receipt_data = receiptData,
            password = _paymentSettings.ApplePaymentSharedSecret,
            exclude_old_transactions = true,
        };

        var json = JsonHelper.Serialize(requestData, JsonSerializerOptions.Default);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        // 按配置的环境选择接口地址；生产返回 21007 时在下方改向沙盒重试
        var url = _paymentSettings.IsSandbox ? SandboxUrl : ProductionUrl;
        var response = await httpClient.PostAsync(url, content);
        var responseContent = await response.Content.ReadAsStringAsync();

        var verificationResponse = JsonHelper.Deserialize<AppleReceiptVerificationResponse>(responseContent, JsonSerializerOptions.Default);

        // 生产环境返回 21007 表示收据来自沙盒，改向沙盒接口重试一次
        if (verificationResponse?.Status == 21007 && !_paymentSettings.IsSandbox)
        {
            var sandboxContent = new StringContent(json, Encoding.UTF8, "application/json");
            var sandboxResponse = await httpClient.PostAsync(SandboxUrl, sandboxContent);
            var sandboxResponseContent = await sandboxResponse.Content.ReadAsStringAsync();
            verificationResponse = JsonHelper.Deserialize<AppleReceiptVerificationResponse>(sandboxResponseContent, JsonSerializerOptions.Default);
        }

        return verificationResponse;
    }

    /// <summary>
    /// 检查验证是否成功，以状态码是否为 0 为准。
    /// </summary>
    /// <remarks>
    /// Checks whether verification succeeded, based on whether the status code is 0.
    /// </remarks>
    /// <param name="response">Apple 的验证响应 / Apple's verification response</param>
    /// <returns>状态码为 0 时为 <c>true</c>；否则为 <c>false</c> / <c>true</c> when the status code is 0; otherwise <c>false</c></returns>
    public bool IsVerificationSuccessful(AppleReceiptVerificationResponse response)
    {
        return response.Status == 0;
    }

    /// <summary>
    /// 检查收据的 Bundle ID 是否与配置一致，比较时不区分大小写。收据或 Bundle ID 缺失时视为不匹配。
    /// </summary>
    /// <remarks>
    /// Checks whether the bundle ID in the receipt matches the configured one, ignoring case. A missing receipt or bundle ID counts as a mismatch.
    /// </remarks>
    /// <param name="response">Apple 的验证响应 / Apple's verification response</param>
    /// <returns>一致时为 <c>true</c>；否则为 <c>false</c> / <c>true</c> when they match; otherwise <c>false</c></returns>
    public bool ValidateBundleId(AppleReceiptVerificationResponse response)
    {
        return response.Receipt?.BundleId?.Equals(_paymentSettings.ApplePaymentBundleId, StringComparison.OrdinalIgnoreCase) == true;
    }

    /// <summary>
    /// 在收据的应用内购买记录中查找指定交易号的记录。收据中没有购买记录时返回 null。
    /// </summary>
    /// <remarks>
    /// Finds the in-app purchase record with the specified transaction ID in the receipt. Returns null when the receipt has no purchase records.
    /// </remarks>
    /// <param name="response">Apple 的验证响应 / Apple's verification response</param>
    /// <param name="transactionId">要查找的 Apple 交易号 / Apple transaction ID to find</param>
    /// <returns>匹配的交易记录；未找到时为 null / The matching transaction record; null when not found</returns>
    public AppleVerificationTransactionInfo? ExtractTransactionInfo(AppleReceiptVerificationResponse response, string transactionId)
    {
        var inAppPurchases = response.Receipt?.InApp ?? new List<AppleVerificationTransactionInfo>();
        return inAppPurchases.FirstOrDefault(x => x.TransactionId == transactionId);
    }
}