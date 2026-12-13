using System.Collections.Concurrent;
using GameFrameX.Application.CommerceCenter.GameOrder.Dto;
using GameFrameX.Application.ServerCenter;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Http.Extension;
using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Foundation.Idempotency;
using GameFrameX.Foundation.Json;

namespace GameFrameX.Application.CommerceCenter.GameOrder;

/// <summary>
/// 订单发货服务（Admin API 和 Client API 共享）。
/// <para>采购发货先持久化意图。接收端须按稳定意图键去重并支持按键核对；明确拒绝可重试，
/// 超时或回执不明进入待核对态。只有可靠回执才允许原子提交订单、角色累充与成功账本。</para>
/// </summary>
public class GameOrderShipService
{
    private static readonly ConcurrentDictionary<long, SemaphoreSlim> OrderLocks = new();
    private readonly ISqlSugarClient _db;
    private readonly IHttpClientFactory _httpClientFactory;

    public GameOrderShipService(ISqlSugarClient db, IHttpClientFactory httpClientFactory)
    {
        _db = db;
        _httpClientFactory = httpClientFactory;
    }

    /// <summary>
    /// 执行发货
    /// </summary>
    /// <param name="orderId">订单ID</param>
    /// <param name="isRecharge">是否充值发货</param>
    /// <param name="isSandBox">是否沙盒发货</param>
    public async Task<HttpJsonResultData<BaseOperationAckResponse>> ShipAsync(long orderId, bool isRecharge, bool isSandBox = false)
    {
        var orderLock = OrderLocks.GetOrAdd(orderId, _ => new SemaphoreSlim(1, 1));
        await orderLock.WaitAsync();
        try
        {
            var gameOrderEntity = await GetOrderAsync(orderId);

            // 领域前置守卫：未支付抛错；已到终态（含存量订单无占位行）按既定口径返回成功，不建占位行
            if (gameOrderEntity.Status == OrderStatusEnum.Unpaid)
            {
                throw new Exception("订单未支付");
            }

            var prior = await _db.Queryable<GameOrderFulfillmentEntity>().FirstAsync(row => row.OrderId == orderId
                && row.ApplicationId == gameOrderEntity.ApplicationId && row.Type == FulfillmentTypeEnum.Purchase);
            if (prior?.Status == FulfillmentStatusEnum.AwaitingConfirmation || prior?.Status == FulfillmentStatusEnum.Pending)
                return HttpJsonResultData<BaseOperationAckResponse>.Fail("发货回执待核对");
            if (prior?.Status == FulfillmentStatusEnum.GrantConfirmed)
                return await CommitPurchaseAsync(gameOrderEntity, prior.IdempotencyKey);
            if (gameOrderEntity.Status != OrderStatusEnum.NotShipped)
                return HttpJsonResultData<BaseOperationAckResponse>.Success();

            var idempotencyContext = CreateFulfillmentCoordinator(gameOrderEntity, FulfillmentTypeEnum.Purchase, 0, FulfillmentLedgerIdempotencyStore.OrderShipIdempotencyScope, prior?.IdempotencyKey);
            var decision = await idempotencyContext.Coordinator.BeginAsync(new IdempotencyBeginRequest(FulfillmentLedgerIdempotencyStore.OrderShipIdempotencyScope, idempotencyContext.IdempotencyKey, FulfillmentLedgerIdempotencyStore.RequestDigest));
            if (decision.DecisionKind == IdempotencyDecisionKind.Replay)
            {
                // 同一发货意图已执行（含跨进程并发输家等到首次结果）：回放首次结果，不再发货
                return HttpJsonResultData<BaseOperationAckResponse>.Success();
            }

            if (decision.DecisionKind == IdempotencyDecisionKind.Busy)
            {
                return HttpJsonResultData<BaseOperationAckResponse>.Fail("订单处理中，请稍后重试");
            }

            var key = idempotencyContext.IdempotencyKey;
            SendItemOutcome result;
            var dispatched = false;
            try
            {
                result = await SendItemsAsync(gameOrderEntity, isRecharge, isSandBox, key, () => dispatched = true);
            }
            catch (Exception error) when (!dispatched)
            {
                await WriteFailureReasonAsync(key, error.Message, gameOrderEntity.ApplicationId);
                await idempotencyContext.Coordinator.FailAsync(new IdempotencyFailureRequest(idempotencyContext.Identifier, 0));
                throw;
            }
            catch
            {
                await _db.Updateable<GameOrderFulfillmentEntity>()
                    .SetColumns(row => row.Status == FulfillmentStatusEnum.AwaitingConfirmation)
                    .Where(row => row.ApplicationId == gameOrderEntity.ApplicationId && row.IdempotencyKey == key
                        && row.Status == FulfillmentStatusEnum.Pending).ExecuteCommandAsync();
                throw;
            }
            if (!result.IsSuccess)
            {
                await WriteFailureReasonAsync(key, string.IsNullOrWhiteSpace(result.Message) ? "游戏服明确拒绝发货" : result.Message, gameOrderEntity.ApplicationId);
                await idempotencyContext.Coordinator.FailAsync(new IdempotencyFailureRequest(idempotencyContext.Identifier, 0));
                return HttpJsonResultData<BaseOperationAckResponse>.Fail($"发货失败: {result.Message}");
            }
            await RecordGrantAsync(gameOrderEntity, key);
            return await CommitPurchaseAsync(gameOrderEntity, key);
        }
        finally
        {
            orderLock.Release();
        }
    }

