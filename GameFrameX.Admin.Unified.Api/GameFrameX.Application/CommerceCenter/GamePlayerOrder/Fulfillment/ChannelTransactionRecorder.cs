using GameFrameX.Entity.Business.Game;
using SqlSugar;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

/// <summary>核对已由支付确认事务写入的渠道流水。</summary>
public static class ChannelTransactionRecorder
{
    /// <summary>使用统一支付确认写入的渠道交易号。</summary>
    public static string? TransactionIdOf(GamePlayerOrderEntity order)
    {
        return order.ProviderTransactionId;
    }

    /// <summary>
    /// 投递前置门的唯一判据：存在与订单应用、环境、渠道、商户域、交易号、金额、币种全等的已确认流水。
    /// </summary>
    public static async Task<bool> HasConfirmedAsync(ISqlSugarClient database, GamePlayerOrderEntity order)
    {
        var transactionId = TransactionIdOf(order);
        if (string.IsNullOrEmpty(transactionId))
        {
            return false;
        }

        var currency = order.Currency ?? string.Empty;
        return await database.Queryable<GamePlayerOrderChannelTransactionEntity>().AnyAsync(row =>
            row.ApplicationId == order.ApplicationId && row.Environment == order.Environment && row.Channel == order.PayChannel
            && row.MerchantScope == order.MerchantScope && row.ProviderTransactionId == transactionId && row.OrderId == order.Id
            && row.AmountMinor == order.Amount && row.Currency == currency && row.Result == ChannelTransactionResult.Confirmed);
    }
}