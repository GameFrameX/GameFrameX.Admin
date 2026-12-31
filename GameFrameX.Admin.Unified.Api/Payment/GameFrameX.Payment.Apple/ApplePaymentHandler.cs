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
/// <para>收据校验按交易数据形态分两条路径：带 <c>ReceiptData</c>（StoreKit 1 收据）时调用 verifyReceipt 接口；
/// 只带 <c>TransactionId</c>（StoreKit 2 交易号）时通过 App Store Server API 拉取交易并对 JWS 验签。两条路径映射为同一验证结果。</para>
/// </summary>
/// <remarks>
/// <para>Apple payment channel handler.</para>
/// <para>Receipt verification takes one of two paths depending on the shape of the transaction data: with <c>ReceiptData</c> (a StoreKit 1 receipt) it calls the verifyReceipt endpoint; with only <c>TransactionId</c> (a StoreKit 2 transaction ID) it fetches the transaction through the App Store Server API and verifies the JWS signature. Both paths map to the same verification result.</para>
/// </remarks>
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
    /// Creates an order. Apple In-App Purchase needs no server-side pre-order, so this returns success with the client payment flag set; the output carries the player's role ID and the product id, and the client verifies with a receipt or transaction ID after the purchase completes.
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

    /// <summary>
    /// 验证支付回执。按交易数据形态路由：带 <c>ReceiptData</c> 时调用 Apple verifyReceipt 接口并校验收据中的应用内购买记录；
    /// 只带 <c>TransactionId</c> 时通过 App Store Server API 拉取交易、用 x5c 证书链验证 JWS 签名后校验交易内容。
    /// 两条路径都要求交易号、Bundle ID、产品 ID、用户、订单与环境之一致，幂等键为 Apple 交易号。
    /// 参数类型不符、配置缺失或任一校验不通过均返回失败结果，不抛出异常。
    /// </summary>
    /// <remarks>
    /// <para>Verifies a payment receipt. The request is routed by the shape of the transaction data: with <c>ReceiptData</c> it calls the Apple verifyReceipt endpoint and checks the in-app purchase record inside the receipt; with only <c>TransactionId</c> it fetches the transaction through the App Store Server API, verifies the JWS signature with the x5c certificate chain and then checks the transaction content.</para>
    /// <para>Both paths require the transaction ID, bundle ID, product ID, user, order and environment to match; the idempotency key is the Apple transaction ID. A wrong parameter type, missing option settings or any failed check returns a failed result instead of throwing.</para>
    /// </remarks>
    /// <param name="entity">订单实体 / Order entity</param>
    /// <param name="transactionData">交易数据，必须是 <see cref="AppleTransactionData"/> / Transaction data; must be an <see cref="AppleTransactionData"/></param>
    /// <param name="httpClient">用于调用 Apple 接口的 HTTP 客户端 / HTTP client used to call Apple endpoints</param>
    /// <param name="optionSetting">支付配置，必须是 <see cref="Option.ApplePaymentOptionSetting"/> / Option setting; must be an <see cref="Option.ApplePaymentOptionSetting"/></param>
    /// <returns>验证成功时为携带 <see cref="AppleVerifyReceiptResponse"/> 的成功结果；否则为带失败原因的失败结果 / A successful result carrying a <see cref="AppleVerifyReceiptResponse"/> when verified; otherwise a failed result with the failure reason</returns>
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

            // 收据为空时按 StoreKit 2 处理：只凭交易号走 App Store Server API，不回退到 verifyReceipt
            if (string.IsNullOrEmpty(appleTransactionData.ReceiptData))
            {
                if (string.IsNullOrEmpty(appleTransactionData.TransactionId))
                {
                    return PaymentChannelVerifyReceiptResponse.Fail("收据数据与交易ID不能同时为空");
                }

                return await VerifyViaServerApiAsync(entity, appleTransactionData, httpClient, applePayOptionSetting);
            }

            // StoreKit 1 收据路径：交易号必填，用于在收据的应用内购买记录中定位本次交易
            if (string.IsNullOrEmpty(appleTransactionData.TransactionId))
            {
                return PaymentChannelVerifyReceiptResponse.Fail("交易ID不能为空");
            }

            var verificationManager = new AppleReceiptVerificationManager(applePayOptionSetting);

            var verificationResponse = await verificationManager.VerifyReceiptAsync(appleTransactionData.ReceiptData, httpClient);

            if (verificationResponse == null)
            {
                return PaymentChannelVerifyReceiptResponse.Fail("收据验证响应为空");
            }

            if (!verificationManager.IsVerificationSuccessful(verificationResponse))
            {
                var errorMessage = GetAppleErrorMessage(verificationResponse.Status);
                return PaymentChannelVerifyReceiptResponse.Fail($"收据验证失败，状态码: {verificationResponse.Status}, 错误: {errorMessage}");
            }

            if (!verificationManager.ValidateBundleId(verificationResponse))
            {
                return PaymentChannelVerifyReceiptResponse.Fail($"Bundle ID不匹配，期望: {applePayOptionSetting.ApplePaymentBundleId}, 实际: {verificationResponse.Receipt?.BundleId}");
            }

            var transactionInfo = verificationManager.ExtractTransactionInfo(verificationResponse, appleTransactionData.TransactionId);
            if (transactionInfo == null)
            {
                return PaymentChannelVerifyReceiptResponse.Fail($"未找到交易ID为 {appleTransactionData.TransactionId} 的交易记录");
            }

            // 产品 ID 优先取交易数据声明的期望值，否则取订单商品编号；两者都为空时跳过校验
            var expectedProductId = !string.IsNullOrWhiteSpace(appleTransactionData.ExpectedProductId)
                                        ? appleTransactionData.ExpectedProductId
                                        : entity.ProductId;
            if (!string.IsNullOrWhiteSpace(expectedProductId) &&
                !transactionInfo.ProductId.Equals(expectedProductId, StringComparison.OrdinalIgnoreCase))
            {
                return PaymentChannelVerifyReceiptResponse.Fail($"产品ID不匹配，期望: {expectedProductId}, 实际: {transactionInfo.ProductId}");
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

            if (!string.IsNullOrWhiteSpace(appleTransactionData.OriginalTransactionId) &&
                !string.Equals(transactionInfo.OriginalTransactionId, appleTransactionData.OriginalTransactionId, StringComparison.OrdinalIgnoreCase))
            {
                return PaymentChannelVerifyReceiptResponse.Fail($"原始交易ID不匹配，期望: {appleTransactionData.OriginalTransactionId}, 实际: {transactionInfo.OriginalTransactionId}");
            }

            var isSandboxReceipt = verificationResponse.IsSandboxReceipt || string.Equals(verificationResponse.Environment, "Sandbox", StringComparison.OrdinalIgnoreCase);
            if (entity.IsSandbox != isSandboxReceipt)
            {
                return PaymentChannelVerifyReceiptResponse.Fail($"收据环境不匹配，订单沙盒: {entity.IsSandbox}, 收据沙盒: {isSandboxReceipt}");
            }

            var purchaseDate = ParseAppleDate(transactionInfo.PurchaseDate, transactionInfo.PurchaseDateMs);
            var originalPurchaseDate = ParseAppleDate(transactionInfo.OriginalPurchaseDate, transactionInfo.OriginalPurchaseDateMs);
            var receiptCreationDate = ParseAppleDate(verificationResponse.Receipt?.ReceiptCreationDate, verificationResponse.Receipt?.ReceiptCreationDateMs);
            var requestDate = ParseAppleDate(verificationResponse.Receipt?.RequestDate, verificationResponse.Receipt?.RequestDateMs);

            var verificationResult = new AppleVerifyReceiptResponse
            {
                IsSuccess = true,
                // 边界映射：Apple 外部字段 product_id（transactionInfo.ProductId）→ 内部商品编号 ProductId。
                ProductId = transactionInfo.ProductId,
                PlayerId = appleTransactionData.UserId,
                OrderId = transactionInfo.TransactionId,
                ChannelTransactionId = transactionInfo.TransactionId,
                MerchantOrderId = entity.OrderId,
                AccountId = entity.AccountId,
                // StoreKit 1 不提供可信价格，验票适配层拒绝用于支付确认。
                Amount = 0,
                Currency = string.Empty,
                OrderStatus = "PURCHASED",
                IdempotencyKey = transactionInfo.TransactionId,
                TransactionId = transactionInfo.TransactionId,
                OriginalTransactionId = transactionInfo.OriginalTransactionId,
                PurchaseDate = purchaseDate,
                PurchaseDateMs = long.TryParse(transactionInfo.PurchaseDateMs, out var purchaseDateMs) ? purchaseDateMs : 0,
                OriginalPurchaseDate = originalPurchaseDate,
                OriginalPurchaseDateMs = long.TryParse(transactionInfo.OriginalPurchaseDateMs, out var originalPurchaseDateMs) ? originalPurchaseDateMs : 0,
                ExpiresDate = ParseAppleDate(transactionInfo.ExpiresDate, transactionInfo.ExpiresDateMs),
                ExpiresDateMs = long.TryParse(transactionInfo.ExpiresDateMs ?? "0", out var expiresDateMs) ? expiresDateMs : null,
                Quantity = int.TryParse(transactionInfo.Quantity, out var quantity) ? quantity : 1,
                BundleId = verificationResponse.Receipt?.BundleId ?? string.Empty,
                ApplicationVersion = verificationResponse.Receipt?.ApplicationVersion ?? string.Empty,
                IsSandbox = verificationResponse.IsSandboxReceipt || appleTransactionData.IsSandbox,
                Status = verificationResponse.Status,
                IsTrialPeriod = transactionInfo.IsTrialPeriod == "true",
                IsInIntroOfferPeriod = transactionInfo.IsInIntroOfferPeriod == "true",
                CancellationDate = ParseAppleDate(transactionInfo.CancellationDate, null),
                CancellationReason = transactionInfo.CancellationReason ?? string.Empty,
                WebOrderLineItemId = transactionInfo.WebOrderLineItemId ?? string.Empty,
                PromotionalOfferId = transactionInfo.PromotionalOfferId ?? string.Empty,
                SubscriptionGroupIdentifier = transactionInfo.SubscriptionGroupIdentifier ?? string.Empty,
                Environment = verificationResponse.Environment,
                ReceiptCreationDate = receiptCreationDate,
                ReceiptCreationDateMs = long.TryParse(verificationResponse.Receipt?.ReceiptCreationDateMs ?? "0", out var receiptCreationDateMs) ? receiptCreationDateMs : 0,
                RequestDate = requestDate,
                RequestDateMs = long.TryParse(verificationResponse.Receipt?.RequestDateMs ?? "0", out var requestDateMs) ? requestDateMs : 0,
            };

            return PaymentChannelVerifyReceiptResponse.Success(entity, verificationResult);
        }
        catch (Exception ex)
        {
            return PaymentChannelVerifyReceiptResponse.Fail($"验证Apple支付收据时发生错误: {ex.Message}");
        }
    }

    /// <summary>
    /// 解析 Apple 返回的日期：优先按毫秒时间戳换算，其次按日期字符串解析，都无法解析时返回 <see cref="DateTime.MinValue"/>。
    /// </summary>
    /// <remarks>
    /// Parses a date returned by Apple: the millisecond timestamp is converted first, then the date string is parsed; <see cref="DateTime.MinValue"/> is returned when neither can be parsed.
    /// </remarks>
    /// <param name="dateString">Apple 日期字符串，可为 null / Apple date string; may be null</param>
    /// <param name="dateMs">UNIX 毫秒时间戳字符串，可为 null / UNIX millisecond timestamp string; may be null</param>
    /// <returns>解析后的日期；无法解析时为 <see cref="DateTime.MinValue"/> / The parsed date; <see cref="DateTime.MinValue"/> when it cannot be parsed</returns>
    private DateTime ParseAppleDate(string? dateString, string? dateMs)
    {
        if (!string.IsNullOrEmpty(dateMs) && long.TryParse(dateMs, out var ms))
        {
            return DateTimeOffset.FromUnixTimeMilliseconds(ms).DateTime;
        }

        if (!string.IsNullOrEmpty(dateString) && DateTime.TryParse(dateString, out var date))
        {
            return date;
        }

        return DateTime.MinValue;
    }

    /// <summary>
    /// 获取 Apple verifyReceipt 状态码对应的说明文字。
    /// </summary>
    /// <remarks>
    /// Gets the description text for an Apple verifyReceipt status code.
    /// </remarks>
    /// <param name="status">Apple verifyReceipt 状态码 / Apple verifyReceipt status code</param>
    /// <returns>状态码的中文说明；未知状态码返回包含该状态码的提示 / The Chinese description of the status code; for an unknown status code, a message containing the code</returns>
    private string GetAppleErrorMessage(int status)
    {
        return status switch
        {
            0     => "成功",
            21000 => "App Store无法读取提供的JSON对象",
            21002 => "收据数据属性中的数据格式错误或缺失",
            21003 => "收据无法通过验证",
            21004 => "提供的共享密钥与您账户中的共享密钥不匹配",
            21005 => "收据服务器当前不可用",
            21006 => "此收据有效但订阅已过期",
            21007 => "此收据来自测试环境，但已发送到生产环境进行验证",
            21008 => "此收据来自生产环境，但已发送到测试环境进行验证",
            21009 => "内部数据访问错误",
            21010 => "找不到或删除了用户账户",
            _     => $"未知错误码: {status}",
        };
    }

    /// <summary>
    /// 通过 App Store Server API 验证 StoreKit 2 交易：拉取 Apple 签名的交易 JWS，用配置的 Root CA 验证 x5c 证书链并解码，
    /// 再校验交易号、Bundle ID、产品 ID、用户、订单与环境，映射为与收据路径相同的验证结果，幂等键为 Apple 交易号。
    /// Server API 所需配置任一缺失、验签失败或校验不通过都返回失败结果，不会回退到 verifyReceipt。
    /// </summary>
    /// <remarks>
    /// <para>Verifies a StoreKit 2 transaction through the App Store Server API: fetches the JWS-signed transaction from Apple, verifies the x5c certificate chain against the configured root CA and decodes it, then checks the transaction ID, bundle ID, product ID, user, order and environment, and maps the result to the same verification result as the receipt path, with the Apple transaction ID as the idempotency key.</para>
    /// <para>A missing Server API setting, a failed signature verification or a failed check returns a failed result; it never falls back to verifyReceipt.</para>
    /// </remarks>
    /// <param name="entity">订单实体 / Order entity</param>
    /// <param name="appleTransactionData">交易数据，其 <c>ReceiptData</c> 为空且 <c>TransactionId</c> 必填 / Transaction data whose <c>ReceiptData</c> is empty and whose <c>TransactionId</c> is required</param>
    /// <param name="httpClient">HTTP 客户端 / HTTP client</param>
    /// <param name="applePayOptionSetting">Apple 支付配置 / Apple option setting</param>
    /// <returns>验证成功时为携带 <see cref="AppleVerifyReceiptResponse"/> 的成功结果；否则为失败结果 / A successful result carrying an <see cref="AppleVerifyReceiptResponse"/> when verified; otherwise a failed result</returns>
    private static async Task<PaymentChannelVerifyReceiptResponse> VerifyViaServerApiAsync(IGamePlayerOrderBase entity, AppleTransactionData appleTransactionData, HttpClient httpClient, ApplePaymentOptionSetting applePayOptionSetting)
    {
        // fail-closed：Server API 所需配置任一缺失即失败，不回退 verifyReceipt 旧路径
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