    /// <summary>向订单所属游戏服只读核对同一意图。只有返回匹配订单、意图键且已发放的凭证才允许补记本地三项事实。</summary>
    public async Task<HttpJsonResultData<BaseOperationAckResponse>> ReconcilePurchaseAsync(long orderId)
    {
        var order = await GetOrderAsync(orderId);
        var ledger = await _db.Queryable<GameOrderFulfillmentEntity>().FirstAsync(row => row.ApplicationId == order.ApplicationId
            && row.OrderId == order.Id && row.Type == FulfillmentTypeEnum.Purchase);
        if (ledger == null) return HttpJsonResultData<BaseOperationAckResponse>.Fail("缺少采购发放意图");
        if (ledger.Status == FulfillmentStatusEnum.Success) return HttpJsonResultData<BaseOperationAckResponse>.Success();
        if (ledger.Status != FulfillmentStatusEnum.GrantConfirmed)
        {
            if (ledger.Status is not (FulfillmentStatusEnum.AwaitingConfirmation or FulfillmentStatusEnum.Pending))
                return HttpJsonResultData<BaseOperationAckResponse>.Fail("发货状态不可核对");
            var area = await GetGameAreaAsync(order);
            var endpoint = GameServerEndpointUrlBuilder.Build(area, GameServerEndpointKindEnum.Fulfillment, "query_player_send_item");
            using var client = _httpClientFactory.CreateClient();
            var receipt = await client.PostJsonToStringAsync(endpoint, new { ledger.IdempotencyKey, OrderId = order.Id });
            RequireReceiptCode(receipt);
            var result = receipt.ToHttpJsonResult<PurchaseReceiptResponse>();
            if (!result.IsSuccess || result.Data?.Granted != true || result.Data.OrderId != order.Id || result.Data.IdempotencyKey != ledger.IdempotencyKey)
                return HttpJsonResultData<BaseOperationAckResponse>.Fail("尚无匹配的发货回执");
            await RecordGrantAsync(order, ledger.IdempotencyKey);
        }
        return await CommitPurchaseAsync(order, ledger.IdempotencyKey);
    }

    private Task<int> RecordGrantAsync(Entity.Business.Game.GameOrderEntity order, string key) =>
        _db.Updateable<GameOrderFulfillmentEntity>().SetColumns(row => row.Status == FulfillmentStatusEnum.GrantConfirmed)
            .Where(row => row.ApplicationId == order.ApplicationId && row.OrderId == order.Id && row.IdempotencyKey == key
                && (row.Status == FulfillmentStatusEnum.Pending || row.Status == FulfillmentStatusEnum.AwaitingConfirmation)).ExecuteCommandAsync();

