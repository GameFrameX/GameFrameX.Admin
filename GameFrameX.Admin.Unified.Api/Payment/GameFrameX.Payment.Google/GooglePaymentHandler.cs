using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.Abstract.Interface;
using GameFrameX.Payment.Abstract.Models;
using GameFrameX.Payment.Google.Models;
using GameFrameX.Payment.Google.Models.CreateOrder;
using GameFrameX.Payment.Google.Models.Receipt;
using GameFrameX.Payment.Google.Option;

namespace GameFrameX.Payment.Google;

/// <summary>
/// Google Play 支付渠道处理器：下单只回传玩家与商品，由客户端 SDK 发起购买；验票通过 Android Publisher API 查询购买并逐项核对归属。
/// </summary>
/// <remarks>
/// Google Play payment channel handler: creating an order only returns the player and the product so that the client SDK starts the purchase, and verifying a receipt queries the purchase through the Android Publisher API and checks ownership item by item.
/// </remarks>
public sealed class GooglePaymentHandler : IPaymentChannelHandler
{
    /// <summary>
    /// 支付渠道名称，固定为 "google"。
    /// </summary>
    /// <remarks>
    /// Gets the payment channel name, which is fixed to "google".
    /// </remarks>
    /// <value>支付渠道名称 / Payment channel name</value>
    public string ChannelName
    {
        get { return "google"; }
    }

    /// <summary>
    /// 创建订单。不调用 Google 接口，只把订单的玩家与商品整理成下单结果返回；
    /// 任何异常都被捕获并转为携带错误消息的失败结果，不抛出。
    /// </summary>
    /// <remarks>
    /// Creates an order. No Google API is called; the player and product of the order are packaged as the create order result.
    /// Any exception is caught and turned into a failed result carrying the error message instead of being thrown.
    /// </remarks>
    /// <param name="entity">订单实体 / Order entity</param>
    /// <param name="input">渠道特定的下单输入参数，当前实现未使用 / Channel-specific order creation input, currently unused</param>
    /// <param name="user">下单用户信息，当前实现未使用 / Purchasing user information, currently unused</param>
    /// <param name="httpClient">HTTP 客户端，当前实现未使用 / HTTP client, currently unused</param>
    /// <param name="optionSetting">支付配置，当前实现未使用 / Payment option setting, currently unused</param>
    /// <returns>订单创建结果；异常时为携带错误消息的失败结果 / The order creation result, or a failed result carrying the error message when an exception occurs</returns>
    public async Task<PaymentChannelCreateOrderResponse> CreateOrderAsync(IGamePlayerOrderBase entity, object input, object user, HttpClient httpClient, IPaymentOptionSetting optionSetting)
    {
        try
        {
            // Google 下单不调用渠道接口，仅回传玩家与商品，由客户端 SDK 发起购买。
            var output = new GoogleCreateOrderResponse
            {
                IsNeedPay = true,
                PlayerId = entity.PlayerId,
                ProductId = entity.ProductId,
            };

            return PaymentChannelCreateOrderResponse.Success(entity, output);
        }
        catch (Exception e)
        {
            return await Task.FromResult(PaymentChannelCreateOrderResponse.Fail(e.Message));
        }
    }

    /// <summary>
    /// 验证支付回执：用购买令牌向 Google Play 查询购买，依次核对购买状态、商品、用户、订单号、归属、开发者载荷以及期望的消耗/确认状态，
    /// 全部一致才返回成功。参数类型不符、任一项不匹配或发生异常都返回携带错误消息的失败结果，不抛出。
    /// </summary>
    /// <remarks>
    /// Verifies the payment receipt: the purchase is queried from Google Play by its purchase token and then checked in order for the purchase state,
    /// product, user, order number, ownership, developer payload and the expected consumption/acknowledgement states; success is returned only when all of them match.
    /// A wrong argument type, any mismatch or an exception returns a failed result carrying the error message instead of throwing.
    /// </remarks>
    /// <param name="entity">订单实体；不能为 null / Order entity; must not be null</param>
    /// <param name="transactionData">交易数据，必须是 <see cref="GoogleTransactionData"/>；不能为 null / Transaction data, which must be a <see cref="GoogleTransactionData"/>; must not be null</param>
    /// <param name="httpClient">HTTP 客户端，当前实现未使用（Google 请求由 <see cref="GooglePlayApiManager"/> 自行发起） / HTTP client, currently unused because Google requests are sent by <see cref="GooglePlayApiManager"/></param>
    /// <param name="optionSetting">支付配置，必须是 <see cref="GooglePaymentOptionSetting"/>；不能为 null / Payment option setting, which must be a <see cref="GooglePaymentOptionSetting"/>; must not be null</param>
    /// <returns>验证结果；失败时携带错误消息 / The verification result, which carries the error message on failure</returns>
    public async Task<PaymentChannelVerifyReceiptResponse> VerifyReceiptAsync(IGamePlayerOrderBase entity, ITransactionData transactionData, HttpClient httpClient, IPaymentOptionSetting optionSetting)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(entity);
            ArgumentNullException.ThrowIfNull(transactionData);
            ArgumentNullException.ThrowIfNull(httpClient);
            ArgumentNullException.ThrowIfNull(optionSetting);

