using GameFrameX.Entity.Business.Game;
using GameFrameX.Application.CommerceCenter.GameOrder;
using GameFrameX.Application.CommerceCenter.GameOrderFulfillment.Dto;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Http.Normalization;

#pragma warning disable CS8602, CS8604, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.CommerceCenter.GameOrderFulfillment;

/// <summary>
/// 权益发货账本 Admin 查询/管理服务（-A /，承接 账本事实源）。
/// <para>只读：PageAsync（继承基类）/ GetAsync 详情（继承基类）/ ExportAsync 导出当前过滤列表（上限 1000 行）。</para>
/// <para>高风险动作：RefundAsync / CompensateAsync / ResendAsync，全部委托 GameOrderShipService（已落地的账本写入 + 操作人审计 + 幂等链路）。</para>
/// <para>事实数据铁律：OnAddingAsync / OnUpdatingAsync 抛错关闭默认 AddAsync/UpdateAsync 端点，无 DeleteAsync 端点。</para>
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 100)]
public class GameOrderFulfillmentService
    : GenericCrudService<Entity.Business.Game.GameOrderFulfillmentEntity,
        FulfillmentActionRequest,
        UpdateGameOrderFulfillmentEntityRequest,
        GameOrderFulfillmentResponse,
        PageGameOrderFulfillmentEntityRequest>
{
    private readonly GameOrderShipService _shipService;
    private readonly GameOrderChannelRefundService _channelRefundService;
    private readonly SqlSugarRepository<Entity.Business.Game.GameOrderEntity> _orderRepository;
    private readonly CurrentUserContext _currentUserContext;

    public GameOrderFulfillmentService(
        SqlSugarRepository<Entity.Business.Game.GameOrderFulfillmentEntity> repository,
        SqlSugarRepository<Entity.Business.Game.GameOrderEntity> orderRepository,
        GameOrderShipService shipService,
        GameOrderChannelRefundService channelRefundService,
        CurrentUserContext currentUserContext)
        : base(repository)
    {
        _orderRepository = orderRepository;
        _shipService = shipService;
        _channelRefundService = channelRefundService;
        _currentUserContext = currentUserContext;
    }

    /// <summary>
    /// 账本由发货链路产生，禁止管理后台直接创建。
    /// </summary>
    protected override Task OnAddingAsync(FulfillmentActionRequest input)
    {
        throw new Exception("权益发货账本由发货链路产生，不支持通过管理后台直接创建");
    }

    /// <summary>
    /// 账本为事实数据，禁止管理后台修改。
    /// </summary>
    protected override Task OnUpdatingAsync(UpdateGameOrderFulfillmentEntityRequest input)
    {
        throw new Exception("权益发货账本为事实数据，不支持修改");
    }

    /// <summary>
    /// 权益发货账本详情：强制校验当前应用成员身份、详情动作权限及有效区服归属，跨应用与损坏关联均按不存在返回 404。
    /// </summary>
    [HttpGet(CrudActionRoutes.Detail)]
    [ApiDescriptionSettings(Name = "Detail")]
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    [DisplayName("获取权益发货账本详情")]
    public override async Task<GameOrderFulfillmentResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameOrderFulfillment/detail", "GET");
        return await GameFrameX.Core.Service.Application.ApplicationReadQuery.Apply(Repository.AsQueryable(), applicationId)
            .Where(row => row.Id == input.Id && (row.AreaId <= 0 || SqlFunc.Subqueryable<Entity.Business.Game.GameAreaEntity>()
                .Where(area => area.Id == row.AreaId && area.ApplicationId == applicationId && area.IsDeleted == false).Any()))
            .Select(row => new GameOrderFulfillmentResponse
            {
                ManagedDelivery = SqlFunc.Subqueryable<GameOrderEntity>().Where(order =>
                    order.ApplicationId == row.ApplicationId && order.Id == row.OrderId &&
                    order.PaymentConfigVersionId != null && order.IsDeleted == false).Any()
            }, true)
            .FirstAsync() ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
    }

    /// <summary>
    /// 账本分页查询过滤（字段穷举见 change）。
    /// </summary>
    protected override ISugarQueryable<GameOrderFulfillmentResponse> BuildPageQuery(PageGameOrderFulfillmentEntityRequest input)
    {
        return Repository.AsQueryable()
                         .Where(u => u.AreaId <= 0 || SqlFunc.Subqueryable<Entity.Business.Game.GameAreaEntity>()
                             .Where(area => area.Id == u.AreaId && area.ApplicationId == u.ApplicationId && area.IsDeleted == false).Any())
                         .WhereIF(input.OrderId.HasValue, u => u.OrderId == input.OrderId.Value)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.PlayerId), u => u.PlayerId == input.PlayerId)
                         .WhereIF(input.AreaId.HasValue, u => u.AreaId == input.AreaId.Value)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.PayChannel), u => u.PayChannel.Contains(input.PayChannel.Trim()))
                         .WhereIF(!string.IsNullOrWhiteSpace(input.ProviderTransactionId), u => u.ProviderTransactionId == input.ProviderTransactionId)
                         .WhereIF(input.Type.HasValue, u => u.Type == input.Type.Value)
                         .WhereIF(input.Status.HasValue, u => u.Status == input.Status.Value)
                         .WhereIF(input.Sku.HasValue, u => u.Sku == input.Sku.Value)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.AccountId), u => u.AccountId == input.AccountId)
                         .WhereIF(input.OperatorId.HasValue, u => u.OperatorId == input.OperatorId.Value)
                         .WhereIF(input.CreateTimeRange != null && input.CreateTimeRange.Count == 2 && input.CreateTimeRange[0] < input.CreateTimeRange[1],
                                  u => u.CreatedTime >= input.CreateTimeRange[0]
                                       && u.CreatedTime <= input.CreateTimeRange[1])
                         .Select(u => new GameOrderFulfillmentResponse
                         {
                             ManagedDelivery = SqlFunc.Subqueryable<GameOrderEntity>().Where(order =>
                                 order.ApplicationId == u.ApplicationId && order.Id == u.OrderId &&
                                 order.PaymentConfigVersionId != null && order.IsDeleted == false).Any()
                         }, true);
    }

    /// <summary>
    /// 按当前应用的实时查看及导出权限读取账本（上限 1000 行；文件化由前端处理）。
    /// </summary>
    [HttpPost]
    [ApiDescriptionSettings(Name = "Export")]
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    public async Task<List<GameOrderFulfillmentResponse>> ExportAsync(PageGameOrderFulfillmentEntityRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameOrderFulfillment/export");
        if (!await GameFrameX.Application.GmCenter.OperationsReadAuthorization.CanReadAsync(Repository.Context, applicationId, "api/gameOrderFulfillment/page"))
            { throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403); }
        // 导出权限不隐含查看权限，且范围在取数上限前进入 SQL。
        return await BuildPageQuery(input).Where(row => SqlFunc.Subqueryable<Entity.Business.Game.GameOrderFulfillmentEntity>()
            .Where(item => item.Id == row.Id && item.ApplicationId == applicationId && item.IsDeleted == false).Any()).Take(1000).ToListAsync();
    }

    /// <summary>
    /// 退款扣除（高风险）。 / 起两阶段：已支付订单先渠道退款（按 PayChannel 路由 IRefundManager——
    /// 渠道失败 / 不支持主动退款 / 配置缺失抛统一错误码 PaymentErrorCode 段 704，本地账本不动），
    /// 渠道成功后委托 GameOrderShipService.RefundAsync：按订单状态走作废 / 扣除路径，账本落 RefundAsync 类型 + 状态 + FailureReason。
    /// Unpaid 订单未收款，跳过渠道直接本地作废。
    /// <para>：Admin result 统一对象契约——失败抛 BusinessException 走 AdminResultFilter 统一错误路径，不再透传 HttpJsonResultData 双重信封。</para>
    /// </summary>
    [HttpPost]
    [ApiDescriptionSettings(Name = "Refund")]
    public async Task<FulfillmentActionResponse> RefundAsync(FulfillmentActionRequest input)
    {
        // ：Unpaid 未收款无需渠道退款，直接本地作废；其余状态先渠道退款成功再扣本地账本
        var order = await RequireOrderAsync(input.Id, "api/gameOrderFulfillment/refund");
        var direct = await DirectActionAsync(order, FulfillmentTypeEnum.Refund, input.Reason);
        if (direct != null) { return direct; }
        var result = await _shipService.RefundAsync(order.Id, input.Reason, current => _channelRefundService.RefundByOrderAsync(current, input.Reason));
        EnsureActionSucceeded(result);
        return new FulfillmentActionResponse { OrderId = order.Id, Type = FulfillmentTypeEnum.Refund, };
    }

    /// <summary>
    /// 人工补偿/补发（高风险）。委托 GameOrderShipService.CompensateAsync：按 Purchase 链路重发，账本落 CompensateAsync 类型 + OperatorId 审计。
    /// <para>：Admin result 统一对象契约——失败抛 BusinessException 走 AdminResultFilter 统一错误路径，不再透传 HttpJsonResultData 双重信封。</para>
    /// </summary>
    [HttpPost]
    [ApiDescriptionSettings(Name = "Compensate")]
    public async Task<FulfillmentActionResponse> CompensateAsync(FulfillmentActionRequest input)
    {
        var order = await RequireOrderAsync(input.Id, "api/gameOrderFulfillment/compensate");
        if (order.PaymentConfigVersionId is > 0)
            { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, "版本化订单只允许在系统重试耗尽后通过原发货号重发"); }
        var direct = await DirectActionAsync(order, FulfillmentTypeEnum.Compensate, input.Reason);
        if (direct != null) { return direct; }
        var reason = string.IsNullOrWhiteSpace(input.Reason) ? "人工补偿" : input.Reason;
        var result = await _shipService.CompensateAsync(order.Id, reason, _currentUserContext.UserId);
        EnsureActionSucceeded(result);
        return new FulfillmentActionResponse { OrderId = order.Id, Type = FulfillmentTypeEnum.Compensate, };
    }

    /// <summary>
    /// 重新发货（高风险）。显式核对采购时按原意图键取得可靠凭证并补记本地事实；普通补发保留独立人工补偿意图。
    /// <para>：Admin result 统一对象契约，同 CompensateAsync。</para>
    /// </summary>
    [HttpPost]
    [ApiDescriptionSettings(Name = "Resend")]
    public async Task<FulfillmentActionResponse> ResendAsync(FulfillmentActionRequest input)
    {
        var order = await RequireOrderAsync(input.Id, "api/gameOrderFulfillment/resend");
        var direct = await DirectActionAsync(order, FulfillmentTypeEnum.Purchase, input.Reason);
        if (direct != null) { return direct; }
        if (input.ReconcilePurchase)
        {
            EnsureActionSucceeded(await _shipService.ReconcilePurchaseAsync(order.Id));
            return new FulfillmentActionResponse { OrderId = order.Id, Type = FulfillmentTypeEnum.Purchase };
        }
        var reason = string.IsNullOrWhiteSpace(input.Reason) ? "重新发货" : input.Reason;
        var result = await _shipService.CompensateAsync(order.Id, reason, _currentUserContext.UserId);
        EnsureActionSucceeded(result);
        return new FulfillmentActionResponse { OrderId = order.Id, Type = FulfillmentTypeEnum.Compensate, };
    }

    private async Task<FulfillmentActionResponse?> DirectActionAsync(GameOrderEntity order, FulfillmentTypeEnum action, string? reason)
    {
        var db = Repository.Context;
        var direct = await db.Queryable<GamePurchaseOrderEntity>().FirstAsync(row => row.ApplicationId == order.ApplicationId && row.GameOrderId == order.Id);
        if (direct == null)
        {
            if (order.OrderId?.StartsWith("PO", StringComparison.Ordinal) == true)
                { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, "订单来源待核对"); }
            return null;
        }
        var actor = _currentUserContext.UserId;
        reason = reason?.Trim();
        if (actor <= 0 || string.IsNullOrEmpty(reason) || reason.Length > 512)
            { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, "须提供已登录的操作员及有效原因"); }
        await db.Insertable(new GamePurchaseOperatorRequestEntity
        {
            ApplicationId = order.ApplicationId, PurchaseOrderId = direct.Id, OperatorId = actor,
            Action = action, Reason = reason, CreatedTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        }).ExecuteCommandAsync();
        var state = direct.DeliveryState;
        if (action == FulfillmentTypeEnum.Refund)
        {
            var refund = new GameFrameX.Core.Service.Business.PurchaseOrderRefundOperations(db, TimeProvider.System);
            await refund.RequestAsync(order.ApplicationId, direct.PublicOrderId);
            state = await db.Queryable<GamePurchaseOrderEntity>().Where(row => row.Id == direct.Id).Select(row => row.RefundState).SingleAsync();
        }
        else
        {
            // 仅允许已授权的重发动作重新调度已耗尽重试的原意图。未知结果和退款冻结不可绕过。
            if (action != FulfillmentTypeEnum.Purchase || direct.PaymentState != PurchaseOrderPaymentState.Paid ||
                direct.RefundState != PurchaseOrderRefundState.None || string.IsNullOrEmpty(direct.FulfillmentKey))
                { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, "当前订单不允许人工补发"); }
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var changed = await db.Updateable<GamePurchaseOrderFulfillmentEntity>()
                .SetColumns(row => new GamePurchaseOrderFulfillmentEntity {
                    NextAttemptAt = now, State = PurchaseOrderDeliveryState.Pending, LastErrorCode = "manual-resend"
                }).Where(row => row.ApplicationId == direct.ApplicationId && row.PurchaseOrderId == direct.Id &&
                    row.FulfillmentKey == direct.FulfillmentKey && row.LeaseUntil <= now && row.AttemptCount >= 4 &&
                    row.State == PurchaseOrderDeliveryState.Review && row.LastErrorCode == "retry-exhausted").ExecuteCommandAsync();
            if (changed != 1) { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, "尚未耗尽重试或已安排补发"); }
            state = PurchaseOrderDeliveryState.Pending;
        }
        return new FulfillmentActionResponse { OrderId = order.Id, Type = action, PurchaseOrderState = state };
    }

    /// <summary>人工履约仅接受账本主键，逐层校验账本及关联订单的应用归属。</summary>
    private async Task<Entity.Business.Game.GameOrderEntity> RequireOrderAsync(long inputId, string route)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, route);
        var fulfillment = await Repository.GetFirstAsync(u => u.Id == inputId && u.IsDeleted == false);
        if (fulfillment == null || fulfillment.OrderId <= 0)
            { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
        GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireSameApplication(applicationId, fulfillment.ApplicationId);
        var order = await _orderRepository.GetFirstAsync(u => u.Id == fulfillment.OrderId && u.IsDeleted == false)
            ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireSameApplication(applicationId, order.ApplicationId);
        await GameFrameX.Application.GmCenter.OperationsApplicationReferences.OrderAsync(Repository.Context, order, applicationId);
        return order;
    }

    /// <summary>
    /// 转译 GameOrderShipService 的信封结果：失败抛 BusinessException（AdminResultFilter 统一包装非 0 响应码），
    /// 成功无返回。 起 ShipService 泛型为 BaseOperationAckResponse（data 恒空，仅承载成败与消息），转译仍收敛在本服务边界内。
    /// </summary>
    private static void EnsureActionSucceeded(HttpJsonResultData<BaseOperationAckResponse> result)
    {
        if (!result.IsSuccess)
        {
            // ship service 的 Fail 消息已自带动作前缀（如「退款扣除失败: …」），原样透传给 Admin 统一错误路径
            throw BusinessError.Oh(result.Message ?? "操作失败");
        }
    }

    /// <summary>事实记录由来源流程维护，管理端禁止直接写入。</summary>
    [NonAction]
    public override Task DeleteAsync(BaseDeleteRequest input) => throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
}
#pragma warning restore CS8602, CS8604, CS8629