    private async Task<HttpJsonResultData<BaseOperationAckResponse>> CommitPurchaseAsync(Entity.Business.Game.GameOrderEntity order, string key)
    {
        await _db.Ado.BeginTranAsync();
        try
        {
            var lookup = _db.Queryable<GameOrderFulfillmentEntity>().Where(row => row.ApplicationId == order.ApplicationId
                && row.OrderId == order.Id && row.IdempotencyKey == key);
            if (_db.CurrentConnectionConfig.DbType == SqlSugar.DbType.PostgreSQL) lookup = lookup.TranLock(SqlSugar.DbLockType.Wait);
            var ledger = await lookup.FirstAsync();
            if (ledger?.Status == FulfillmentStatusEnum.GrantConfirmed)
            {
                var changed = await _db.Updateable<Entity.Business.Game.GameOrderEntity>().SetColumns(row => row.Status == OrderStatusEnum.Shipped)
                    .Where(row => row.Id == order.Id && row.ApplicationId == order.ApplicationId && row.Status == OrderStatusEnum.NotShipped).ExecuteCommandAsync();
                if (changed != 1) throw new InvalidOperationException("已确认发货的订单状态发生变化，请核对");
                await AddRoleAllRechargeAsync(await GetRoleIdAsync(order), order.Amount);
                var recorded = await _db.Updateable<GameOrderFulfillmentEntity>().SetColumns(row => row.Status == FulfillmentStatusEnum.Success)
                    .Where(row => row.Id == ledger.Id && row.Status == FulfillmentStatusEnum.GrantConfirmed).ExecuteCommandAsync();
                if (recorded != 1) throw new InvalidOperationException("已确认发货的账本发生变化，请核对");
            }
            else if (ledger?.Status != FulfillmentStatusEnum.Success)
                throw new InvalidOperationException("发货回执未确认");
            await _db.Ado.CommitTranAsync();
        }
        catch
        {
            await _db.Ado.RollbackTranAsync();
            throw;
        }
        return HttpJsonResultData<BaseOperationAckResponse>.Success();
    }

    /// <summary>
    /// 执行退款后的游戏服扣除
    /// </summary>
    /// <param name="orderId">订单ID</param>
    /// <param name="reason">退款原因</param>
    public async Task<HttpJsonResultData<BaseOperationAckResponse>> RefundAsync(long orderId, string reason = "")
    {
        var orderLock = OrderLocks.GetOrAdd(orderId, _ => new SemaphoreSlim(1, 1));
        await orderLock.WaitAsync();
        try
        {
            var gameOrderEntity = await GetOrderAsync(orderId);

            // 领域前置守卫：已退款/已作废按既定口径返回成功
            if (gameOrderEntity.Status is OrderStatusEnum.Refunded or OrderStatusEnum.Voided)
            {
                return HttpJsonResultData<BaseOperationAckResponse>.Success();
            }

            var idempotencyContext = CreateFulfillmentCoordinator(gameOrderEntity, FulfillmentTypeEnum.Refund, 0, FulfillmentLedgerIdempotencyStore.OrderRefundIdempotencyScope);
            var decision = await idempotencyContext.Coordinator.BeginAsync(new IdempotencyBeginRequest(FulfillmentLedgerIdempotencyStore.OrderRefundIdempotencyScope, idempotencyContext.IdempotencyKey, FulfillmentLedgerIdempotencyStore.RequestDigest));
            if (decision.DecisionKind == IdempotencyDecisionKind.Replay)
            {
                return HttpJsonResultData<BaseOperationAckResponse>.Success();
            }

            if (decision.DecisionKind == IdempotencyDecisionKind.Busy)
            {
                return HttpJsonResultData<BaseOperationAckResponse>.Fail("订单处理中，请稍后重试");
            }

            try
            {
                if (gameOrderEntity.Status is OrderStatusEnum.Unpaid or OrderStatusEnum.NotShipped)
                {
                    await UpdateStatusAsync(gameOrderEntity.Id, OrderStatusEnum.Voided);
                    // 作废为业务终态（无实际扣除）：服务先行落 Voided，Complete 做存在性校验
                    await SettleVoidedAsync(idempotencyContext.IdempotencyKey, gameOrderEntity.ApplicationId);
                    await idempotencyContext.Coordinator.CompleteAsync(new IdempotencyCompletionRequest(idempotencyContext.Identifier, ReadOnlyMemory<byte>.Empty, 0));
                    return HttpJsonResultData<BaseOperationAckResponse>.Success();
                }

                var gameAreaEntity = await GetGameAreaAsync(gameOrderEntity);
                var roleId = await GetRoleIdAsync(gameOrderEntity);
                var playerCreateOrderResult = GetPlayerCreateOrderResult(gameOrderEntity);
                var itemsJson = JsonHelper.Serialize(playerCreateOrderResult.RewardsItem, EmbeddedJsonOptions.Instance);

                var request = new PlayerRefundOrderRequest
                {
                    AccountId = gameOrderEntity.AccountId ?? string.Empty,
                    ProductId = gameOrderEntity.Sku,
                    OrderId = gameOrderEntity.OrderId ?? gameOrderEntity.Id.ToString(),
                    RoleId = roleId,
                    IsRecharge = true,
                    IsSandbox = gameOrderEntity.IsSandbox ?? false,
                    Items = playerCreateOrderResult.RewardsItem,
                    Amount = gameOrderEntity.Amount,
                    Channel = gameOrderEntity.Channel ?? string.Empty,
                    PayChannel = gameOrderEntity.PayChannel ?? string.Empty,
                    Platform = gameOrderEntity.Platform ?? string.Empty,
                    Reason = reason ?? string.Empty,
                };

                var httpClient = _httpClientFactory.CreateClient();
                var areaAddress = GameServerEndpointUrlBuilder.Build(gameAreaEntity, GameServerEndpointKindEnum.Fulfillment, "req_player_refund_order");
                var content = await httpClient.PostJsonToStringAsync(areaAddress, request);
                var respPlayerRefund = content.ToHttpJsonResult<PlayerRefundOrderResponse>();
                if (respPlayerRefund.IsSuccess)
                {
                    await UpdateStatusAsync(gameOrderEntity.Id, OrderStatusEnum.Refunded);
                    await idempotencyContext.Coordinator.CompleteAsync(new IdempotencyCompletionRequest(idempotencyContext.Identifier, ReadOnlyMemory<byte>.Empty, 0));
                    return HttpJsonResultData<BaseOperationAckResponse>.Success();
                }

                // 失败原因同时并入游戏服返回 message 与退款原因，便于审计
                var failureReason = string.IsNullOrWhiteSpace(reason) ? respPlayerRefund.Message : $"{respPlayerRefund.Message} | reason={reason}";
                await WriteFailureReasonAsync(idempotencyContext.IdempotencyKey, failureReason, gameOrderEntity.ApplicationId);
                await idempotencyContext.Coordinator.FailAsync(new IdempotencyFailureRequest(idempotencyContext.Identifier, 0));
                return HttpJsonResultData<BaseOperationAckResponse>.Fail($"退款扣除失败: {respPlayerRefund.Message}");
            }
            catch (Exception)
            {
                await idempotencyContext.Coordinator.FailAsync(new IdempotencyFailureRequest(idempotencyContext.Identifier, 0));
                throw;
            }
        }
        finally
        {
            orderLock.Release();
        }
    }

