using GameFrameX.Entity.Business.Game;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

/// <summary>
/// 旧下单入口的收口：已配置直连订单契约的应用不再允许经旧入口建单、验真发货或上报流水，避免同一应用出现两条支付链。
/// </summary>
/// <remarks>
/// Closure of legacy order entries: an application enrolled in the direct order contract may no longer create orders, verify receipts for
/// shipping or report transactions through the legacy entries, so one application never runs two payment chains.
/// </remarks>
public static class PurchaseOrderLegacyGuard
{
    /// <summary>
    /// 判断应用是否已配置直连订单策略。暂停建单仍保留策略，防止旧入口重新收款。
    /// </summary>
    /// <remarks>
    /// Returns whether the application owns a direct-order policy, including when new orders are paused.
    /// </remarks>
    /// <param name="database">主库连接 / Main database connection</param>
    /// <param name="applicationId">应用主键 / Application primary key</param>
    /// <returns>已配置返回 <c>true</c>；否则返回 <c>false</c> / <c>true</c> when enrolled; otherwise <c>false</c></returns>
    public static async Task<bool> BlocksLegacyAsync(ISqlSugarClient database, long applicationId)
    {
        var table = database.EntityMaintenance.GetTableName<GamePurchaseOrderPolicyEntity>();
        if (!database.DbMaintenance.IsAnyTable(table, false))
        {
            return true;
        }
        return await database.Queryable<GamePurchaseOrderPolicyEntity>()
            .AnyAsync(policy => policy.ApplicationId == applicationId);
    }
}
