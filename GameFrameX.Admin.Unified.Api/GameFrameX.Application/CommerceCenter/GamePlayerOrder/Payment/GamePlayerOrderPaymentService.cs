using System.Globalization;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Logger;
using SqlSugar;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

/// <summary>
/// 统一支付确认核心：把渠道支付事实原子落库并与订单绑定，同一事务内登记唯一待发意图。直连、旧渠道与网页商城的网关回调经这里认领。支付确认、游戏服授予与回执入账是三个独立持久点。
/// 认领前在事务内核对：订单存在且归属与回调解析出的分包一致、订单支付渠道等于当前回调渠道、订单币种非空且与渠道事实币种全等、
/// 金额精确换算成分后与订单分值全等（小数部分非零直接拒绝，不截断、不四舍五入）、直连订单的商品号与付款人摘要全等。
/// 任何一项不符都是拒绝：零认领、零渠道流水、零意图、零投递，稳定拒绝码进日志与应答；只有订单币种为空例外留一条待人工账本行转核查。
/// </summary>
/// <remarks>
/// The unified payment confirmation core: atomically persists the channel payment fact, binds it to the order and registers the unique delivery
/// intent in the same transaction. Gateway callbacks converge here. Before claiming it verifies, inside the
/// transaction, that the order exists and belongs to the callback-resolved package, that the order's channel equals the calling callback's channel,
/// that the order currency is present and equals the channel's currency, that the amount converts exactly to minor units and equals the order amount
/// (a fractional minor amount is rejected, never truncated or rounded), and that product id and payer digest match for direct orders.
/// Any mismatch is a rejection with zero side effects and a stable reason code; only an empty order currency additionally leaves a ledger row for review.
/// </remarks>
public sealed class GamePlayerOrderPaymentService : ITransientDependency
{
    private readonly ISqlSugarClient _database;
    private readonly TimeProvider _clock;
    private readonly GamePlayerOrderFulfillmentIntentService _intents;

    /// <summary>
    /// 创建服务。
    /// </summary>
    /// <remarks>
    /// Creates the service.
    /// </remarks>
    /// <param name="database">主库连接 / Main database connection</param>
    /// <param name="clock">时钟 / Clock</param>
    public GamePlayerOrderPaymentService(ISqlSugarClient database, TimeProvider clock)
    {
        _database = database;
        _clock = clock;
        _intents = new GamePlayerOrderFulfillmentIntentService(database, clock);
    }

    /// <summary>
    /// 登记一笔渠道支付事实并认领订单。重复交易幂等；金额、币种、渠道或归属不符一律拒绝且不留任何写入；查无订单只返回未绑定结果。
    /// </summary>
    /// <remarks>
    /// Records a channel payment fact and claims the order. Repeated transactions are idempotent; amount, currency, channel or ownership mismatches
    /// are rejected without writing anything; unknown orders return unbound without a write.
    /// </remarks>
    /// <param name="applicationId">回调解析出的应用主键 / Application primary key resolved from the callback</param>
    /// <param name="environment">服务端交易环境 / Server trade environment</param>
    /// <param name="fact">渠道支付事实 / Channel payment fact</param>
    /// <returns>确认结果 / Confirmation result</returns>
    public async Task<GamePlayerOrderPaymentOutcome> ConfirmPaidAsync(long applicationId, string environment, GamePlayerOrderPaymentFact fact)
    {
        // 同一渠道交易的并发通知由 ux_game_player_order_channel_transaction 唯一索引仲裁：流水落库冲突时回滚重试，重试后按已登记的流水走幂等分支。
        var outcome = await OptimisticRetry.ExecuteAsync(() => ConfirmPaidCoreAsync(applicationId, environment, fact), GamePlayerOrderStorage.IsUniqueViolation);
        ClientRequestTrace.Current?.Write($"支付确认={outcome.Result} 原因={outcome.Reason} OrderId={outcome.Order?.OrderId} 状态={outcome.Order?.Status}");
        return outcome;
    }

