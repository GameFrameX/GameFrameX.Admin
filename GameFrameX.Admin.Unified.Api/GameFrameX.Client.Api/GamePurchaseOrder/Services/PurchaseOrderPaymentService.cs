using System.Globalization;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

/// <summary>
/// 支付确认：把渠道支付事实原子落库并与订单绑定，同一事务内登记唯一待发意图。支付确认、游戏服授予与回执入账是三个独立持久点。
/// </summary>
/// <remarks>
/// Payment confirmation: atomically persists the channel payment fact, binds it to the order and registers the unique delivery intent in the
/// same transaction. Payment confirmation, the game-server grant and receipt booking are three separate persistence points.
/// </remarks>
public sealed class PurchaseOrderPaymentService
{
    private readonly ISqlSugarClient _database;
    private readonly TimeProvider _clock;

    /// <summary>
    /// 创建服务。
    /// </summary>
    /// <remarks>
    /// Creates the service.
    /// </remarks>
    /// <param name="database">主库连接 / Main database connection</param>
    /// <param name="clock">时钟 / Clock</param>
    public PurchaseOrderPaymentService(ISqlSugarClient database, TimeProvider clock)
    {
        _database = database;
        _clock = clock;
    }

    /// <summary>
    /// 组装待发意图键。
    /// </summary>
    /// <remarks>
    /// Builds the delivery intent key.
    /// </remarks>
    /// <param name="applicationId">应用主键 / Application primary key</param>
    /// <param name="publicOrderId">公开单号 / Public order identifier</param>
    /// <returns>意图键 / Intent key</returns>
    public static string BuildFulfillmentKey(long applicationId, string publicOrderId)
    {
        return "purchase:" + applicationId.ToString(CultureInfo.InvariantCulture) + ":" + publicOrderId;
    }