    /// <summary>
    /// 人工补偿/重发。高风险人工操作入口，必须传入操作人 Id 用于审计。
    /// <para>按 Purchase 发货链路重新调一次游戏服发货；CompensateAsync 幂等键每次不同（含 Guid），
    /// 每次调用是独立意图、不做跨次去重，但每次都有独立审计记录；经协调器走统一机制（占位先行）并落定。</para>
    /// 保留订单当前状态。采购意图处于发送、待核对或待入账时，先核对原意图，禁止另建人工发放。
    /// </summary>
    /// <param name="orderId">订单ID</param>
    /// <param name="reason">补偿原因（落账本 FailureReason 仅在失败时）</param>
    /// <param name="operatorId">操作人 Id，必须 &gt; 0；0 表示系统自动调用，被拒绝</param>
    public async Task<HttpJsonResultData<BaseOperationAckResponse>> CompensateAsync(long orderId, string reason, long operatorId)
    {
        if (operatorId <= 0)
        {
            throw new Exception("人工补偿必须指定操作人");
        }

        var orderLock = OrderLocks.GetOrAdd(orderId, _ => new SemaphoreSlim(1, 1));
        await orderLock.WaitAsync();
        try
        {
            var gameOrderEntity = await GetOrderAsync(orderId);
            if (await _db.Queryable<GameOrderFulfillmentEntity>().AnyAsync(row => row.ApplicationId == gameOrderEntity.ApplicationId
                && row.OrderId == orderId && row.Type == FulfillmentTypeEnum.Purchase && (row.Status == FulfillmentStatusEnum.Pending
                    || row.Status == FulfillmentStatusEnum.AwaitingConfirmation || row.Status == FulfillmentStatusEnum.GrantConfirmed)))
                return HttpJsonResultData<BaseOperationAckResponse>.Fail("采购发放尚待核对或入账");
            // 先验证所有发货关联，再占位账本，拒绝的订单不产生待执行记录。
            _ = await GetGameAreaAsync(gameOrderEntity);
            _ = await GetRoleIdAsync(gameOrderEntity);

            if (gameOrderEntity.Status == OrderStatusEnum.Unpaid)
            {
                throw new Exception("订单未支付");
            }

            var idempotencyContext = CreateFulfillmentCoordinator(gameOrderEntity, FulfillmentTypeEnum.Compensate, operatorId, FulfillmentLedgerIdempotencyStore.OrderCompensateIdempotencyScope);
            await idempotencyContext.Coordinator.BeginAsync(new IdempotencyBeginRequest(FulfillmentLedgerIdempotencyStore.OrderCompensateIdempotencyScope, idempotencyContext.IdempotencyKey, FulfillmentLedgerIdempotencyStore.RequestDigest));

            var sendResult = await SendItemsAsync(gameOrderEntity, true, false, idempotencyContext.IdempotencyKey);
            if (sendResult.IsSuccess)
            {
                await idempotencyContext.Coordinator.CompleteAsync(new IdempotencyCompletionRequest(idempotencyContext.Identifier, ReadOnlyMemory<byte>.Empty, 0));
                return HttpJsonResultData<BaseOperationAckResponse>.Success();
            }

            var failureReason = string.IsNullOrWhiteSpace(reason) ? sendResult.Message : $"{sendResult.Message} | reason={reason}";
            await WriteFailureReasonAsync(idempotencyContext.IdempotencyKey, failureReason, gameOrderEntity.ApplicationId);
            await idempotencyContext.Coordinator.FailAsync(new IdempotencyFailureRequest(idempotencyContext.Identifier, 0));
            return HttpJsonResultData<BaseOperationAckResponse>.Fail($"人工补偿失败: {sendResult.Message}");
        }
        finally
        {
            orderLock.Release();
        }
    }

