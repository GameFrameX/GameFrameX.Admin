using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using Npgsql;
using SqlSugar;

namespace GameFrameX.Application.CommerceCenter.GameOrder;

/// <summary>采购、核对和退款共享订单锁。先持久化出站意图，取得远端凭证后另外提交本地结算事务。</summary>
public partial class GameOrderShipService
{
    /// <summary>独立 PostgreSQL 会话串行同单工作流，覆盖远端往返与短事务之间的间隙。进程中止关闭连接即释放锁，账本意图保留。</summary>
    private async Task<NpgsqlConnection?> AcquireDatabaseLeaseAsync(long orderId)
    {
        if (_db.CurrentConnectionConfig.DbType != DbType.PostgreSQL) return null;
        var config = new NpgsqlConnectionStringBuilder(_db.CurrentConnectionConfig.ConnectionString) { Pooling = false };
        var session = new NpgsqlConnection(config.ConnectionString);
        try
        {
            await session.OpenAsync();
            await using var command = new NpgsqlCommand("SELECT pg_advisory_lock(hashtextextended('fulfillment:' || CAST(@id AS text), 413))", session);
            command.Parameters.AddWithValue("id", orderId);
            await command.ExecuteNonQueryAsync();
            return session;
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }
    }

    /// <summary>在当前数据库事务内依次锁订单、采购账本及退款账本。凭证和状态均从锁定后的真实行读取。</summary>
    private async Task<GameOrderEntity> LockSettlementRowsAsync(long orderId)
    {
        var orders = _db.Queryable<GameOrderEntity>().Where(row => row.Id == orderId);
        if (_db.CurrentConnectionConfig.DbType == DbType.PostgreSQL) orders = orders.TranLock(DbLockType.Wait);
        var order = await orders.FirstAsync() ?? throw BusinessError.Oh(CommonErrorCode.RecordNotFound);
        var ledger = _db.Queryable<GameOrderFulfillmentEntity>().Where(row => row.ApplicationId == order.ApplicationId && row.OrderId == orderId)
            .OrderBy(row => row.Type).OrderBy(row => row.Id);
        if (_db.CurrentConnectionConfig.DbType == DbType.PostgreSQL) ledger = ledger.TranLock(DbLockType.Wait);
        await ledger.Select(row => row.Id).ToListAsync();
        return order;
    }

    private async Task<T> InSettlementAsync<T>(long orderId, Func<GameOrderEntity, Task<T>> write)
    {
        await _db.Ado.BeginTranAsync();
        try
        {
            var result = await write(await LockSettlementRowsAsync(orderId));
            await _db.Ado.CommitTranAsync();
            return result;
        }
        catch
        {
            await _db.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>旧失败原因不能证明未发放；升级前写入、或出现状态矛盾的采购行在运行时也须冻结。</summary>
    private async Task<GameOrderFulfillmentEntity?> ReadPurchaseAsync(GameOrderEntity order)
    {
        var purchase = await _db.Queryable<GameOrderFulfillmentEntity>()
            .Where(row => row.ApplicationId == order.ApplicationId && row.OrderId == order.Id && row.Type == FulfillmentTypeEnum.Purchase)
            .SingleAsync();
        if (purchase == null) return null;
        var unproven = purchase.DispatchProtocol == null &&
            purchase.Status is FulfillmentStatusEnum.Failed or FulfillmentStatusEnum.AwaitingConfirmation or FulfillmentStatusEnum.Pending;
        var inconsistent = purchase.Status == FulfillmentStatusEnum.Success && order.Status == OrderStatusEnum.NotShipped
            || purchase.Status == FulfillmentStatusEnum.Failed && order.Status == OrderStatusEnum.Shipped
            || purchase.Status == FulfillmentStatusEnum.GrantConfirmed && order.Status == OrderStatusEnum.Shipped
                && purchase.DispatchProtocol is null or "keyed";
        if (unproven || inconsistent)
        {
            // 只有无协议的旧 Failed 符合已核实的 902c115e 中断写序；其余矛盾或无来源状态要求逐单本地证据。
            if (purchase.DispatchProtocol == "keyed" || purchase.Status == FulfillmentStatusEnum.GrantConfirmed) purchase.DispatchProtocol = "keyed-review";
            else purchase.DispatchProtocol = purchase.Status == FulfillmentStatusEnum.Failed ? "legacy" : "legacy-review";
            purchase.Status = FulfillmentStatusEnum.AwaitingConfirmation;
            await _db.Updateable(purchase).UpdateColumns(row => new { row.Status, row.DispatchProtocol }).ExecuteCommandAsync();
        }
        return purchase;
    }
}