            if (optionSetting is not GooglePaymentOptionSetting googlePayOptionSetting)
            {
                return PaymentChannelVerifyReceiptResponse.Fail("Google支付配置类型错误");
            }

            if (transactionData is not GoogleTransactionData googleTransactionData)
            {
                return PaymentChannelVerifyReceiptResponse.Fail("Google交易数据类型错误");
            }

            // 购买令牌与商品 ID 缺一不可，直接拒绝。
            if (string.IsNullOrEmpty(googleTransactionData.PurchaseToken))
            {
                return PaymentChannelVerifyReceiptResponse.Fail("购买令牌不能为空");
            }

            if (string.IsNullOrEmpty(googleTransactionData.ProductId))
            {
                return PaymentChannelVerifyReceiptResponse.Fail("产品ID不能为空");
            }

            var packageName = !string.IsNullOrEmpty(googleTransactionData.PackageName) ? googleTransactionData.PackageName : googlePayOptionSetting.GooglePaymentPackageName;

            if (string.IsNullOrEmpty(packageName) || packageName != googlePayOptionSetting.GooglePaymentPackageName)
            {
                return PaymentChannelVerifyReceiptResponse.Fail("应用包名不能为空");
            }

            // 使用当前订单绑定的服务账号。
            using (var publisher = new GooglePlayApiManager(googlePayOptionSetting))
            {

                // Google 接口调用失败时返回 null，按未找到购买处理。
                var purchase = await publisher.VerifyPurchaseAsync(packageName, googleTransactionData.ProductId, googleTransactionData.PurchaseToken);

                if (purchase == null)
                {
                    return PaymentChannelVerifyReceiptResponse.Fail("未找到对应的购买记录");
                }

                // 购买状态必须是 0（已购买），已取消或待处理均拒绝。
                if (!GooglePlayApiManager.IsPurchaseValid(purchase) || googleTransactionData.IsSandbox != (purchase.PurchaseType is 0))
                {
                    return PaymentChannelVerifyReceiptResponse.Fail($"购买状态无效: {purchase.PurchaseState}");
                }

                if (!string.IsNullOrEmpty(purchase.ProductId) &&
                    !string.Equals(purchase.ProductId, googleTransactionData.ProductId, StringComparison.OrdinalIgnoreCase))
                {
                    return PaymentChannelVerifyReceiptResponse.Fail($"产品ID不匹配，期望: {googleTransactionData.ProductId}, 实际: {purchase.ProductId}");
                }

                if (!string.IsNullOrWhiteSpace(entity.ProductId) &&
                    !string.Equals(entity.ProductId, googleTransactionData.ProductId, StringComparison.OrdinalIgnoreCase))
                {
                    return PaymentChannelVerifyReceiptResponse.Fail($"订单商品不匹配，期望: {entity.ProductId}, 实际: {googleTransactionData.ProductId}");
                }

                if (!string.IsNullOrWhiteSpace(googleTransactionData.UserId) &&
                    !string.Equals(entity.PlayerId, googleTransactionData.UserId, StringComparison.OrdinalIgnoreCase))
                {
                    return PaymentChannelVerifyReceiptResponse.Fail($"用户不匹配，期望: {entity.PlayerId}, 实际: {googleTransactionData.UserId}");
                }

                // 以下订单号与归属核对项仅在提供了对应值时才比较。
                if (!string.IsNullOrWhiteSpace(googleTransactionData.OrderId) &&
                    !string.Equals(purchase.OrderId, googleTransactionData.OrderId, StringComparison.OrdinalIgnoreCase))
                {
                    return PaymentChannelVerifyReceiptResponse.Fail($"Google订单ID不匹配，期望: {googleTransactionData.OrderId}, 实际: {purchase.OrderId}");
                }

                if (!string.IsNullOrWhiteSpace(entity.OrderId) &&
                    !string.Equals(purchase.OrderId, entity.OrderId, StringComparison.OrdinalIgnoreCase))
                {
                    return PaymentChannelVerifyReceiptResponse.Fail($"订单实体Google订单ID不匹配，期望: {entity.OrderId}, 实际: {purchase.OrderId}");
                }

                // 订单归属：优先用交易数据里的混淆账号 ID，否则用订单主键；购买记录必须带该值且完全一致。
                var expectedObfuscatedAccountId = !string.IsNullOrWhiteSpace(googleTransactionData.ObfuscatedExternalAccountId)
                                                      ? googleTransactionData.ObfuscatedExternalAccountId
                                                      : entity.Id.ToString();
                if (string.IsNullOrWhiteSpace(purchase.ObfuscatedExternalAccountId) ||
                    !string.Equals(purchase.ObfuscatedExternalAccountId, expectedObfuscatedAccountId, StringComparison.OrdinalIgnoreCase))
                {
                    return PaymentChannelVerifyReceiptResponse.Fail($"订单归属不匹配，期望: {expectedObfuscatedAccountId}, 实际: {purchase.ObfuscatedExternalAccountId}");
                }

                // 用户归属：优先用交易数据里的混淆配置文件 ID，否则用用户 ID；期望值为空时跳过。
                var expectedObfuscatedProfileId = !string.IsNullOrWhiteSpace(googleTransactionData.ObfuscatedExternalProfileId)
                                                      ? googleTransactionData.ObfuscatedExternalProfileId
                                                      : googleTransactionData.UserId;
                if (!string.IsNullOrWhiteSpace(expectedObfuscatedProfileId) &&
                    !string.Equals(purchase.ObfuscatedExternalProfileId, expectedObfuscatedProfileId, StringComparison.OrdinalIgnoreCase))
                {
                    return PaymentChannelVerifyReceiptResponse.Fail($"用户归属不匹配，期望: {expectedObfuscatedProfileId}, 实际: {purchase.ObfuscatedExternalProfileId}");
                }

                // 验证开发者载荷（如果提供了）
                if (!string.IsNullOrEmpty(googleTransactionData.DeveloperPayload) &&
                    !string.Equals(purchase.DeveloperPayload, googleTransactionData.DeveloperPayload, StringComparison.OrdinalIgnoreCase))
                {
                    return PaymentChannelVerifyReceiptResponse.Fail($"开发者载荷不匹配");
                }

                // 验证消耗状态（如果指定了期望状态）
                if (googleTransactionData.ExpectedConsumptionState.HasValue && purchase.ConsumptionState != googleTransactionData.ExpectedConsumptionState.Value)
                {
                    return PaymentChannelVerifyReceiptResponse.Fail($"消耗状态不匹配，期望: {googleTransactionData.ExpectedConsumptionState}, 实际: {purchase.ConsumptionState}");
                }

                // 验证确认状态（如果指定了期望状态）
                if (googleTransactionData.ExpectedAcknowledgementState.HasValue && purchase.AcknowledgementState != googleTransactionData.ExpectedAcknowledgementState.Value)
                {
                    return PaymentChannelVerifyReceiptResponse.Fail($"确认状态不匹配，期望: {googleTransactionData.ExpectedAcknowledgementState}, 实际: {purchase.AcknowledgementState}");
                }

                // 创建验证成功的结果
                var total = await publisher.GetPaidTotalAsync(packageName, purchase.OrderId ?? string.Empty, googleTransactionData.PurchaseToken);
                if (total == null)
                {
                    return PaymentChannelVerifyReceiptResponse.Fail("Google 实付金额或币种缺失");
                }

                var verificationResult = new GoogleVerifyReceiptResponse
                {
                    IsSuccess = true,
                    // 边界映射：Google 外部字段 productId（purchase.productId）→ 内部商品编号 ProductId。
                    ProductId = purchase.ProductId ?? string.Empty,
                    PlayerId = googleTransactionData.UserId,
                    OrderId = purchase.OrderId ?? string.Empty,
                    ChannelTransactionId = purchase.OrderId ?? string.Empty,
                    MerchantOrderId = entity.OrderId,
                    AccountId = entity.AccountId,
                    Amount = total.Value.Amount,
                    Currency = total.Value.Currency,
                    OrderStatus = purchase.PurchaseState?.ToString() ?? string.Empty,
                    IdempotencyKey = purchase.OrderId ?? googleTransactionData.PurchaseToken,
                    PurchaseToken = googleTransactionData.PurchaseToken,
                    PurchaseState = purchase.PurchaseState ?? 0,
                    ConsumptionState = purchase.ConsumptionState ?? 0,
                    AcknowledgementState = purchase.AcknowledgementState ?? 0,
                    PurchaseType = purchase.PurchaseType,
                    PurchaseTimeMillis = purchase.PurchaseTimeMillis ?? 0,
                    RegionCode = purchase.RegionCode ?? string.Empty,
                    DeveloperPayload = purchase.DeveloperPayload ?? string.Empty,
                    ObfuscatedExternalAccountId = purchase.ObfuscatedExternalAccountId ?? string.Empty,
                    ObfuscatedExternalProfileId = purchase.ObfuscatedExternalProfileId ?? string.Empty,
                    Quantity = purchase.Quantity ?? 1,
                    RefundableQuantity = purchase.RefundableQuantity ?? 0,
                    IsSandbox = googleTransactionData.IsSandbox,
                    PackageName = packageName,
                };

                return PaymentChannelVerifyReceiptResponse.Success(entity, verificationResult);
            }
        }
        catch (Exception ex)
        {
            return PaymentChannelVerifyReceiptResponse.Fail($"验证Google Play交易时发生错误: {ex.Message}");
        }
    }
}