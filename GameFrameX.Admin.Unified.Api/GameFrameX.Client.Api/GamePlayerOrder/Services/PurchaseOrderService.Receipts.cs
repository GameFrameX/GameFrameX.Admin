using System.Globalization;
using GameFrameX.Client.Api.GamePlayerOrder.Dto;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Client.Api.Services;
using GameFrameX.Client.Api.Services.PayVerification;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePlayerOrder.Services;

public sealed partial class PurchaseOrderService
{
    internal async Task<GameOrderEntity?> FindReceiptOrderAsync(long applicationId, long packageId, long userId, string orderId, bool report = false)
    {
        if (string.IsNullOrWhiteSpace(orderId) ||
            await _database.Queryable<GamePurchaseOrderPolicyEntity>().AnyAsync(policy => policy.ApplicationId == applicationId))
        {
            return null;
        }
        var account = userId.ToString(CultureInfo.InvariantCulture);
        var orders = await _database.Queryable<GameOrderEntity>()
            .Where(row => !row.IsDirectPurchase && row.ApplicationId == applicationId && row.SourcePackageId == packageId &&
                row.AccountId == account && row.IsDeleted == false)
            .Where(row => row.OrderId == orderId || (report && row.ReportKey == orderId))
            .Take(2).ToListAsync();
        return orders.Count == 1 && await CommerceOwnership.OrderFactsMatchAsync(_database, orders[0]) ? orders[0] : null;
    }

    internal async Task<bool> RecordReportAsync(long applicationId, OrderPaymentReportRequest request)
    {
        var order = await FindReceiptOrderAsync(applicationId, request.PackageId, request.UserId, request.OrderId, true);
        var channel = request.PayChannel.ToString(CultureInfo.InvariantCulture);
        if (order == null || request.PayChannel <= 0 || order.PayChannel != channel ||
            (!string.IsNullOrEmpty(request.ProductId) && order.ProductId != request.ProductId))
        {
            return false;
        }
        return await _database.Updateable<GameOrderEntity>()
            .SetColumns(row => new GameOrderEntity { RealMoney = request.RealMoney, Currency = request.Currency,
                Level = request.Level, StrScene = request.StrScene, ReportKey = request.OrderId })
            .Where(row => row.Id == order.Id && !row.IsDirectPurchase && row.IsDeleted == false && row.ApplicationId == applicationId &&
                row.SourcePackageId == request.PackageId && row.AccountId == order.AccountId && row.PayChannel == channel &&
                (row.ReportKey == request.OrderId || (row.ReportKey == null && row.OrderId == request.OrderId)))
            .ExecuteCommandAsync() == 1;
    }

    internal async Task<bool> RecordReceiptAsync(GameOrderEntity order, GamePayVerifyResponse verification)
    {
        var transaction = verification.ProviderTransactionId;
        if (verification.State != GamePayVerifyState.Succeeded || string.IsNullOrWhiteSpace(transaction))
        {
            return false;
        }

        // 先以状态条件更新原子认领订单，再复核串单；同一渠道交易被另一订单并发认领时由 ux_game_order_provider_transaction 唯一索引仲裁。
        await _database.Ado.BeginTranAsync();
        try
        {
            var changed = await _database.Updateable<GameOrderEntity>()
                .SetColumns(row => new GameOrderEntity { Status = OrderStatusEnum.NotShipped, ProviderTransactionId = transaction, ReceiptJson = verification.ReceiptJson })
                .Where(row => row.Id == order.Id && !row.IsDirectPurchase && row.IsDeleted == false && row.Status == OrderStatusEnum.Unpaid &&
                    row.ApplicationId == order.ApplicationId && row.SourcePackageId == order.SourcePackageId &&
                    row.AccountId == order.AccountId && row.OrderId == order.OrderId)
                .ExecuteCommandAsync() == 1;
            // 任何其他订单已登记同一渠道交易即视为串单，回滚本次认领。
            if (changed && await _database.Queryable<GameOrderEntity>().AnyAsync(row => row.ProviderTransactionId == transaction && row.Id != order.Id))
            {
                await _database.Ado.RollbackTranAsync();
                return false;
            }

            await _database.Ado.CommitTranAsync();
            return changed;
        }
        catch (Exception exception) when (IsUniqueViolation(exception))
        {
            await _database.Ado.RollbackTranAsync();
            return false;
        }
        catch
        {
            await _database.Ado.RollbackTranAsync();
            throw;
        }
    }
}
