using GameFrameX.Entity.Business.Game;
using SqlSugar;

namespace GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;

/// <summary>
/// 支付事实的两个写入口。直连订单的流水只由支付确认事务写入；旧渠道认领路径不写流水，
/// 投递前按订单行补记一行已确认流水，使投递前置门在全系统只有一条规则。
/// </summary>
public static class ChannelTransactionRecorder
{
    /// <summary>订单的渠道交易号：优先订单行交易号，Apple 旧渠道订单退回 Apple 交易号。</summary>
    public static string? TransactionIdOf(GameOrderEntity order)
    {
        if (!string.IsNullOrWhiteSpace(order.ProviderTransactionId))
        {
            return order.ProviderTransactionId;
        }

        return string.IsNullOrWhiteSpace(order.AppleTransactionId) ? null : order.AppleTransactionId;
    }

    /// <summary>
    /// 投递前置门的唯一判据：存在与订单应用、环境、渠道、商户域、交易号、金额、币种全等的已确认流水。
    /// </summary>
    public static async Task<bool> HasConfirmedAsync(ISqlSugarClient database, GameOrderEntity order)
    {
        var transactionId = TransactionIdOf(order);
        if (string.IsNullOrEmpty(transactionId))
        {
            return false;
        }

        var currency = order.Currency ?? string.Empty;
        return await database.Queryable<GameOrderChannelTransactionEntity>().AnyAsync(row =>
            row.ApplicationId == order.ApplicationId && row.Environment == order.Environment && row.Channel == order.PayChannel
            && row.MerchantScope == order.MerchantScope && row.ProviderTransactionId == transactionId && row.OrderId == order.Id
            && row.AmountMinor == order.Amount && row.Currency == currency && row.Result == ChannelTransactionResult.Confirmed);
    }

    /// <summary>
    /// 为旧渠道已认领订单补记已确认流水；已有流水时只把它收口为已确认并绑定本单。直连订单不在此时补记，
    /// 以免掩盖支付确认事务缺失的流水。
    /// </summary>
    public static async Task EnsureConfirmedForLegacyAsync(ISqlSugarClient database, GameOrderEntity order, long paidAt)
    {
        if (order.IsDirectPurchase)
        {
            return;
        }

        var transactionId = TransactionIdOf(order);
        if (string.IsNullOrEmpty(transactionId))
        {
            return;
        }

        var currency = order.Currency ?? string.Empty;
        var existing = await database.Queryable<GameOrderChannelTransactionEntity>()
            .FirstAsync(row => row.ApplicationId == order.ApplicationId && row.Environment == order.Environment && row.Channel == order.PayChannel
                                && row.MerchantScope == order.MerchantScope && row.ProviderTransactionId == transactionId);
        if (existing != null)
        {
            if (existing.Result != ChannelTransactionResult.Confirmed || existing.OrderId != order.Id)
            {
                await database.Updateable<GameOrderChannelTransactionEntity>()
                    .SetColumns(row => new GameOrderChannelTransactionEntity { Result = ChannelTransactionResult.Confirmed, OrderId = order.Id })
                    .Where(row => row.Id == existing.Id).ExecuteCommandAsync();
            }

            return;
        }

        await database.Insertable(new GameOrderChannelTransactionEntity
        {
            ApplicationId = order.ApplicationId,
            Environment = order.Environment,
            Channel = order.PayChannel,
            MerchantScope = order.MerchantScope,
            ProviderTransactionId = transactionId,
            OutTradeNo = order.OrderId,
            AmountMinor = order.Amount,
            Currency = currency,
            PaidAt = paidAt > 0 ? paidAt : order.PaidAt ?? 0,
            Result = ChannelTransactionResult.Confirmed,
            OrderId = order.Id,
        }).ExecuteCommandAsync();
    }
}
