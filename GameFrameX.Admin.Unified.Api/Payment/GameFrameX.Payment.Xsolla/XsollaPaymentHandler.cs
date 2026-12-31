using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.Abstract.Interface;
using GameFrameX.Payment.Abstract.Models;
using GameFrameX.Payment.Xsolla.Models;
using GameFrameX.Payment.Xsolla.Option;
using GameFrameX.Payment.Xsolla.Order;
using GameFrameX.Payment.Xsolla.Transaction;

namespace GameFrameX.Payment.Xsolla;

/// <summary>
/// Xsolla 支付渠道处理器：向 Xsolla 申请支付令牌完成下单，并按 Xsolla 交易记录验证支付回执。
/// </summary>
/// <remarks>
/// Xsolla payment channel handler: creates orders by requesting a payment token from Xsolla and verifies payment receipts against Xsolla transaction records.
/// </remarks>
public sealed class XsollaPaymentHandler : IPaymentChannelHandler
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
    /// 创建订单：向 Xsolla 申请支付令牌，并把 Xsolla 订单 ID 回写到订单实体。
    /// </summary>
    /// <remarks>
    /// Creates an order by requesting a payment token from Xsolla and writing the Xsolla order ID back to the order entity.
    /// <para>Any failure (an invalid option setting, a null argument, a user object without <c>IsSandbox</c>, or a failed Xsolla request) is returned as a failed result carrying the error message instead of being thrown.</para>
    /// </remarks>
    /// <param name="entity">订单实体，其中 Country 作为展示币种、ProductId 作为购买商品 / Order entity, whose Country is used as the display currency and whose ProductId is the purchased product</param>
    /// <param name="input">渠道特定的下单输入参数，当前实现未使用 / Channel-specific order creation input; unused by the current implementation</param>
    /// <param name="user">下单用户信息，需提供 <c>IsSandbox</c> 属性以决定是否走沙盒环境 / Purchasing user information; must expose an <c>IsSandbox</c> property that decides whether the sandbox environment is used</param>
    /// <param name="httpClient">HTTP客户端 / HTTP client</param>
    /// <param name="optionSetting">支付配置，须为 <see cref="XsollaPayOptionSetting"/> / Payment option setting; must be a <see cref="XsollaPayOptionSetting"/></param>
    /// <returns>订单创建结果；失败时携带错误信息 / The order creation result; carries the error message on failure</returns>
    public async Task<PaymentChannelCreateOrderResponse> CreateOrderAsync(IGamePlayerOrderBase entity, object input, object user, HttpClient httpClient, IPaymentOptionSetting optionSetting)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(optionSetting);
            var xsollaPayOptionSetting = (XsollaPayOptionSetting)optionSetting;
            var validationError = ValidateSettings(xsollaPayOptionSetting);
            if (!string.IsNullOrEmpty(validationError))
            {
                return PaymentChannelCreateOrderResponse.Fail(validationError);
            }

            // 环境从已绑定的订单快照读取。
            var gamePlayerOrder = entity;


            // 外部订单号取订单实体主键，购买数量固定为 1，展示币种取订单实体上的国家/币种字段。
            var orderManager = new OrderManager();
            var orderParams = new OrderManager.OrderParamsCreate
            {
                Sandbox = entity.IsSandbox,
            };

            orderParams.User.Id.Value = entity.PlayerId;
            orderParams.Settings.Currency = entity.Country;
            orderParams.User.Email.Value = xsollaPayOptionSetting.XsollaPaymentEmail;
            orderParams.Settings.ExternalId = gamePlayerOrder.Id.ToString();
            // 边界映射：内部商品编号 ProductId → Xsolla 令牌请求体外部字段 sku。
            orderParams.Purchase.Items.Add(new OrderManager.OrderParamsCreateItem(1, entity.ProductId));

            var orderParamsCreateOutput = await orderManager.CreateAsync(httpClient, orderParams, entity.ClientIp, optionSetting);
            gamePlayerOrder.OrderId = orderParamsCreateOutput.OrderId.ToString();

            // 订单实体回写的是 Xsolla 侧订单 ID；令牌供客户端打开 Xsolla 支付页。
            var output = new XsollaCreateOrderResponse
            {
                Token = orderParamsCreateOutput.Token,
                IsNeedPay = true,
                OrderId = orderParamsCreateOutput.OrderId.ToString(),
                PlayerId = entity.PlayerId,
                ProductId = entity.ProductId,
            };

            return PaymentChannelCreateOrderResponse.Success(gamePlayerOrder, output);
        }
        catch (Exception e)
        {
            return PaymentChannelCreateOrderResponse.Fail(e.Message);
        }
    }

    /// <summary>
    /// 验证支付回执：按外部订单 ID 或 Xsolla 交易 ID 查询交易，再校验状态、金额、币种、用户与商品编号。
    /// </summary>
    /// <remarks>
    /// Verifies the payment receipt: looks the transaction up by external order ID or Xsolla transaction ID, then checks its status, amount, currency, user and product id.
    /// <para>The transaction is looked up by external ID first and by transaction ID as a fallback. Amount (tolerance 0.01), currency, user ID and product id are checked only when the corresponding value is supplied in the transaction data.</para>
    /// <para>Any failure is returned as a failed result carrying the error message instead of being thrown.</para>
    /// </remarks>
    /// <param name="entity">订单实体，其 OrderId 作为商户订单号回填到验证结果 / Order entity, whose OrderId is reported as the merchant order number in the verification result</param>
    /// <param name="transactionData">交易数据，须为 <see cref="XsollaTransactionData"/> / Transaction data; must be a <see cref="XsollaTransactionData"/></param>
    /// <param name="httpClient">HTTP客户端 / HTTP client</param>
    /// <param name="optionSetting">支付配置，须为 <see cref="XsollaPayOptionSetting"/> / Payment option setting; must be a <see cref="XsollaPayOptionSetting"/></param>
    /// <returns>验证结果；未找到交易、校验不通过或发生异常时返回携带错误信息的失败结果 / The verification result; returns a failed result carrying the error message when the transaction is not found, a check fails or an error occurs</returns>
    public async Task<PaymentChannelVerifyReceiptResponse> VerifyReceiptAsync(IGamePlayerOrderBase entity, ITransactionData transactionData, HttpClient httpClient, IPaymentOptionSetting optionSetting)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(transactionData);
            ArgumentNullException.ThrowIfNull(httpClient);
            ArgumentNullException.ThrowIfNull(optionSetting);

            var xsollaPayOptionSetting = (XsollaPayOptionSetting)optionSetting;
            var validationError = ValidateSettings(xsollaPayOptionSetting);
            if (!string.IsNullOrEmpty(validationError))
            {
                return PaymentChannelVerifyReceiptResponse.Fail(validationError);
            }

            var xsollaTransactionData = (XsollaTransactionData)transactionData;

            var transactionManager = new TransactionManager();

            // 首先尝试根据外部订单ID查询交易
            XsollaTransaction? transaction = null;

            if (!string.IsNullOrEmpty(xsollaTransactionData.ExternalId))
            {
                var transactionResponse = await transactionManager.FindTransactionsByExternalIdAsync(httpClient, xsollaTransactionData.ExternalId, xsollaPayOptionSetting, xsollaTransactionData.IsSandbox);

                transaction = transactionResponse?.Transactions?.FirstOrDefault();
            }

            // 如果根据外部ID没找到，且有交易ID，则根据交易ID查询
            if (transaction == null && !string.IsNullOrEmpty(xsollaTransactionData.TransactionId))
            {
                if (long.TryParse(xsollaTransactionData.TransactionId, out var transactionId))
                {
                    transaction = await transactionManager.GetTransactionByIdAsync(httpClient, transactionId, xsollaPayOptionSetting, xsollaTransactionData.IsSandbox);
                }
            }

            if (transaction == null)
            {
                return PaymentChannelVerifyReceiptResponse.Fail("未找到对应的交易记录");
            }

            // 依次校验状态、金额、币种、用户与商品编号；除状态外只校验入参中提供了的字段。
            if (!TransactionManager.IsTransactionSuccessful(transaction))
            {
                return PaymentChannelVerifyReceiptResponse.Fail($"交易状态无效: {transaction.Status}");
            }

            // 验证交易金额（如果提供了金额信息）
            if (xsollaTransactionData.Amount > 0 && Math.Abs(transaction.Amount.Amount - xsollaTransactionData.Amount) > 0.01m)
            {
                return PaymentChannelVerifyReceiptResponse.Fail($"交易金额不匹配，期望: {xsollaTransactionData.Amount}, 实际: {transaction.Amount.Amount}");
            }

            // 验证货币类型（如果提供了货币信息）
            if (!string.IsNullOrEmpty(xsollaTransactionData.Currency) && !transaction.Amount.Currency.Equals(xsollaTransactionData.Currency, StringComparison.OrdinalIgnoreCase))
            {
                return PaymentChannelVerifyReceiptResponse.Fail($"货币类型不匹配，期望: {xsollaTransactionData.Currency}, 实际: {transaction.Amount.Currency}");
            }

            // 验证用户ID（如果提供了用户ID）
            if (!string.IsNullOrEmpty(xsollaTransactionData.UserId) && !transaction.User.Id.Equals(xsollaTransactionData.UserId, StringComparison.OrdinalIgnoreCase))
            {
                return PaymentChannelVerifyReceiptResponse.Fail($"用户ID不匹配，期望: {xsollaTransactionData.UserId}, 实际: {transaction.User.Id}");
            }

            // 验证商品编号（如果提供了）：内部商品编号与 Xsolla 交易商品的外部字段 sku 在此边界比较。
            if (!string.IsNullOrEmpty(xsollaTransactionData.ProductId))
            {
                var hasMatchingProduct = transaction.Purchase.Items.Any(item => item.Sku.Equals(xsollaTransactionData.ProductId, StringComparison.OrdinalIgnoreCase));

                if (!hasMatchingProduct)
                {
                    return PaymentChannelVerifyReceiptResponse.Fail($"商品编号不匹配: {xsollaTransactionData.ProductId}");
                }
            }

            // OrderId 与幂等键均取 Xsolla 交易 ID，同一笔交易重复验票会落到同一个键。
            var verificationResult = new XsollaVerifyReceiptResponse
            {
                IsSuccess = true,
                OrderId = transaction.TransactionId.ToString(),
                PlayerId = transaction.User.Id,
                // 边界映射：Xsolla 外部字段 purchase.items[].sku → 内部商品编号 ProductId。
                ProductId = transaction.Purchase.Items.FirstOrDefault()?.Sku ?? string.Empty,
                TransactionId = transaction.TransactionId.ToString(),
                ChannelTransactionId = transaction.TransactionId.ToString(),
                MerchantOrderId = entity.OrderId,
                AccountId = transaction.User.Id,
                ExternalId = transaction.ExternalId,
                Amount = transaction.Amount.Amount,
                Currency = transaction.Amount.Currency,
                TransactionStatus = transaction.Status,
                OrderStatus = transaction.Status,
                IdempotencyKey = transaction.TransactionId.ToString(),
                TransactionTime = transaction.UpdatedAt,
                IsSandbox = transaction.IsSandbox,
                UserEmail = transaction.User.Email,
                // 边界映射：回执商品项镜像 Xsolla 外部形态，Sku 保留外部名。
                Items = transaction.Purchase.Items.Select(item => new XsollaVerifyReceiptItem
                {
                    Sku = item.Sku,
                    Name = item.Name,
                    Quantity = item.Quantity,
                    Price = item.Price.Amount,
                    Currency = item.Price.Currency,
                }).ToList(),
            };

            return PaymentChannelVerifyReceiptResponse.Success(entity, verificationResult);
        }
        catch (Exception ex)
        {
            return PaymentChannelVerifyReceiptResponse.Fail($"验证Xsolla交易时发生错误: {ex.Message}");
        }
    }

    private static string ValidateSettings(XsollaPayOptionSetting settings)
    {
        if (settings.XsollaPaymentMerchantId <= 0)
        {
            return "Xsolla商户ID未配置";
        }

        if (settings.XsollaPaymentProjectId <= 0)
        {
            return "Xsolla项目ID未配置";
        }

        if (string.IsNullOrWhiteSpace(settings.XsollaPaymentApiKey))
        {
            return "Xsolla API密钥未配置";
        }

        if (string.IsNullOrWhiteSpace(settings.XsollaPaymentWebHookSecretKey))
        {
            return "Xsolla WebHook密钥未配置";
        }

        return string.Empty;
    }
}