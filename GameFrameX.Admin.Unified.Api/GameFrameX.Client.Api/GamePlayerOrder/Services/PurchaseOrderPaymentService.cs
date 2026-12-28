using System.Globalization;
using GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePlayerOrder.Services;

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
    private readonly FulfillmentIntentService _intents;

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
        _intents = new FulfillmentIntentService(database, clock);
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
    public Task<PurchaseOrderPaymentOutcome> ConfirmPaidAsync(long applicationId, string environment, PurchaseOrderPaymentFact fact)
    {
        if (string.IsNullOrEmpty(fact.Channel) || string.IsNullOrEmpty(fact.ProviderTransactionId) || fact.AmountMinor <= 0
            || fact.Currency.Length != 3 || (string.IsNullOrEmpty(fact.OutTradeNo)))
        {
            throw new ArgumentException("渠道支付事实缺少渠道、交易号、商户单号、金额或币种", nameof(fact));
        }

        // 同一渠道交易的并发通知由 ux_game_order_channel_transaction 唯一索引仲裁：流水落库冲突时回滚重试，重试后按已登记的流水走幂等分支。
        return OptimisticRetry.ExecuteAsync(() => ConfirmPaidCoreAsync(applicationId, environment, fact), PurchaseOrderService.IsUniqueViolation);
    }

    private async Task<PurchaseOrderPaymentOutcome> ConfirmPaidCoreAsync(long applicationId, string environment, PurchaseOrderPaymentFact fact)
    {
        var now = _clock.GetUtcNow().ToUnixTimeSeconds();
        await _database.Ado.BeginTranAsync();
        try
        {

            var repeated = await _database.Queryable<GameOrderChannelTransactionEntity>()
                .Where(row => row.ApplicationId == applicationId && row.Environment == environment && row.Channel == fact.Channel && row.MerchantScope == fact.MerchantScope && row.ProviderTransactionId == fact.ProviderTransactionId)
                .FirstAsync();
            if (repeated != null && (repeated.Environment != environment || repeated.OutTradeNo != fact.OutTradeNo
                || repeated.AmountMinor != fact.AmountMinor || repeated.Currency != fact.Currency))
            {
                await _database.Ado.CommitTranAsync();
                return new PurchaseOrderPaymentOutcome { Result = ChannelTransactionResult.Conflict };
            }

            if (repeated != null && repeated.Result != ChannelTransactionResult.Unbound)
            {
                await _database.Ado.CommitTranAsync();
                var repeatedOrder = repeated.OrderId == 0
                    ? null
                    : await _database.Queryable<GameOrderEntity>().Where(row => row.Id == repeated.OrderId).FirstAsync();
                if (repeatedOrder != null && !Matches(repeatedOrder, environment, fact))
                    { return new PurchaseOrderPaymentOutcome { Result = ChannelTransactionResult.Mismatch, Order = repeatedOrder }; }
                return new PurchaseOrderPaymentOutcome { Result = repeated.Result == ChannelTransactionResult.Confirmed ? ChannelTransactionResult.Duplicate : repeated.Result, Order = repeatedOrder };
            }

            var order = await FindOrderAsync(applicationId, environment, fact);
            if (order == null)
            {
                if (repeated != null)
                {
                    // 已在待绑定区：不重复记账。
                    await _database.Ado.CommitTranAsync();
                    return new PurchaseOrderPaymentOutcome { Result = ChannelTransactionResult.Unbound };
                }


                await RecordTransactionAsync(applicationId, environment, fact, ChannelTransactionResult.Unbound, 0);
                await _database.Ado.CommitTranAsync();
                return new PurchaseOrderPaymentOutcome { Result = ChannelTransactionResult.Unbound };
            }

            if (!Matches(order, environment, fact))
            {
                await RecordTransactionAsync(applicationId, environment, fact, ChannelTransactionResult.Mismatch, order.Id);
                await _database.Ado.CommitTranAsync();
                return new PurchaseOrderPaymentOutcome { Result = ChannelTransactionResult.Mismatch, Order = order };
            }

            var paidBefore = order.Status.IsPaid();
            if (paidBefore)
            {
                // 已付订单只接受同一交易的重复通知；另一笔交易命中同一单属于串单，隔离待查。
                if (string.Equals(order.ProviderTransactionId, fact.ProviderTransactionId, StringComparison.Ordinal))
                {
                    await RecordTransactionAsync(applicationId, environment, fact, ChannelTransactionResult.Duplicate, order.Id);
                    await _database.Ado.CommitTranAsync();
                    return new PurchaseOrderPaymentOutcome { Result = ChannelTransactionResult.Duplicate, Order = order };
                }

                await RecordTransactionAsync(applicationId, environment, fact, ChannelTransactionResult.Conflict, order.Id);
                await _database.Ado.CommitTranAsync();
                return new PurchaseOrderPaymentOutcome { Result = ChannelTransactionResult.Conflict, Order = order };
            }

            if (fact.PaidAt <= 0 && order.ObservedChannelTransactionId == fact.ProviderTransactionId && order.ObservedChannelPaidAt > 0)
                { fact = fact with { PaidAt = order.ObservedChannelPaidAt.Value }; }

            var affected = await _database.Updateable<GameOrderEntity>()
                .SetColumns(row => new GameOrderEntity
                {
                    Status = OrderStatusEnum.NotShipped,
                    ProviderTransactionId = fact.ProviderTransactionId,
                    PaidAt = fact.PaidAt > 0 ? fact.PaidAt : null,
                    PaymentObservedAt = now,
                    UpdateTime = now,
                })
                .Where(row => row.Id == order.Id && row.Status == order.Status && row.ApplicationId == applicationId && row.Environment == environment)
                .ExecuteCommandAsync();
            if (affected != 1)
            {
                // 并发认领失败：另一路已推进订单，按重复通知处理并重新读取。
                await _database.Ado.CommitTranAsync();
                var current = await _database.Queryable<GameOrderEntity>().Where(row => row.Id == order.Id).FirstAsync();
                return new PurchaseOrderPaymentOutcome
                {
                    Result = current != null && string.Equals(current.ProviderTransactionId, fact.ProviderTransactionId, StringComparison.Ordinal)
                        ? ChannelTransactionResult.Duplicate
                        : ChannelTransactionResult.Conflict,
                    Order = current,
                };
            }

            // 支付事实、订单认领与待发意图同一事务提交：确认成功即保证有且只有一条账本行等待投递。
            order.Status = OrderStatusEnum.NotShipped;
            order.ProviderTransactionId = fact.ProviderTransactionId;
            order.PaidAt = fact.PaidAt > 0 ? fact.PaidAt : null;
            await _intents.InsertPurchaseIntentAsync(order, 0, now);
            await RecordTransactionAsync(applicationId, environment, fact, ChannelTransactionResult.Confirmed, order.Id);
            await _database.Ado.CommitTranAsync();
            var confirmed = await _database.Queryable<GameOrderEntity>().Where(row => row.Id == order.Id).FirstAsync() ?? order;
            return new PurchaseOrderPaymentOutcome
            {
                Result = ChannelTransactionResult.Confirmed,
                Order = confirmed,
                NewlyPaid = true,
            };
        }
        catch
        {
            await _database.Ado.RollbackTranAsync();
            throw;
        }
    }

    private async Task RecordTransactionAsync(long applicationId, string environment, PurchaseOrderPaymentFact fact, string result, long orderId)
    {
        // 待绑定流水得出结论后以结论行替换，保持同一渠道交易只有一行。
        await _database.Deleteable<GameOrderChannelTransactionEntity>()
            .Where(row => row.ApplicationId == applicationId && row.Environment == environment && row.Channel == fact.Channel && row.MerchantScope == fact.MerchantScope && row.ProviderTransactionId == fact.ProviderTransactionId
                          && row.Result == ChannelTransactionResult.Unbound)
            .ExecuteCommandAsync();
        await _database.Insertable(new GameOrderChannelTransactionEntity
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
            OrderId = orderId,
            RawPayloadJson = fact.RawPayloadJson,
        }).ExecuteCommandAsync();
    }

    /// <summary>
    /// 支付事实对应的订单：公共核心同时服务直连、旧渠道与网页商城订单。优先按渠道交易号定位已绑定的订单，
    /// 否则按公开单号定位；两者都限定应用、环境、支付渠道与商户域。金额、币种与归属由 <see cref="Matches"/> 判定。
    /// </summary>
    private async Task<GameOrderEntity?> FindOrderAsync(long applicationId, string environment, PurchaseOrderPaymentFact fact)
    {
        var byTransaction = await _database.Queryable<GameOrderEntity>()
            .Where(row => row.ApplicationId == applicationId && row.Environment == environment && row.PayChannel == fact.Channel && row.MerchantScope == fact.MerchantScope && row.ProviderTransactionId == fact.ProviderTransactionId)
            .FirstAsync();
        if (byTransaction != null)
        {
            return byTransaction;
        }

        return await _database.Queryable<GameOrderEntity>()
            .Where(row => row.ApplicationId == applicationId && row.Environment == environment && row.PayChannel == fact.Channel && row.OrderId == fact.OutTradeNo)
            .FirstAsync();
    }

    private static bool Matches(GameOrderEntity order, string environment, PurchaseOrderPaymentFact fact)
    {
        return order.MerchantScope == fact.MerchantScope && order.OrderId == fact.OutTradeNo
               && (fact.ProductId == null || order.ProductId == fact.ProductId)
               && (fact.PayerDigest == null || order.ChannelPayerDigest == fact.PayerDigest)
               && order.Amount == fact.AmountMinor
               && string.Equals(order.Currency, fact.Currency, StringComparison.Ordinal)
               && string.Equals(order.Environment, environment, StringComparison.Ordinal)
               && string.Equals(order.PayChannel, fact.Channel, StringComparison.Ordinal);
    }
}