    /// <summary>
    /// 登记一笔渠道支付事实。重复交易幂等；金额/币种/环境不符只隔离不发放；查无订单进入待绑定区。
    /// </summary>
    /// <remarks>
    /// Records a channel payment fact. Repeated transactions are idempotent; amount, currency or environment mismatches are isolated
    /// without granting; unknown orders are parked as unbound.
    /// </remarks>
    /// <param name="applicationId">应用主键 / Application primary key</param>
    /// <param name="environment">服务端交易环境 / Server trade environment</param>
    /// <param name="fact">渠道支付事实 / Channel payment fact</param>
    /// <returns>确认结果 / Confirmation result</returns>
    public async Task<PurchaseOrderPaymentOutcome> ConfirmPaidAsync(long applicationId, string environment, PurchaseOrderPaymentFact fact)
    {
        if (string.IsNullOrEmpty(fact.Channel) || string.IsNullOrEmpty(fact.ProviderTransactionId) || fact.AmountMinor <= 0
            || fact.Currency.Length != 3 || (string.IsNullOrEmpty(fact.OutTradeNo)))
        {
            throw new ArgumentException("渠道支付事实缺少渠道、交易号、商户单号、金额或币种", nameof(fact));
        }

        var now = _clock.GetUtcNow().ToUnixTimeSeconds();
        await _database.Ado.BeginTranAsync();
        try
        {
            if (_database.CurrentConnectionConfig.DbType == DbType.PostgreSQL)
            {
                await _database.Ado.ExecuteCommandAsync("SELECT pg_advisory_xact_lock(hashtextextended(@key, 413))",
                    new SugarParameter("@key", applicationId + "|" + environment + "|" + fact.Channel + "|" + fact.MerchantScope + "|" + fact.ProviderTransactionId));
            }

            var repeated = await _database.Queryable<GamePurchaseOrderChannelTransactionEntity>()
                .Where(row => row.ApplicationId == applicationId && row.Environment == environment && row.Channel == fact.Channel && row.MerchantScope == fact.MerchantScope && row.ProviderTransactionId == fact.ProviderTransactionId)
                .FirstAsync();
            if (repeated != null && (repeated.Environment != environment || repeated.OutTradeNo != fact.OutTradeNo
                || repeated.AmountMinor != fact.AmountMinor || repeated.Currency != fact.Currency))
            {
                await _database.Ado.CommitTranAsync();
                return new PurchaseOrderPaymentOutcome { Result = PurchaseOrderTransactionResult.Conflict };
            }

            if (repeated != null && repeated.Result != PurchaseOrderTransactionResult.Unbound)
            {
                await _database.Ado.CommitTranAsync();
                var repeatedOrder = repeated.PurchaseOrderId == 0
                    ? null
                    : await _database.Queryable<GamePurchaseOrderEntity>().Where(row => row.Id == repeated.PurchaseOrderId).FirstAsync();
                if (repeatedOrder != null && !Matches(repeatedOrder, environment, fact))
                    { return new PurchaseOrderPaymentOutcome { Result = PurchaseOrderTransactionResult.Mismatch, Order = repeatedOrder }; }
                return new PurchaseOrderPaymentOutcome { Result = repeated.Result == PurchaseOrderTransactionResult.Confirmed ? PurchaseOrderTransactionResult.Duplicate : repeated.Result, Order = repeatedOrder };
            }

            var order = await FindOrderAsync(applicationId, environment, fact);
            if (order == null)
            {
                if (repeated != null)
                {
                    // 已在待绑定区：不重复记账。
                    await _database.Ado.CommitTranAsync();
                    return new PurchaseOrderPaymentOutcome { Result = PurchaseOrderTransactionResult.Unbound };
                }


                await RecordTransactionAsync(applicationId, environment, fact, PurchaseOrderTransactionResult.Unbound, 0);
                await _database.Ado.CommitTranAsync();
                return new PurchaseOrderPaymentOutcome { Result = PurchaseOrderTransactionResult.Unbound };
            }

            if (!Matches(order, environment, fact))
            {
                await RecordTransactionAsync(applicationId, environment, fact, PurchaseOrderTransactionResult.Mismatch, order.Id);
                await _database.Ado.CommitTranAsync();
                return new PurchaseOrderPaymentOutcome { Result = PurchaseOrderTransactionResult.Mismatch, Order = order };
            }

            var paidBefore = PurchaseOrderPaymentState.IsPaid(order.PaymentState);
            if (paidBefore)
            {
                // 已付订单只接受同一交易的重复通知；另一笔交易命中同一单属于串单，隔离待查。
                if (string.Equals(order.ProviderTransactionId, fact.ProviderTransactionId, StringComparison.Ordinal))
                {
                    await RecordTransactionAsync(applicationId, environment, fact, PurchaseOrderTransactionResult.Duplicate, order.Id);
                    await _database.Ado.CommitTranAsync();
                    return new PurchaseOrderPaymentOutcome { Result = PurchaseOrderTransactionResult.Duplicate, Order = order };
                }

                await RecordTransactionAsync(applicationId, environment, fact, PurchaseOrderTransactionResult.Conflict, order.Id);
                await _database.Ado.CommitTranAsync();
                return new PurchaseOrderPaymentOutcome { Result = PurchaseOrderTransactionResult.Conflict, Order = order };
            }

            if (fact.PaidAt <= 0 && order.ObservedChannelTransactionId == fact.ProviderTransactionId && order.ObservedChannelPaidAt > 0)
                { fact = fact with { PaidAt = order.ObservedChannelPaidAt.Value }; }

            var latePaid = order.PaymentState == PurchaseOrderPaymentState.ClosedUnpaid || (fact.PaidAt > 0 && fact.PaidAt >= order.ExpiresAt);
            var nextState = latePaid ? PurchaseOrderPaymentState.LatePaid : PurchaseOrderPaymentState.Paid;
            var affected = await _database.Updateable<GamePurchaseOrderEntity>()
                .SetColumns(row => new GamePurchaseOrderEntity
                {
                    PaymentState = nextState,
                    ProviderTransactionId = fact.ProviderTransactionId,
                    PaidAt = fact.PaidAt > 0 ? fact.PaidAt : null,
                    PaymentObservedAt = now,
                    DeliveryState = PurchaseOrderDeliveryState.Pending,
                    FulfillmentKey = BuildFulfillmentKey(applicationId, order.PublicOrderId),
                    UpdateTime = now,
                })
                .Where(row => row.Id == order.Id && row.PaymentState == order.PaymentState && row.ApplicationId == applicationId && row.Environment == environment)
                .ExecuteCommandAsync();
            if (affected != 1)
            {
                // 并发认领失败：另一路已推进订单，按重复通知处理并重新读取。
                await _database.Ado.CommitTranAsync();
                var current = await _database.Queryable<GamePurchaseOrderEntity>().Where(row => row.Id == order.Id).FirstAsync();
                return new PurchaseOrderPaymentOutcome
                {
                    Result = current != null && string.Equals(current.ProviderTransactionId, fact.ProviderTransactionId, StringComparison.Ordinal)
                        ? PurchaseOrderTransactionResult.Duplicate
                        : PurchaseOrderTransactionResult.Conflict,
                    Order = current,
                };
            }

            var intent = await CreateIntentAsync(order, applicationId, now);
            await RecordTransactionAsync(applicationId, environment, fact, PurchaseOrderTransactionResult.Confirmed, order.Id);
            await _database.Ado.CommitTranAsync();
            var confirmed = await _database.Queryable<GamePurchaseOrderEntity>().Where(row => row.Id == order.Id).FirstAsync() ?? order;
            return new PurchaseOrderPaymentOutcome
            {
                Result = PurchaseOrderTransactionResult.Confirmed,
                Order = confirmed,
                NewlyPaid = true,
                LatePaid = latePaid,
            };
        }
        catch
        {
            await _database.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>
    /// 为已付但缺少意图的订单补建意图（对账修复）。已有意图或已进入人工核对的不重复建。
    /// </summary>
    /// <remarks>
    /// Recreates the missing intent of a paid order (reconciliation repair). Orders that already have an intent or are under manual review are skipped.
    /// </remarks>
    /// <param name="order">已付订单 / Paid order</param>
    /// <returns>新建或已存在的意图；订单无需意图时为 null / The created or existing intent, or null when the order needs none</returns>
    public async Task<GamePurchaseOrderFulfillmentEntity?> EnsureIntentAsync(GamePurchaseOrderEntity order)
    {
        if (!PurchaseOrderPaymentState.IsPaid(order.PaymentState))
        {
            return null;
        }

        var existing = await _database.Queryable<GamePurchaseOrderFulfillmentEntity>()
            .Where(row => row.ApplicationId == order.ApplicationId && row.FulfillmentKey == BuildFulfillmentKey(order.ApplicationId, order.PublicOrderId))
            .FirstAsync();
        if (existing != null)
        {
            return existing;
        }

        if (order.DeliveryState == PurchaseOrderDeliveryState.Review)
        {
            return null;
        }

        await _database.Ado.BeginTranAsync();
        try
        {
            var created = await CreateIntentAsync(order, order.ApplicationId, _clock.GetUtcNow().ToUnixTimeSeconds());
            await _database.Ado.CommitTranAsync();
            return created;
        }
        catch
        {
            await _database.Ado.RollbackTranAsync();
            throw;
        }
    }

    private async Task<GamePurchaseOrderFulfillmentEntity?> CreateIntentAsync(GamePurchaseOrderEntity order, long applicationId, long now)
    {
        var key = BuildFulfillmentKey(applicationId, order.PublicOrderId);
        if (await _database.Queryable<GamePurchaseOrderFulfillmentEntity>().AnyAsync(row => row.ApplicationId == applicationId && row.FulfillmentKey == key))
        {
            return null;
        }

        var intent = await _database.Insertable(new GamePurchaseOrderFulfillmentEntity
        {
            ApplicationId = applicationId,
            Environment = order.Environment,
            AreaId = order.AreaId,
            PurchaseOrderId = order.Id,
            PublicOrderId = order.PublicOrderId,
            FulfillmentKey = key,
            EventId = Guid.NewGuid().ToString("D"),
            State = PurchaseOrderDeliveryState.Pending,
            AttemptCount = 0,
            NextAttemptAt = now,
            FirstAttemptAt = 0,
            LeaseOwner = null,
            LeaseUntil = 0,
        }).ExecuteReturnEntityAsync();
        return intent;
    }

    private async Task RecordTransactionAsync(long applicationId, string environment, PurchaseOrderPaymentFact fact, string result, long orderId)
    {
        // 待绑定流水得出结论后以结论行替换，保持同一渠道交易只有一行。
        await _database.Deleteable<GamePurchaseOrderChannelTransactionEntity>()
            .Where(row => row.ApplicationId == applicationId && row.Environment == environment && row.Channel == fact.Channel && row.MerchantScope == fact.MerchantScope && row.ProviderTransactionId == fact.ProviderTransactionId
                          && row.Result == PurchaseOrderTransactionResult.Unbound)
            .ExecuteCommandAsync();
        await _database.Insertable(new GamePurchaseOrderChannelTransactionEntity
        {
            ApplicationId = applicationId,
            Environment = environment,
            Channel = fact.Channel,
            MerchantScope = fact.MerchantScope,
            ProviderTransactionId = fact.ProviderTransactionId,
            OutTradeNo = fact.OutTradeNo,
            AmountMinor = fact.AmountMinor,
            Currency = fact.Currency,
            PaidAt = fact.PaidAt,
            Result = result,
            PurchaseOrderId = orderId,
            RawPayloadJson = fact.RawPayloadJson,
        }).ExecuteCommandAsync();
    }

    private async Task<GamePurchaseOrderEntity?> FindOrderAsync(long applicationId, string environment, PurchaseOrderPaymentFact fact)
    {
        var byTransaction = await _database.Queryable<GamePurchaseOrderEntity>()
            .Where(row => row.ApplicationId == applicationId && row.Environment == environment && row.Channel == fact.Channel && row.MerchantScope == fact.MerchantScope && row.ProviderTransactionId == fact.ProviderTransactionId)
            .FirstAsync();
        if (byTransaction != null)
        {
            return byTransaction;
        }

        return await _database.Queryable<GamePurchaseOrderEntity>()
            .Where(row => row.ApplicationId == applicationId && row.Environment == environment && row.Channel == fact.Channel && row.ChannelOutTradeNo == fact.OutTradeNo)
            .FirstAsync();
    }

    private static bool Matches(GamePurchaseOrderEntity order, string environment, PurchaseOrderPaymentFact fact)
    {
        return order.MerchantScope == fact.MerchantScope && order.ChannelOutTradeNo == fact.OutTradeNo
               && (fact.ProductId == null || order.ProductId == fact.ProductId)
               && (fact.PayerDigest == null || order.ChannelPayerDigest == fact.PayerDigest)
               && order.AmountMinor == fact.AmountMinor
               && string.Equals(order.Currency, fact.Currency, StringComparison.Ordinal)
               && string.Equals(order.Environment, environment, StringComparison.Ordinal)
               && string.Equals(order.Channel, fact.Channel, StringComparison.Ordinal);
    }
}