    private async Task<GamePlayerOrderPaymentOutcome> ConfirmPaidCoreAsync(long applicationId, string environment, GamePlayerOrderPaymentFact fact)
    {
        var now = _clock.GetUtcNow().ToUnixTimeSeconds();
        ClientRequestTrace.Current?.Step("开启支付确认事务");
        await _database.Ado.BeginTranAsync();
        try
        {
            if (string.IsNullOrWhiteSpace(fact.Channel) || string.IsNullOrWhiteSpace(fact.ProviderTransactionId) ||
                string.IsNullOrWhiteSpace(fact.OutTradeNo) || fact.Currency?.Length != 3 ||
                (fact.AmountYuan == null && fact.AmountMinor <= 0) || fact.AmountYuan is <= 0 or > long.MaxValue / 100m)
            {
                ClientRequestTrace.Current?.Step("回滚支付事务");
                await _database.Ado.RollbackTranAsync();
                return Reject(GamePlayerOrderPaymentRejectionReasons.FactInvalid, null, fact);
            }

            if (fact.AmountYuan is { } yuan)
            {
                var minor = yuan * 100m;
                if (minor != decimal.Truncate(minor))
                {
                    ClientRequestTrace.Current?.Step("回滚支付事务");
                    await _database.Ado.RollbackTranAsync();
                    return Reject(GamePlayerOrderPaymentRejectionReasons.AmountFractional, null, fact);
                }

                fact = fact with { AmountMinor = (long)minor };
            }

            ClientRequestTrace.Current?.Step("核对渠道流水幂等性");
            var repeated = await _database.Queryable<GamePlayerOrderChannelTransactionEntity>()
                .Where(row => row.ApplicationId == applicationId && row.Environment == environment && row.Channel == fact.Channel && row.MerchantScope == fact.MerchantScope && row.ProviderTransactionId == fact.ProviderTransactionId)
                .FirstAsync();
            if ((fact.Report != null || fact.ReceiptReplay) && repeated?.Result != ChannelTransactionResult.Confirmed)
            {
                ClientRequestTrace.Current?.Step("回滚支付事务");
                await _database.Ado.RollbackTranAsync();
                return Reject(GamePlayerOrderPaymentRejectionReasons.FactInvalid, null, fact);
            }

            if (repeated != null && (repeated.Environment != environment || repeated.OutTradeNo != fact.OutTradeNo
                                                                         || repeated.AmountMinor != fact.AmountMinor || repeated.Currency != fact.Currency))
            {
                ClientRequestTrace.Current?.Step("提交支付事务");
                await _database.Ado.CommitTranAsync();
                return new GamePlayerOrderPaymentOutcome { Result = ChannelTransactionResult.Conflict };
            }

            if (repeated != null && repeated.Result != ChannelTransactionResult.Unbound)
            {
                var repeatedOrder = repeated.OrderId == 0
                    ? null
                    : await _database.Queryable<GamePlayerOrderEntity>().Where(row => row.Id == repeated.OrderId && row.ApplicationId == applicationId).FirstAsync();
                var matches = repeatedOrder != null && Matches(repeatedOrder, environment, fact);
                if (matches && fact.ReceiptReplay)
                {
                    matches = repeatedOrder!.Status.IsPaid() && repeatedOrder.ProviderTransactionId == fact.ProviderTransactionId;
                }

                if (matches && fact.Report is { } report)
                {
                    var existing = repeatedOrder!;
                    matches = existing.Status.IsPaid() && existing.ProviderTransactionId == fact.ProviderTransactionId &&
                              await _database.Updateable<GamePlayerOrderEntity>()
                                  .SetColumns(row => new GamePlayerOrderEntity { Level = report.Level, StrScene = report.StrScene, ReportKey = report.OrderId })
                                  .Where(row => row.Id == existing.Id && row.ApplicationId == applicationId && !row.IsDirectPurchase &&
                                                row.IsDeleted == false && row.AccountId == existing.AccountId && row.SourcePackageId == report.PackageId &&
                                                row.Status == existing.Status && row.PayChannel == fact.Channel && row.ProviderTransactionId == fact.ProviderTransactionId &&
                                                row.Amount == existing.Amount && row.Currency == fact.Currency &&
                                                (row.ReportKey == report.OrderId || (row.ReportKey == null && row.OrderId == report.OrderId)))
                                  .ExecuteCommandAsync() == 1;
                }

                ClientRequestTrace.Current?.Step("提交支付事务");
                await _database.Ado.CommitTranAsync();
                if (!matches)
                    // 同一渠道交易已绑定的订单不再与本次事实一致（例如属于另一张订单）：不能按重复通知处理。
                {
                    return new GamePlayerOrderPaymentOutcome { Result = ChannelTransactionResult.Conflict, Order = repeatedOrder };
                }

                return new GamePlayerOrderPaymentOutcome
                {
                    Result = repeated.Result == ChannelTransactionResult.Confirmed ? ChannelTransactionResult.Duplicate : repeated.Result,
                    Order = repeatedOrder
                };
            }

            ClientRequestTrace.Current?.Step("查找支付原单");
            var order = await FindOrderAsync(applicationId, environment, fact);
            if (order == null)
            {
                ClientRequestTrace.Current?.Step("提交支付事务");
                await _database.Ado.CommitTranAsync();
                return new GamePlayerOrderPaymentOutcome { Result = ChannelTransactionResult.Unbound };
            }

            // 认领前的公共核对：渠道、归属、币种、金额、商品与付款人摘要，任何一项不符都在这里拒绝，不写任何行。
            var rejection = RejectionOf(order, environment, fact);
            if (rejection != null)
            {
                if (rejection == GamePlayerOrderPaymentRejectionReasons.CurrencyMissing)
                    // 订单币种为空：不认领、不写流水，只留一条待人工账本行转核查，原因码 currency-missing。
                {
                    await _intents.InsertPurchaseReviewAsync(order, FulfillmentReasons.CurrencyMissing, fact.RawPayloadJson, now);
                }

                ClientRequestTrace.Current?.Step("提交支付事务");
                await _database.Ado.CommitTranAsync();
                return Reject(rejection, order, fact);
            }

            var paidBefore = order.Status.IsPaid();
            if (paidBefore)
            {
                // 已付订单只接受同一交易的重复通知；另一笔交易命中同一单属于串单，隔离待查。
                if (string.Equals(order.ProviderTransactionId, fact.ProviderTransactionId, StringComparison.Ordinal))
                {
                    ClientRequestTrace.Current?.Step("登记渠道流水");
                    await RecordTransactionAsync(applicationId, environment, fact, ChannelTransactionResult.Duplicate, order.Id);
                    ClientRequestTrace.Current?.Step("提交支付事务");
                    await _database.Ado.CommitTranAsync();
                    return new GamePlayerOrderPaymentOutcome { Result = ChannelTransactionResult.Duplicate, Order = order };
                }

                ClientRequestTrace.Current?.Step("登记渠道流水");
                await RecordTransactionAsync(applicationId, environment, fact, ChannelTransactionResult.Conflict, order.Id);
                ClientRequestTrace.Current?.Step("提交支付事务");
                await _database.Ado.CommitTranAsync();
                return new GamePlayerOrderPaymentOutcome { Result = ChannelTransactionResult.Conflict, Order = order };
            }

            if (fact.PaidAt <= 0 && order.ObservedChannelTransactionId == fact.ProviderTransactionId && order.ObservedChannelPaidAt > 0)
            {
                fact = fact with { PaidAt = order.ObservedChannelPaidAt.Value };
            }

            var claim = _database.Updateable<GamePlayerOrderEntity>();
            if (fact.ReceiptAccount != null)
            {
                claim = claim.Where(row => row.IsDirectPurchase == false && row.AccountId == fact.ReceiptAccount && row.Status == GamePlayerOrderStatusEnum.Unpaid);
            }

            if (fact.RequiredConfigVersion != null)
            {
                claim = claim.Where(row => row.PaymentConfigVersionId == fact.RequiredConfigVersion && row.Status == GamePlayerOrderStatusEnum.Unpaid);
            }

            ClientRequestTrace.Current?.Step("认领订单支付", $"OrderId={order.OrderId}");
            var affected = await claim
                .SetColumns(row => new GamePlayerOrderEntity
                {
                    Status = GamePlayerOrderStatusEnum.NotShipped,
                    ProviderTransactionId = fact.ProviderTransactionId,
                    PaidAt = fact.PaidAt > 0 ? fact.PaidAt : null,
                    PaymentObservedAt = now,
                    UpdateTime = now,
                    ReceiptJson = fact.ReceiptJson ?? row.ReceiptJson,
                    AppleTransactionId = fact.AppleTransactionId ?? row.AppleTransactionId,
                    AppleOriginalTransactionId = fact.AppleOriginalTransactionId ?? row.AppleOriginalTransactionId,
                    AppleReceiptEnvironment = fact.AppleReceiptEnvironment ?? row.AppleReceiptEnvironment,
                    AppleVerifiedTime = fact.AppleTransactionId == null ? row.AppleVerifiedTime : now
                })
                .Where(row => row.Id == order.Id && row.Status == order.Status && row.ApplicationId == applicationId && row.Environment == environment
                              && row.PayChannel == fact.Channel && row.Amount == order.Amount && row.Currency == fact.Currency && row.IsDeleted == false
                              && row.SourcePackageId == order.SourcePackageId && row.EffectivePackageId == order.EffectivePackageId)
                .ExecuteCommandAsync();
            if (affected != 1)
            {
                // 并发认领失败：另一路已推进订单。同一交易是输掉了认领竞争（重复通知，Contended），否则是串单。
                var current = await _database.Queryable<GamePlayerOrderEntity>().Where(row => row.Id == order.Id && row.ApplicationId == applicationId).FirstAsync();
                var sameTransaction = current != null && current.Status.IsPaid() && Matches(current, environment, fact)
                                      && string.Equals(current.ProviderTransactionId, fact.ProviderTransactionId, StringComparison.Ordinal);
                ClientRequestTrace.Current?.Step("提交支付事务");
                await _database.Ado.CommitTranAsync();
                return new GamePlayerOrderPaymentOutcome
                {
                    Result = sameTransaction ? ChannelTransactionResult.Duplicate : ChannelTransactionResult.Conflict,
                    Order = current,
                    Contended = sameTransaction
                };
            }

            // 支付事实、订单认领与待发意图同一事务提交：确认成功即保证有且只有一条账本行等待投递。
            order.Status = GamePlayerOrderStatusEnum.NotShipped;
            order.ProviderTransactionId = fact.ProviderTransactionId;
            order.PaidAt = fact.PaidAt > 0 ? fact.PaidAt : null;
            ClientRequestTrace.Current?.Step("登记发货意图");
            await _intents.InsertPurchaseIntentAsync(order, 0, now);
            ClientRequestTrace.Current?.Step("登记渠道流水");
            await RecordTransactionAsync(applicationId, environment, fact, ChannelTransactionResult.Confirmed, order.Id);
            ClientRequestTrace.Current?.Step("提交支付事务");
            await _database.Ado.CommitTranAsync();
            ClientRequestTrace.Current?.Step("重读已支付订单");
            var confirmed = await _database.Queryable<GamePlayerOrderEntity>().Where(row => row.Id == order.Id).FirstAsync() ?? order;
            return new GamePlayerOrderPaymentOutcome
            {
                Result = ChannelTransactionResult.Confirmed,
                Order = confirmed,
                NewlyPaid = true
            };
        }
        catch (Exception exception)
        {
            ClientRequestTrace.Current?.Failure(exception);
            if (_database.Ado.Transaction != null)
            {
                ClientRequestTrace.Current?.Step("回滚支付事务");
                await _database.Ado.RollbackTranAsync();
            }

            throw;
        }
    }

