using GameFrameX.Application.CommerceCenter.GameOrder.Dto;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;

/// <summary>
/// 账本行的唯一写入口（投递器推进状态除外）。支付确认、回调认领、人工发货与退款登记都先在这里占位，
/// 再交给投递器；同一订单同一类型的意图按唯一索引保证只有一行。
/// </summary>
public sealed class FulfillmentIntentService
{
    private readonly ISqlSugarClient _db;
    private readonly TimeProvider _clock;

    public FulfillmentIntentService(ISqlSugarClient db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    /// <summary>
    /// 为已付订单确保一条采购发放意图。已有采购行（任何状态）时返回既有行，绝不另起意图；
    /// 并发插入由唯一索引仲裁，输家重读既有行。
    /// </summary>
    public async Task<GameOrderFulfillmentEntity> EnsurePurchaseIntentAsync(GameOrderEntity order, long operatorId = 0)
    {
        RequirePurchasable(order);
        var existing = await FindPurchaseAsync(order.ApplicationId, order.Id);
        if (existing != null)
        {
            return existing;
        }

        var created = await BuildAsync(order, FulfillmentTypeEnum.Purchase, FulfillmentKeys.Purchase(order.ApplicationId, order.OrderId), operatorId, Now());
        try
        {
            await _db.Insertable(created).ExecuteCommandAsync();
            return created;
        }
        catch (Exception exception) when (IsUniqueViolation(exception))
        {
            return await FindPurchaseAsync(order.ApplicationId, order.Id) ?? throw new InvalidOperationException("采购意图并发插入冲突", exception);
        }
    }

    /// <summary>
    /// 在调用方的事务内插入采购意图（支付确认事务）。键必须全新，冲突直接上抛由调用方回滚整笔确认。
    /// </summary>
    public async Task<GameOrderFulfillmentEntity> InsertPurchaseIntentAsync(GameOrderEntity order, long operatorId, long now)
    {
        RequirePurchasable(order);
        if (await FindPurchaseAsync(order.ApplicationId, order.Id) != null)
        {
            throw new InvalidOperationException("订单已有采购发放意图");
        }

        var created = await BuildAsync(order, FulfillmentTypeEnum.Purchase, FulfillmentKeys.Purchase(order.ApplicationId, order.OrderId), operatorId, now);
        await _db.Insertable(created).ExecuteCommandAsync();
        return created;
    }

    /// <summary>
    /// 支付确认被核查拦截（例如订单币种为空）时在调用方的事务内留一条待人工采购行，记录明确原因与渠道原文：
    /// 订单未被认领，行由订单侧处理后经原渠道重发回调或作废。已有同原因的待人工行时不重复插入；已有其他账本行时拒绝再登记。
    /// </summary>
    public async Task<GameOrderFulfillmentEntity> InsertPurchaseReviewAsync(GameOrderEntity order, string reason, string? receiverReceipt, long now)
    {
        RequirePublicOrderId(order);
        var existing = await FindPurchaseAsync(order.ApplicationId, order.Id);
        if (existing != null)
        {
            if (existing.Status == FulfillmentStatusEnum.Review && existing.FailureReason == reason)
            {
                return existing;
            }

            throw new InvalidOperationException("订单已有采购发放账本行，不能再登记核查行");
        }

        var created = await BuildAsync(order, FulfillmentTypeEnum.Purchase, FulfillmentKeys.Purchase(order.ApplicationId, order.OrderId), 0, now);
        created.Status = FulfillmentStatusEnum.Review;
        created.FailureReason = reason;
        created.ReceiverReceipt = receiverReceipt;
        created.NextRetryAt = null;
        await _db.Insertable(created).ExecuteCommandAsync();
        return created;
    }

    /// <summary>确保一条退款意图；重复登记返回既有行并保留首次登记的原因。</summary>
    public async Task<GameOrderFulfillmentEntity> EnsureRefundIntentAsync(GameOrderEntity order, string reason, long operatorId)
    {
        RequirePublicOrderId(order);
        var existing = await FindRefundAsync(order.ApplicationId, order.Id);
        if (existing != null)
        {
            return existing;
        }

        var created = await BuildAsync(order, FulfillmentTypeEnum.Refund, FulfillmentKeys.Refund(order.ApplicationId, order.OrderId), operatorId, Now());
        // 商品编号不可转换时保留稳定原因码 invalid-product-id（待人工），退款说明不覆盖它。
        if (created.FailureReason != FulfillmentReasons.InvalidProductId)
        {
            created.FailureReason = reason;
        }
        try
        {
            await _db.Insertable(created).ExecuteCommandAsync();
            return created;
        }
        catch (Exception exception) when (IsUniqueViolation(exception))
        {
            return await FindRefundAsync(order.ApplicationId, order.Id) ?? throw new InvalidOperationException("退款意图并发插入冲突", exception);
        }
    }

    /// <summary>
    /// 人工补偿的前置条件：订单已付款且不在退款流程中；采购意图在途（待投递、投递中、待核对）时禁止另起人工发放；
    /// 重试耗尽转人工的采购意图必须用补发复位原意图，避免同一订单两条发放路径并存。
    /// </summary>
    public async Task RequireCompensableAsync(GameOrderEntity order)
    {
        if (!order.Status.IsPaid() || order.Status is OrderStatusEnum.InitiateRefund or OrderStatusEnum.RefundAgreement or OrderStatusEnum.Refunded)
        {
            throw new FulfillmentException("order-not-compensable", "当前订单不允许补偿发放");
        }

        var activeCompensation = await _db.Queryable<GameOrderFulfillmentEntity>().AnyAsync(row =>
            row.ApplicationId == order.ApplicationId && row.OrderId == order.Id && row.Type == FulfillmentTypeEnum.Compensate
            && (row.Status == FulfillmentStatusEnum.Pending || row.Status == FulfillmentStatusEnum.InFlight
                || row.Status == FulfillmentStatusEnum.AwaitingReceipt));
        if (activeCompensation)
        {
            throw new FulfillmentException("compensation-in-progress", "已有补偿发放尚待核对或入账");
        }

        if (await FindRefundAsync(order.ApplicationId, order.Id) != null)
        {
            throw new FulfillmentException("refund-present", "已有退款意图的订单不能补偿发放");
        }

        var purchase = await FindPurchaseAsync(order.ApplicationId, order.Id);
        if (purchase != null)
        {
            if (purchase.Status is FulfillmentStatusEnum.Pending or FulfillmentStatusEnum.InFlight or FulfillmentStatusEnum.AwaitingReceipt)
            {
                throw new FulfillmentException("purchase-in-progress", "采购发放尚待核对或入账");
            }

            if (purchase.Status == FulfillmentStatusEnum.Review)
            {
                throw new FulfillmentException("purchase-review", "采购发放待人工处理，请先补发或处理原意图");
            }
        }
    }

    /// <summary>人工补偿：每次都是独立意图，新键新行，不跨次去重。</summary>
    public async Task<GameOrderFulfillmentEntity> CreateCompensateIntentAsync(GameOrderEntity order, long operatorId)
    {
        if (operatorId <= 0)
        {
            throw new FulfillmentException("operator-required", "人工补偿必须指定操作人");
        }

        await RequireCompensableAsync(order);
        var created = await BuildAsync(order, FulfillmentTypeEnum.Compensate, FulfillmentKeys.Compensate(order.ApplicationId, order.OrderId, operatorId), operatorId, Now());
        await _db.Insertable(created).ExecuteCommandAsync();
        return created;
    }

    /// <summary>订单最近一条采购发放行；没有返回 null。</summary>
    public async Task<GameOrderFulfillmentEntity?> FindPurchaseAsync(long applicationId, long orderId)
    {
        return await _db.Queryable<GameOrderFulfillmentEntity>()
            .Where(row => row.ApplicationId == applicationId && row.OrderId == orderId && row.Type == FulfillmentTypeEnum.Purchase)
            .OrderBy(row => row.Id, OrderByType.Desc)
            .FirstAsync();
    }

    /// <summary>订单最近一条退款行；没有返回 null。</summary>
    public async Task<GameOrderFulfillmentEntity?> FindRefundAsync(long applicationId, long orderId)
    {
        return await _db.Queryable<GameOrderFulfillmentEntity>()
            .Where(row => row.ApplicationId == applicationId && row.OrderId == orderId && row.Type == FulfillmentTypeEnum.Refund)
            .OrderBy(row => row.Id, OrderByType.Desc)
            .FirstAsync();
    }

    /// <summary>订单尚未落定的账本行：发放意图、投递中或待核对。</summary>
    public async Task<List<GameOrderFulfillmentEntity>> ListActiveAsync(long applicationId, long orderId)
    {
        return await _db.Queryable<GameOrderFulfillmentEntity>()
            .Where(row => row.ApplicationId == applicationId && row.OrderId == orderId
                          && (row.Status == FulfillmentStatusEnum.Pending || row.Status == FulfillmentStatusEnum.InFlight
                              || row.Status == FulfillmentStatusEnum.AwaitingReceipt))
            .ToListAsync();
    }

    /// <summary>
    /// 冻结订单的未落定账本行：发放意图转人工（不再投递），投递中或待核对的行改为立即核对，
    /// 因为远端可能已经发放，只能先确认结果再决定作废还是入账。
    /// </summary>
    public async Task<int> FreezeForRefundAsync(long applicationId, long orderId, long now)
    {
        var frozen = await _db.Updateable<GameOrderFulfillmentEntity>()
            .SetColumns(row => new GameOrderFulfillmentEntity
            {
                Status = FulfillmentStatusEnum.Review,
                FailureReason = "refund-freeze",
                NextRetryAt = null,
                LeaseOwner = null,
                LeaseUntil = 0,
            })
            .Where(row => row.ApplicationId == applicationId && row.OrderId == orderId && row.Type == FulfillmentTypeEnum.Purchase
                          && row.Status == FulfillmentStatusEnum.Pending)
            .ExecuteCommandAsync();
        var verifying = await _db.Updateable<GameOrderFulfillmentEntity>()
            .SetColumns(row => new GameOrderFulfillmentEntity { NextRetryAt = now, LeaseOwner = null, LeaseUntil = 0 })
            .Where(row => row.ApplicationId == applicationId && row.OrderId == orderId && row.Type == FulfillmentTypeEnum.Purchase
                          && (row.Status == FulfillmentStatusEnum.InFlight || row.Status == FulfillmentStatusEnum.AwaitingReceipt))
            .ExecuteCommandAsync();
        return frozen + verifying;
    }

    private long Now() => _clock.GetUtcNow().ToUnixTimeSeconds();

    private static void RequirePurchasable(GameOrderEntity order)
    {
        RequirePublicOrderId(order);
    }

    private static void RequirePublicOrderId(GameOrderEntity order)
    {
        if (string.IsNullOrWhiteSpace(order.OrderId))
        {
            throw new FulfillmentException("public-order-id-missing", "订单缺少公开单号");
        }
    }

    /// <summary>
    /// 道具快照在占位时尽量落库；订单内容不是奖励快照时先存空明细并照常建行，
    /// 由投递器在投递前把该行转为人工，避免已付款订单因内容非法而没有任何账本行。
    /// </summary>
    private static string SnapshotItems(GameOrderEntity order)
    {
        try
        {
            return FulfillmentItems.ToJson(FulfillmentItems.Read(order));
        }
        catch (FulfillmentException)
        {
            return FulfillmentItems.ToJson(new List<PropertyItemResponse>());
        }
    }

    /// <summary>
    /// 账本行骨架加按履约类型的提前校验：会走数字游戏服协议的意图（订单区服配置了游戏服，见 <see cref="FulfillmentItems.HasGameServerAsync"/>）
    /// 必须能无损转换出正 long 商品编号（<see cref="FulfillmentProductId.TryToWireProductId"/>），否则直接落为待人工（invalid-product-id），
    /// 投递器据此不发出任何请求；不走该协议的订单（无服业务、其他渠道的通用 string 商品号）不校验、不拒绝建行。
    /// </summary>
    private async Task<GameOrderFulfillmentEntity> BuildAsync(GameOrderEntity order, FulfillmentTypeEnum type, string key, long operatorId, long now)
    {
        var ledger = Build(order, type, key, operatorId, now);
        if (await FulfillmentItems.HasGameServerAsync(_db, order) && !FulfillmentProductId.TryToWireProductId(order.ProductId, out _))
        {
            ledger.Status = FulfillmentStatusEnum.Review;
            ledger.FailureReason = FulfillmentReasons.InvalidProductId;
            ledger.NextRetryAt = null;
        }

        return ledger;
    }

    private static GameOrderFulfillmentEntity Build(GameOrderEntity order, FulfillmentTypeEnum type, string key, long operatorId, long now)
    {
        var operatorName = operatorId > 0 ? "admin" : "system";
        return new GameOrderFulfillmentEntity
        {
            ApplicationId = order.ApplicationId,
            OrderId = order.Id,
            PayChannel = order.PayChannel ?? string.Empty,
            ProviderTransactionId = ChannelTransactionRecorder.TransactionIdOf(order) ?? string.Empty,
            ProductId = order.ProductId ?? string.Empty,
            PlayerId = order.PlayerId,
            AreaId = order.AreaId,
            AccountId = order.AccountId ?? string.Empty,
            Amount = order.Amount,
            ItemsJson = SnapshotItems(order),
            Type = type,
            Status = FulfillmentStatusEnum.Pending,
            IdempotencyKey = key,
#pragma warning disable CS8601 // 实体 FailureReason 字段在 DB schema 实际允许 null（= null! 仅满足 CS8618），运行时接受 null
            FailureReason = null,
#pragma warning restore CS8601
            NextRetryAt = now,
            AttemptCount = 0,
            FirstAttemptAt = 0,
            LeaseUntil = 0,
            OperatorId = operatorId,
            CreatedId = operatorId,
            CreatedTime = now,
            CreatedName = operatorName,
            UpdateCount = 0,
            UpdateTime = now,
            UpdatedId = operatorId,
            UpdatedName = operatorName,
            IsDeleted = false,
            IsEnabled = true,
        };
    }

    /// <summary>PostgreSQL 唯一冲突 SQLSTATE 为 23505，SQLite 为 UNIQUE 约束冲突。</summary>
    public static bool IsUniqueViolation(Exception exception)
    {
        var root = exception.GetBaseException();
        return root is Npgsql.PostgresException { SqlState: "23505" }
               || root is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 19 };
    }
}