    /// <summary>
    /// 创建发货链路的协调器 + 账本表即 Store（占位模板携带订单快照全字段）。
    /// </summary>
    private FulfillmentIdempotencyContext CreateFulfillmentCoordinator(
        Entity.Business.Game.GameOrderEntity order, FulfillmentTypeEnum type, long operatorId, string idempotencyScope, string? existingKey = null)
    {
        var idempotencyKey = existingKey ?? BuildFulfillmentIdempotencyKey(type, order, operatorId);
        var template = BuildFulfillmentTemplate(order, type, GetItemsJson(order), operatorId);
        var store = new FulfillmentLedgerIdempotencyStore(_db, template);
        return new FulfillmentIdempotencyContext
        {
            Coordinator = new IdempotencyCoordinator(store, SystemClock.Instance, FulfillmentLedgerIdempotencyStore.CreateCoordinatorOptions()),
            Identifier = new IdempotencyRecordIdentifier(idempotencyScope, idempotencyKey),
            IdempotencyKey = idempotencyKey,
        };
    }

    /// <summary>
    /// 构造占位账本模板（订单快照全字段；并发恰一由账本唯一索引在库层仲裁）。
    /// </summary>
    private static GameOrderFulfillmentEntity BuildFulfillmentTemplate(
        Entity.Business.Game.GameOrderEntity order, FulfillmentTypeEnum type, string itemsJson, long operatorId)
    {
        var now = TimerHelper.UnixTimeSeconds();
        var operatorName = operatorId > 0 ? "admin" : "system";

        return new GameOrderFulfillmentEntity
        {
            ApplicationId = order.ApplicationId,
            OrderId = order.Id,
            PayChannel = order.PayChannel ?? string.Empty,
            ProviderTransactionId = order.ProviderTransactionId,
            Sku = order.Sku,
            RoleId = order.RoleId,
            AreaId = order.AreaId,
            AccountId = order.AccountId ?? string.Empty,
            Amount = order.Amount,
            ItemsJson = itemsJson ?? string.Empty,
            Type = type,
            Status = FulfillmentStatusEnum.Pending,
            IdempotencyKey = string.Empty,
#pragma warning disable CS8601 // 实体 FailureReason 字段在 DB schema 实际允许 null（= null! 仅满足 CS8618），运行时接受 null
            FailureReason = null,
#pragma warning restore CS8601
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
            DeleteTime = 0,
            DeletedId = 0,
            DeletedName = string.Empty,
            RowVersion = 0,
        };
    }