    /// <summary>拒绝：零写入（币种为空的核查行已在事务内提交），原因进日志并由结果对象带回调用方映射为应答错误码。</summary>
    private static GamePlayerOrderPaymentOutcome Reject(string reason, GamePlayerOrderEntity? order, GamePlayerOrderPaymentFact fact)
    {
        LogHelper.Warning($"支付确认拒绝：order={(order != null ? order.Id.ToString(CultureInfo.InvariantCulture) : "-")}, channel={fact.Channel}, transaction={fact.ProviderTransactionId}, reason={reason}");
        return new GamePlayerOrderPaymentOutcome { Result = ChannelTransactionResult.Rejected, Order = order, Reason = reason };
    }

    /// <summary>认领前的公共核对；返回稳定拒绝码，null 表示可以认领。</summary>
    private static string? RejectionOf(GamePlayerOrderEntity order, string environment, GamePlayerOrderPaymentFact fact)
    {
        if ((fact.ReceiptAccount != null && (order.IsDirectPurchase || order.AccountId != fact.ReceiptAccount)) ||
            (fact.RequiredConfigVersion != null && order.PaymentConfigVersionId != fact.RequiredConfigVersion))
        {
            return GamePlayerOrderPaymentRejectionReasons.PackageMismatch;
        }

        if (order.IsDeleted == true || order.Environment != environment || !string.Equals(order.PayChannel, fact.Channel, StringComparison.Ordinal))
        {
            return GamePlayerOrderPaymentRejectionReasons.ChannelMismatch;
        }

        if ((fact.SourcePackageId is { } packageId && order.SourcePackageId != packageId) ||
            (fact.EffectivePackageId is { } effective && order.EffectivePackageId != effective))
        {
            return GamePlayerOrderPaymentRejectionReasons.PackageMismatch;
        }

        if (!string.Equals(order.OrderId, fact.OutTradeNo, StringComparison.Ordinal))
        {
            return GamePlayerOrderPaymentRejectionReasons.ChannelMismatch;
        }

        if (!string.Equals(order.MerchantScope ?? string.Empty, fact.MerchantScope ?? string.Empty, StringComparison.Ordinal))
        {
            return GamePlayerOrderPaymentRejectionReasons.PackageMismatch;
        }

        if (string.IsNullOrWhiteSpace(order.Currency))
        {
            return GamePlayerOrderPaymentRejectionReasons.CurrencyMissing;
        }

        if (!string.Equals(order.Currency, fact.Currency, StringComparison.Ordinal))
        {
            return GamePlayerOrderPaymentRejectionReasons.CurrencyMismatch;
        }

        if (order.Amount != fact.AmountMinor)
        {
            return GamePlayerOrderPaymentRejectionReasons.AmountMismatch;
        }

        if (fact.ProductId != null && order.ProductId != fact.ProductId)
        {
            return GamePlayerOrderPaymentRejectionReasons.ProductMismatch;
        }

        if (fact.PayerDigest != null && order.ChannelPayerDigest != fact.PayerDigest)
        {
            return GamePlayerOrderPaymentRejectionReasons.PayerMismatch;
        }

        return null;
    }

