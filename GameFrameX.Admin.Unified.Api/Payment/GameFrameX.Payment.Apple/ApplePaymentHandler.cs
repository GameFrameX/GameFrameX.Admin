using GameFrameX.Foundation.Json;
using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.Abstract.Interface;
using GameFrameX.Payment.Abstract.Models;
using GameFrameX.Payment.Apple.AppStoreServer;
using GameFrameX.Payment.Apple.AppStoreServer.Models;
using GameFrameX.Payment.Apple.Models;
using GameFrameX.Payment.Apple.Option;
using GameFrameX.Payment.Apple.Models.Verification;

namespace GameFrameX.Payment.Apple;

/// <summary>
/// Apple 支付渠道处理器。
/// </summary>
public class ApplePaymentHandler : IPaymentChannelHandler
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
    /// 创建订单。Apple 支付不需要服务端预下单，直接返回成功并标记需要客户端支付，
    /// 输出携带玩家的角色 ID 与商品编号，由客户端完成购买后凭收据或交易号发起验证。
    /// </summary>
    /// <remarks>
    /// Creates an order. Apple In-App Purchase needs no server-side pre-order, so this returns success with the client payment flag set; the output carries the player's player ID and the product id, and the client verifies with a receipt or transaction ID after the purchase completes.
    /// </remarks>
    /// <param name="entity">订单实体 / Order entity</param>
    /// <param name="input">创建订单的输入参数，本渠道未使用 / Order creation input, unused by this channel</param>
    /// <param name="user">用户信息，本渠道未使用 / User information, unused by this channel</param>
    /// <param name="httpClient">HTTP 客户端，本渠道未使用 / HTTP client, unused by this channel</param>
    /// <param name="optionSetting">支付配置，本渠道未使用 / Option setting, unused by this channel</param>
    /// <returns>创建成功时为携带 <see cref="AppleCreateOrderResponse"/> 的成功结果；读取订单信息出错时为失败结果 / A successful result carrying an <see cref="AppleCreateOrderResponse"/> when created; a failed result when the order information cannot be read</returns>
    public Task<PaymentChannelCreateOrderResponse> CreateOrderAsync(IGamePlayerOrderBase entity, object input, object user, HttpClient httpClient, IPaymentOptionSetting optionSetting)
    {
        try
        {
            // Apple支付通常不需要预先创建订单，而是在客户端完成支付后验证收据
            var output = new AppleCreateOrderResponse
            {
                PlayerId = entity.PlayerId,
                ProductId = entity.ProductId,
                IsNeedPay = true,
            };
            return Task.FromResult<PaymentChannelCreateOrderResponse>(PaymentChannelCreateOrderResponse.Success(entity, output));
        }
        catch (Exception ex)
        {
            return Task.FromResult(PaymentChannelCreateOrderResponse.Fail($"创建Apple支付订单失败: {ex.Message}"));
        }
    }

    public async Task<PaymentChannelVerifyReceiptResponse> VerifyReceiptAsync(IGamePlayerOrderBase entity, ITransactionData transactionData, HttpClient httpClient, IPaymentOptionSetting optionSetting)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(entity);
            ArgumentNullException.ThrowIfNull(transactionData);
            ArgumentNullException.ThrowIfNull(httpClient);
            ArgumentNullException.ThrowIfNull(optionSetting);

            if (optionSetting is not ApplePaymentOptionSetting applePayOptionSetting)
            {
                return PaymentChannelVerifyReceiptResponse.Fail("Apple支付配置类型错误");
            }

            if (transactionData is not AppleTransactionData appleTransactionData)
            {
                return PaymentChannelVerifyReceiptResponse.Fail("Apple交易数据类型错误");
            }

            if (string.IsNullOrWhiteSpace(appleTransactionData.TransactionId))
            {
                return PaymentChannelVerifyReceiptResponse.Fail("交易ID不能为空");
            }

            return await VerifyViaServerApiAsync(entity, appleTransactionData, httpClient, applePayOptionSetting);
        }
        catch (Exception exception)
        {
            return PaymentChannelVerifyReceiptResponse.Fail($"验证Apple支付交易时发生错误: {exception.Message}");
        }
    }

    private static async Task<PaymentChannelVerifyReceiptResponse> VerifyViaServerApiAsync(IGamePlayerOrderBase entity, AppleTransactionData appleTransactionData, HttpClient httpClient, ApplePaymentOptionSetting applePayOptionSetting)
    {
        // fail-closed：Server API 所需配置任一缺失即失败
        var missingConfig = GetMissingServerApiConfig(applePayOptionSetting);
        if (missingConfig.Length > 0)
        {
            return PaymentChannelVerifyReceiptResponse.Fail("Apple Server API v2 配置缺失，禁止降级旧路径: " + missingConfig);
        }

        AppStoreServerApiClient apiClient;
        try
        {
            apiClient = new AppStoreServerApiClient(
                applePayOptionSetting.ApplePaymentPrivateKey,
                applePayOptionSetting.ApplePaymentApiKeyId,
                applePayOptionSetting.ApplePaymentIssuerId,
                applePayOptionSetting.ApplePaymentBundleId,
                applePayOptionSetting.IsSandbox ? ApplePayEnvironment.Sandbox : ApplePayEnvironment.Production,
                httpClient);
        }
        catch (Exception ex)
        {
            return PaymentChannelVerifyReceiptResponse.Fail($"Apple Server API v2 客户端初始化失败: {ex.Message}");
        }

        TransactionInfoResponse transactionInfoResponse;
        try
        {
            transactionInfoResponse = await apiClient.GetTransactionInfo(appleTransactionData.TransactionId);
        }
        catch (ApiException ex)
        {
            return PaymentChannelVerifyReceiptResponse.Fail($"Apple Server API 查询交易失败: transactionId={appleTransactionData.TransactionId}, httpStatus={ex.HttpStatusCode}, apiError={ex.ApiError}, {ex.ErrorMessage}");
        }

        if (transactionInfoResponse == null || string.IsNullOrWhiteSpace(transactionInfoResponse.SignedTransactionInfo))
        {
            return PaymentChannelVerifyReceiptResponse.Fail($"Apple Server API 未返回签名交易信息: transactionId={appleTransactionData.TransactionId}");
        }

        // 验签依赖配置的 Apple Root CA；验签或解码失败直接返回失败，不回退旧路径
        string transactionPayloadJson;
        JWSTransactionDecodedPayload payload;
        try
        {
            transactionPayloadJson = AppleJwsVerifier.VerifyAndDecode(transactionInfoResponse.SignedTransactionInfo, applePayOptionSetting.ApplePaymentRootCertificate);
            payload = JsonHelper.Deserialize<JWSTransactionDecodedPayload>(transactionPayloadJson);
        }
        catch (Exception ex)
        {
            return PaymentChannelVerifyReceiptResponse.Fail($"Apple JWS 交易验签失败: {ex.Message}");
        }

        if (payload == null || string.IsNullOrWhiteSpace(payload.TransactionId))
        {
            return PaymentChannelVerifyReceiptResponse.Fail("Apple JWS 交易信息解码为空");
        }

        if (!string.Equals(payload.TransactionId, appleTransactionData.TransactionId, StringComparison.OrdinalIgnoreCase))
        {
            return PaymentChannelVerifyReceiptResponse.Fail($"交易ID不匹配，期望: {appleTransactionData.TransactionId}, 实际: {payload.TransactionId}");
        }

        if (!string.Equals(payload.BundleId, applePayOptionSetting.ApplePaymentBundleId, StringComparison.OrdinalIgnoreCase))
        {
            return PaymentChannelVerifyReceiptResponse.Fail($"Bundle ID不匹配，期望: {applePayOptionSetting.ApplePaymentBundleId}, 实际: {payload.BundleId}");
        }

        var expectedProductId = !string.IsNullOrWhiteSpace(appleTransactionData.ExpectedProductId)
                                    ? appleTransactionData.ExpectedProductId
                                    : entity.ProductId;
        if (!string.IsNullOrWhiteSpace(expectedProductId) &&
            !string.Equals(payload.ProductId, expectedProductId, StringComparison.OrdinalIgnoreCase))
        {
            return PaymentChannelVerifyReceiptResponse.Fail($"产品ID不匹配，期望: {expectedProductId}, 实际: {payload.ProductId}");
        }

        if (!string.IsNullOrWhiteSpace(appleTransactionData.UserId) &&
            !string.Equals(entity.PlayerId, appleTransactionData.UserId, StringComparison.OrdinalIgnoreCase))
        {
            return PaymentChannelVerifyReceiptResponse.Fail($"用户不匹配，期望: {entity.PlayerId}, 实际: {appleTransactionData.UserId}");
        }

        if (!string.IsNullOrWhiteSpace(appleTransactionData.OrderId) &&
            !string.Equals(entity.OrderId, appleTransactionData.OrderId, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(entity.Id.ToString(), appleTransactionData.OrderId, StringComparison.OrdinalIgnoreCase))
        {
            return PaymentChannelVerifyReceiptResponse.Fail($"订单不匹配，期望: {entity.OrderId}, 实际: {appleTransactionData.OrderId}");
        }

        var isSandboxTransaction = payload.Environment == ApplePayEnvironment.Sandbox;
        if (entity.IsSandbox != isSandboxTransaction)
        {
            return PaymentChannelVerifyReceiptResponse.Fail($"交易环境不匹配，订单沙盒: {entity.IsSandbox}, 交易沙盒: {isSandboxTransaction}");
        }

        // 幂等键与收据路径同取 Apple 交易号
        var verificationResult = new AppleVerifyReceiptResponse
        {
            IsSuccess = true,
            // 边界映射：Apple 外部字段 productId（JWS payload）→ 内部商品编号 ProductId。
            ProductId = payload.ProductId,
            PlayerId = appleTransactionData.UserId,
            OrderId = payload.TransactionId,
            ChannelTransactionId = payload.TransactionId,
            MerchantOrderId = entity.OrderId,
            AccountId = entity.AccountId,
            Amount = (payload.Price ?? 0) / 1000m,
            Currency = payload.Currency ?? string.Empty,
            OrderStatus = "PURCHASED",
            IdempotencyKey = payload.TransactionId,
            TransactionId = payload.TransactionId,
            OriginalTransactionId = payload.OriginalTransactionId ?? string.Empty,
            PurchaseDate = FromUnixTimeMilliseconds(payload.PurchaseDate),
            PurchaseDateMs = payload.PurchaseDate ?? 0,
            OriginalPurchaseDate = FromUnixTimeMilliseconds(payload.OriginalPurchaseDate),
            OriginalPurchaseDateMs = payload.OriginalPurchaseDate ?? 0,
            ExpiresDate = FromUnixTimeMilliseconds(payload.ExpiresDate),
            ExpiresDateMs = payload.ExpiresDate,
            Quantity = payload.Quantity ?? 1,
            BundleId = payload.BundleId,
            ApplicationVersion = string.Empty,
            IsSandbox = isSandboxTransaction,
            Status = 0,
            IsTrialPeriod = false,
            IsInIntroOfferPeriod = false,
            CancellationDate = FromUnixTimeMilliseconds(payload.RevocationDate),
            CancellationReason = payload.RevocationReason?.ToString() ?? string.Empty,
            WebOrderLineItemId = payload.WebOrderLineItemId ?? string.Empty,
            PromotionalOfferId = payload.OfferIdentifier ?? string.Empty,
            SubscriptionGroupIdentifier = payload.SubscriptionGroupIdentifier ?? string.Empty,
            Environment = payload.Environment?.ToString() ?? string.Empty,
            ReceiptCreationDate = FromUnixTimeMilliseconds(payload.SignedDate),
            ReceiptCreationDateMs = payload.SignedDate ?? 0,
            RequestDate = DateTime.MinValue,
            RequestDateMs = 0,
        };

        return PaymentChannelVerifyReceiptResponse.Success(entity, verificationResult);
    }

    /// <summary>
    /// 汇总 Server API 验证路径所需的配置缺失项：.p8 私钥、API 密钥 ID、发行商 ID、Root CA 证书与 Bundle ID。
    /// </summary>
    /// <remarks>
    /// Lists the option settings required by the Server API verification path that are missing: the .p8 private key, API key ID, issuer ID, root CA certificate and bundle ID.
    /// </remarks>
    /// <param name="setting">Apple 支付配置 / Apple option setting</param>
    /// <returns>缺失配置项的名称，以逗号分隔；没有缺失时为空字符串 / The names of the missing settings, comma-separated; an empty string when nothing is missing</returns>
    private static string GetMissingServerApiConfig(ApplePaymentOptionSetting setting)
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(setting.ApplePaymentPrivateKey))
        {
            missing.Add("私钥内容(ApplePaymentPrivateKey)");
        }

        if (string.IsNullOrWhiteSpace(setting.ApplePaymentApiKeyId))
        {
            missing.Add("API密钥ID(ApplePaymentApiKeyId)");
        }

        if (string.IsNullOrWhiteSpace(setting.ApplePaymentIssuerId))
        {
            missing.Add("发行商ID(ApplePaymentIssuerId)");
        }

        if (string.IsNullOrWhiteSpace(setting.ApplePaymentRootCertificate))
        {
            missing.Add("Root CA证书(ApplePaymentRootCertificate)");
        }

        if (string.IsNullOrWhiteSpace(setting.ApplePaymentBundleId))
        {
            missing.Add("应用BundleID(ApplePaymentBundleId)");
        }

        return string.Join(", ", missing);
    }

    /// <summary>
    /// 将 UNIX 毫秒时间戳换算为日期时间（UTC 时钟时间，不转换为本地时区）；值为 null 或不大于 0 时返回 <see cref="DateTime.MinValue"/>。
    /// </summary>
    /// <remarks>
    /// Converts a UNIX millisecond timestamp to a date and time (UTC clock time, not converted to the local time zone); returns <see cref="DateTime.MinValue"/> when the value is null or not greater than 0.
    /// </remarks>
    /// <param name="milliseconds">UNIX 毫秒时间戳，可为 null / UNIX millisecond timestamp; may be null</param>
    /// <returns>换算后的日期时间；值为 null 或不大于 0 时为 <see cref="DateTime.MinValue"/> / The converted date and time; <see cref="DateTime.MinValue"/> when the value is null or not greater than 0</returns>
    private static DateTime FromUnixTimeMilliseconds(long? milliseconds)
    {
        if (milliseconds == null || milliseconds.Value <= 0)
        {
            return DateTime.MinValue;
        }

        return DateTimeOffset.FromUnixTimeMilliseconds(milliseconds.Value).DateTime;
    }
}