    /// <summary>
    /// 写入账本失败原因（业务事实，服务侧职责；状态列翻转由 Store 落定）。
    /// </summary>
    private async Task WriteFailureReasonAsync(string idempotencyKey, string failureReason, long applicationId)
    {
        await _db.Updateable<Entity.Business.Game.GameOrderFulfillmentEntity>()
                 .SetColumns(u => u.FailureReason == failureReason)
                 .Where(u => u.IdempotencyKey == idempotencyKey && u.ApplicationId == applicationId)
                 .ExecuteCommandAsync();
    }

    /// <summary>
    /// 落定作废终态（未实际发货的退款：无实际权益发放或扣除）。
    /// </summary>
    private async Task SettleVoidedAsync(string idempotencyKey, long applicationId)
    {
        await _db.Updateable<Entity.Business.Game.GameOrderFulfillmentEntity>()
                 .SetColumns(u => u.Status == FulfillmentStatusEnum.Voided)
                 .SetColumns(u => u.FailureReason == null)
                 .Where(u => u.IdempotencyKey == idempotencyKey && u.ApplicationId == applicationId)
                 .ExecuteCommandAsync();
    }

    /// <summary>
    /// 调游戏服 req_player_send_item 发货。ShipAsync 与 CompensateAsync 共用。
    /// </summary>
    private async Task<SendItemOutcome> SendItemsAsync(Entity.Business.Game.GameOrderEntity gameOrderEntity, bool isRecharge, bool forceSandbox, string key, Action? onDispatch = null)
    {
        var gameAreaEntity = await GetGameAreaAsync(gameOrderEntity);
        var roleId = await GetRoleIdAsync(gameOrderEntity);
        var playerCreateOrderResult = GetPlayerCreateOrderResult(gameOrderEntity);
        var itemsJson = JsonHelper.Serialize(playerCreateOrderResult.RewardsItem, EmbeddedJsonOptions.Instance);

        var request = new PlayerSendItemRequest
        {
            IdempotencyKey = key,
            OrderId = gameOrderEntity.Id,
            AccountId = gameOrderEntity.AccountId ?? string.Empty,
            ProductId = gameOrderEntity.Sku,
            PlayerId = roleId,
            IsRecharge = isRecharge,
            IsSandbox = forceSandbox || (gameOrderEntity.IsSandbox ?? false),
            Items = playerCreateOrderResult.RewardsItem,
            Amount = gameOrderEntity.Amount,
            Channel = gameOrderEntity.Channel ?? string.Empty,
            PayChannel = gameOrderEntity.PayChannel ?? string.Empty,
            Platform = gameOrderEntity.Platform ?? string.Empty,
        };

        using var httpClient = _httpClientFactory.CreateClient();
        var areaAddress = GameServerEndpointUrlBuilder.Build(gameAreaEntity, GameServerEndpointKindEnum.Fulfillment, "req_player_send_item");
        onDispatch?.Invoke();
        var content = await httpClient.PostJsonToStringAsync(areaAddress, request);
        RequireReceiptCode(content);
        var respPlayerCreate = content.ToHttpJsonResult<PlayerSendItemResponse>();

        return new SendItemOutcome
        {
            IsSuccess = respPlayerCreate.IsSuccess,
            Message = respPlayerCreate.Message,
            ItemsJson = itemsJson,
            RoleId = roleId,
        };
    }

    private static void RequireReceiptCode(string content)
    {
        using var envelope = System.Text.Json.JsonDocument.Parse(content);
        if (!envelope.RootElement.EnumerateObject().Any(field => field.Name.Equals("code", StringComparison.OrdinalIgnoreCase)
            && field.Value.ValueKind == System.Text.Json.JsonValueKind.Number && field.Value.TryGetInt32(out _)))
            throw new InvalidDataException("发货回执缺少业务结果码");
    }

    private static string GetItemsJson(Entity.Business.Game.GameOrderEntity gameOrderEntity)
    {
        var playerCreateOrderResult = GetPlayerCreateOrderResult(gameOrderEntity);
        return JsonHelper.Serialize(playerCreateOrderResult.RewardsItem, EmbeddedJsonOptions.Instance);
    }