    /// <summary>已登记流水对应的订单是否仍与本次事实一致（重复通知与历史隔离行复核）。</summary>
    private static bool Matches(GamePlayerOrderEntity order, string environment, GamePlayerOrderPaymentFact fact)
    {
        return RejectionOf(order, environment, fact) == null && string.Equals(order.Environment, environment, StringComparison.Ordinal);
    }

    private async Task RecordTransactionAsync(long applicationId, string environment, GamePlayerOrderPaymentFact fact, string result, long orderId)
    {
        // 待绑定流水得出结论后以结论行替换，保持同一渠道交易只有一行。
        await _database.Deleteable<GamePlayerOrderChannelTransactionEntity>()
            .Where(row => row.ApplicationId == applicationId && row.Environment == environment && row.Channel == fact.Channel && row.MerchantScope == fact.MerchantScope && row.ProviderTransactionId == fact.ProviderTransactionId
                          && row.Result == ChannelTransactionResult.Unbound)
            .ExecuteCommandAsync();
        await _database.Insertable(new GamePlayerOrderChannelTransactionEntity
        {
            ApplicationId = applicationId,
            Environment = environment,
            Channel = fact.Channel,
            MerchantScope = fact.MerchantScope,
            ProviderTransactionId = fact.ProviderTransactionId,
            OutTradeNo = fact.OutTradeNo!,
            AmountMinor = fact.AmountMinor,
            Currency = fact.Currency,
            PaidAt = fact.PaidAt,
            Result = result,
            OrderId = orderId,
            RawPayloadJson = fact.RawPayloadJson
        }).ExecuteCommandAsync();
    }

    /// <summary>
    /// 支付事实对应的订单：公共核心同时服务直连、旧渠道与网页商城订单。优先按渠道交易号定位已绑定的订单（限定渠道与商户域），
    /// 否则按公开单号定位；两者都限定应用与环境。渠道、归属、币种与金额由 <see cref="RejectionOf"/> 判定。
    /// </summary>
    private async Task<GamePlayerOrderEntity?> FindOrderAsync(long applicationId, string environment, GamePlayerOrderPaymentFact fact)
    {
        var byTransaction = await _database.Queryable<GamePlayerOrderEntity>()
            .Where(row => row.ApplicationId == applicationId && row.Environment == environment && row.PayChannel == fact.Channel && row.MerchantScope == fact.MerchantScope && row.ProviderTransactionId == fact.ProviderTransactionId)
            .FirstAsync();
        if (byTransaction != null)
        {
            return byTransaction;
        }

        return await _database.Queryable<GamePlayerOrderEntity>()
            .WhereIF(!string.IsNullOrEmpty(fact.MerchantScope), row => row.MerchantScope == fact.MerchantScope)
            .Where(row => row.ApplicationId == applicationId && row.OrderId == fact.OutTradeNo)
            .FirstAsync();
    }
}