    /// <summary>
    /// 构造权益发货幂等键。规则见 change。
    /// </summary>
    private static string BuildFulfillmentIdempotencyKey(FulfillmentTypeEnum type, Entity.Business.Game.GameOrderEntity order, long operatorId)
    {
        var channel = order.PayChannel ?? string.Empty;
        var providerTx = !string.IsNullOrWhiteSpace(order.ProviderTransactionId)
                             ? order.ProviderTransactionId
                             : $"order{order.Id}";

        switch (type)
        {
            case FulfillmentTypeEnum.Purchase:
                return $"purchase:{order.ApplicationId}:{order.Id}";
            case FulfillmentTypeEnum.Refund:
                return $"refund:{channel}:{providerTx}";
            case FulfillmentTypeEnum.Compensate:
            {
                var guidPart = Guid.NewGuid().ToString("N").Substring(0, 12);
                return $"compensate:{order.Id}:{operatorId}:{guidPart}";
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, "不支持的发放类型");
        }
    }

    private async Task<Entity.Business.Game.GameOrderEntity> GetOrderAsync(long orderId)
    {
        return await _db.Queryable<Entity.Business.Game.GameOrderEntity>().FirstAsync(u => u.Id == orderId)
               ?? throw BusinessError.Oh(CommonErrorCode.RecordNotFound);
    }

    private async Task<Entity.Business.Game.GameAreaEntity> GetGameAreaAsync(Entity.Business.Game.GameOrderEntity gameOrderEntity)
    {
        return await _db.Queryable<Entity.Business.Game.GameAreaEntity>().FirstAsync(u => u.Id == gameOrderEntity.AreaId
            && u.ApplicationId == gameOrderEntity.ApplicationId && u.ApplicationId > 0 && u.IsDeleted == false)
               ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
    }

    private async Task<long> GetRoleIdAsync(Entity.Business.Game.GameOrderEntity gameOrderEntity)
    {
        if (!long.TryParse(gameOrderEntity.RoleId, out var roleId))
        {
            throw new Exception("角色ID无效");
        }

        var gameRoleEntity = await _db.Queryable<Entity.Business.Game.GameRoleEntity>().FirstAsync(u => u.Id == roleId
            && u.AreaId == gameOrderEntity.AreaId && u.IsDeleted == false);
        if (gameRoleEntity == null)
        {
            throw new Exception("角色不存在");
        }

        return roleId;
    }

    private static PlayerCreateOrderResponse GetPlayerCreateOrderResult(Entity.Business.Game.GameOrderEntity gameOrderEntity)
    {
        if (string.IsNullOrWhiteSpace(gameOrderEntity.Content))
        {
            throw new Exception("订单内容为空");
        }

        return JsonHelper.Deserialize<PlayerCreateOrderResponse>(gameOrderEntity.Content)
               ?? throw new Exception("订单内容解析失败");
    }

    private async Task UpdateStatusAsync(long orderId, OrderStatusEnum status)
    {
        await _db.Updateable<Entity.Business.Game.GameOrderEntity>()
                 .SetColumns(u => u.Status == status)
                 .Where(u => u.Id == orderId)
                 .ExecuteCommandAsync();
    }

    /// <summary>
    /// 发货成功后累加角色累充（AllRecharge）。使用数据库侧累加并显式限定角色 Id，
    /// 避免依赖 SqlSugar 自动识别实体主键，也避免同角色多订单并发时读改写丢失。
    /// </summary>
    private async Task AddRoleAllRechargeAsync(long roleId, uint amount)
    {
        var amountInt = checked((int)amount);
        if (amountInt <= 0)
        {
            return;
        }

        var changed = await _db.Updateable<Entity.Business.Game.GameRoleEntity>()
                 .SetColumns(u => u.AllRecharge == (u.AllRecharge ?? 0) + amountInt)
                 .Where(u => u.Id == roleId)
                 .ExecuteCommandAsync();
        if (changed != 1) throw new InvalidOperationException("发货角色累充写入失败");
    }

    /// <summary>
    /// 发货链路幂等上下文（协调器 + 标识 + 键）。
    /// </summary>
    private sealed class FulfillmentIdempotencyContext
    {
        public IdempotencyCoordinator Coordinator { get; init; } = null!;

        public IdempotencyRecordIdentifier Identifier { get; init; } = null!;

        public string IdempotencyKey { get; init; } = null!;
    }

    private sealed class SendItemOutcome
    {
        public bool IsSuccess { get; set; }

        public string Message { get; set; } = null!;

        public string ItemsJson { get; set; } = null!;

        public long RoleId { get; set; }
    }
}
