using GameFrameX.Core.Export;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;
using GameFrameX.Application.CommerceCenter.GameOrderFulfillment.Dto;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Http.Normalization;
using SqlSugar;

#pragma warning disable CS8602, CS8604, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.CommerceCenter.GameOrderFulfillment;

/// <summary>
/// 发货账本 Admin 查询/管理服务（-A /，承接账本事实源）。
/// <para>只读：PageAsync（继承基类）/ GetAsync 详情（继承基类）/ ExportAsync 导出当前过滤列表（上限 1000 行）。</para>
/// <para>高风险动作：RefundAsync / CompensateAsync / ResendAsync，全部只通过账本行推进，不再按订单来源分流。</para>
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 100)]
public class GameOrderFulfillmentService
    : GenericReadOnlyService<Entity.Business.Game.GameOrderFulfillmentEntity,
        GameOrderFulfillmentResponse,
        PageGameOrderFulfillmentEntityRequest>
{
    private readonly FulfillmentIntentService _intents;
    private readonly FulfillmentDispatcher _dispatcher;
    private readonly FulfillmentRefundService _refundService;
    private readonly GameOrderChannelRefundService _channelRefundService;
    private readonly SqlSugarRepository<Entity.Business.Game.GameOrderEntity> _orderRepository;
    private readonly CurrentUserContext _currentUserContext;

    private static readonly HashSet<string> ExportFields = new(StringComparer.OrdinalIgnoreCase)
    {
        nameof(GameOrderFulfillmentResponse.OrderId),
        nameof(GameOrderFulfillmentResponse.Type),
        nameof(GameOrderFulfillmentResponse.Status),
        nameof(GameOrderFulfillmentResponse.PayChannel),
        nameof(GameOrderFulfillmentResponse.ProviderTransactionId),
        nameof(GameOrderFulfillmentResponse.ProductId),
        nameof(GameOrderFulfillmentResponse.Amount),
        nameof(GameOrderFulfillmentResponse.PlayerId),
        nameof(GameOrderFulfillmentResponse.AreaId),
        nameof(GameOrderFulfillmentResponse.AccountId),
        nameof(GameOrderFulfillmentResponse.IdempotencyKey),
        nameof(GameOrderFulfillmentResponse.OperatorId),
        nameof(GameOrderFulfillmentResponse.CreatedTime),
    };

    public GameOrderFulfillmentService(
        SqlSugarRepository<Entity.Business.Game.GameOrderFulfillmentEntity> repository,
        SqlSugarRepository<Entity.Business.Game.GameOrderEntity> orderRepository,
        FulfillmentIntentService intents,
        FulfillmentDispatcher dispatcher,
        FulfillmentRefundService refundService,
        GameOrderChannelRefundService channelRefundService,
        CurrentUserContext currentUserContext)
        : base(repository)
    {
        _orderRepository = orderRepository;
        _intents = intents;
        _dispatcher = dispatcher;
        _refundService = refundService;
        _channelRefundService = channelRefundService;
        _currentUserContext = currentUserContext;
    }

    /// <summary>
    /// 账本详情：强制校验当前应用成员身份、详情动作权限及有效区服归属，跨应用与损坏关联均按不存在返回 404。
    /// </summary>
    [HttpGet(CrudActionRoutes.Detail)]
    [ApiDescriptionSettings(Name = "Detail")]
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    [DisplayName("获取发货账本详情")]
    public override async Task<GameOrderFulfillmentResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameOrderFulfillment/detail", "GET");
        return await GameFrameX.Core.Service.Application.ApplicationReadQuery.Apply(Repository.AsQueryable(), applicationId)
            .Where(row => row.Id == input.Id && (row.AreaId <= 0 || SqlFunc.Subqueryable<Entity.Business.Game.GameAreaEntity>()
                .Where(area => area.Id == row.AreaId && area.ApplicationId == applicationId && area.IsDeleted == false).Any()))
            .Select<GameOrderFulfillmentResponse>()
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
                         .WhereIF(!string.IsNullOrWhiteSpace(input.ProductId), u => u.ProductId == input.ProductId)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.AccountId), u => u.AccountId == input.AccountId)
                         .WhereIF(input.OperatorId.HasValue, u => u.OperatorId == input.OperatorId.Value)
                         .WhereIF(input.CreateTimeRange != null && input.CreateTimeRange.Count == 2 && input.CreateTimeRange[0] < input.CreateTimeRange[1],
                                  u => u.CreatedTime >= input.CreateTimeRange[0]
                                       && u.CreatedTime <= input.CreateTimeRange[1])
                         .Select<GameOrderFulfillmentResponse>();
    }

    /// <summary>
    /// 按当前应用的实时查看及导出权限读取账本（上限 1000 行；生成 Excel 文件）。
    /// </summary>
    [HttpPost(CrudActionRoutes.Export)]
    [ApiDescriptionSettings(Name = "Export")]
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    [NonUnify]
    public async Task<IActionResult> ExportAsync(DataExportRequest<PageGameOrderFulfillmentEntityRequest> input)
    {
        EnsureInputNotNull(input);
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameOrderFulfillment/export");
        if (!await GameFrameX.Application.GmCenter.OperationsReadAuthorization.CanReadAsync(Repository.Context, applicationId, "api/gameOrderFulfillment/page"))
            { throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403); }
        var columns = input.Columns.Where(column => column != null && ExportFields.Contains(column.Field)).ToList();
        return await ExportCoreAsync(input.Query, columns, input.Range, "权益发货账本", maximumRows: 1000);
    }

    /// <summary>
    /// 退款扣除（高风险）。旧渠道已支付订单先走渠道退款，渠道成功后再登记退款并本地入账（未发放作废、已发放扣回）；
    /// 未付款订单跳过渠道直接作废。直连订单只登记退款发起并冻结未落定的采购意图，等待渠道确认。
    /// </summary>
    [HttpPost]
    [ApiDescriptionSettings(Name = "Refund")]
    public async Task<FulfillmentActionResponse> RefundAsync(FulfillmentActionRequest input)
    {
        var order = await RequireOrderAsync(input.Id, "api/gameOrderFulfillment/refund");
        if (order.IsDirectPurchase)
        {
            // 直连退款只登记发起，必须能追溯到已登录的操作人与有效原因。
            var actor = _currentUserContext.UserId;
            var directReason = input.Reason?.Trim();
            if (actor <= 0 || string.IsNullOrEmpty(directReason) || directReason.Length > 512)
                { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, "须提供已登录的操作员及有效原因"); }
            await _refundService.RequestAsync(order, directReason, actor);
            return new FulfillmentActionResponse { OrderId = order.Id, Type = FulfillmentTypeEnum.Refund };
        }

        var reason = string.IsNullOrWhiteSpace(input.Reason) ? "后台退款" : input.Reason;

        if (order.Status != OrderStatusEnum.Unpaid)
        {
            // 渠道退款必须先于本地账本扣除成功执行；渠道失败或不支持时抛统一错误码，本地账本不动。
            await _channelRefundService.RefundByOrderAsync(order, reason);
        }

        EnsureAccepted(await _refundService.RecordChannelRefundAsync(order.Id, reason, _currentUserContext.UserId), rejectionIsError: false);
        return new FulfillmentActionResponse { OrderId = order.Id, Type = FulfillmentTypeEnum.Refund };
    }

    /// <summary>
    /// 人工补偿（高风险）。在订单上新建一条独立的补偿意图并立即投递；不改订单状态、不重复累充。
    /// 采购意图在途或重试耗尽时拒绝，后者应使用补发复位原意图。
    /// </summary>
    [HttpPost]
    [ApiDescriptionSettings(Name = "Compensate")]
    public async Task<FulfillmentActionResponse> CompensateAsync(FulfillmentActionRequest input)
    {
        var order = await RequireOrderAsync(input.Id, "api/gameOrderFulfillment/compensate");
        GameOrderFulfillmentEntity ledger;
        try
        {
            ledger = await _intents.CreateCompensateIntentAsync(order, _currentUserContext.UserId);
        }
        catch (FulfillmentException exception)
        {
            throw BusinessError.Oh(exception.Message);
        }

        EnsureAccepted(await _dispatcher.DispatchAsync(ledger.Id, FulfillmentDispatcher.InlineWorker));
        return new FulfillmentActionResponse { OrderId = order.Id, Type = FulfillmentTypeEnum.Compensate };
    }

    /// <summary>
    /// 重发 / 核对（高风险）。缺省为重发：只对可重投的待人工行（投递前置门失败、发送前失败耗尽）复位原意图并投递一次；
    /// 结果不明的行（待核对、投递中、超时未查到回执、回执不符）返回 OrderErrorCode.FulfillmentOutcomeUnknown 且不改任何状态。
    /// <paramref name="input"/>.ReconcileOnly 为 true 时只按键查询回执、绝不投递，无论账本行处于什么状态。
    /// 动作结果由账本行状态决定，不按订单来源分流。
    /// </summary>
    /// <param name="input">账本主键、操作原因与是否只核对。</param>
    [HttpPost]
    [ApiDescriptionSettings(Name = "Resend")]
    public async Task<FulfillmentActionResponse> ResendAsync(FulfillmentActionRequest input)
    {
        return await ResendRowAsync(input.Id, await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameOrderFulfillment/resend"), input.ReconcileOnly);
    }

    /// <summary>
    /// 账本行人工动作的唯一实现，账本页「重发 / 核对」与网页商城失败单「重做」共用：按当前应用逐层校验账本行及其订单归属后，
    /// 再投判定只取 <see cref="FulfillmentReasons.Classify"/>：可重投的待人工行复位重投一次、发放意图立即投递；
    /// 结果不明的行重发时抛 OrderErrorCode.FulfillmentOutcomeUnknown（不改状态），核对时只查回执；不可操作的行按业务错误返回。
    /// 调用方必须先完成各自端点的授权并传入当前应用。
    /// </summary>
    /// <param name="ledgerId">账本行主键。</param>
    /// <param name="applicationId">调用方端点授权得到的当前应用。</param>
    /// <param name="reconcileOnly">true 只核对回执；false 为重发语义。</param>
    internal async Task<FulfillmentActionResponse> ResendRowAsync(long ledgerId, long applicationId, bool reconcileOnly)
    {
        var ledger = await Repository.GetFirstAsync(row => row.Id == ledgerId && row.IsDeleted == false)
                    ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        var order = await RequireOwnedOrderAsync(ledger, applicationId);
        if (reconcileOnly)
        {
            EnsureReconciled(await _dispatcher.ReconcileAsync(ledger.Id, FulfillmentDispatcher.InlineWorker));
            return new FulfillmentActionResponse { OrderId = order.Id, Type = ledger.Type };
        }

        switch (FulfillmentReasons.Classify(ledger))
        {
            case FulfillmentReasons.Disposition.Redeliverable:
                EnsureAccepted(ledger.Status == FulfillmentStatusEnum.Review
                    ? await _dispatcher.RetryManuallyAsync(ledger.Id)
                    : await _dispatcher.DispatchAsync(ledger.Id, FulfillmentDispatcher.InlineWorker));
                break;
            case FulfillmentReasons.Disposition.Settled:
                EnsureAccepted(await _dispatcher.DispatchAsync(ledger.Id, FulfillmentDispatcher.InlineWorker));
                break;
            case FulfillmentReasons.Disposition.ReconcileOnly:
                // 结果不明：请求可能已到达游戏服，再投会双发；不改任何状态。
                throw BusinessError.Oh(OrderErrorCode.FulfillmentOutcomeUnknown);
            default:
                throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, new { message = ledger.Type == FulfillmentTypeEnum.Compensate ? "人工补偿行不复位，需要时另起一次补偿" : "退款冻结或订单缺失的账本行不允许补发" });
        }

        return new FulfillmentActionResponse { OrderId = order.Id, Type = ledger.Type };
    }

    /// <summary>核对只查回执：查到终局回执即入账；仍不明（未查到回执、回执不符、被其他持有者占用）按结果不明或并发冲突返回，账本行可操作性不变。</summary>
    private static void EnsureReconciled(FulfillmentResult result)
    {
        if (result.Outcome == FulfillmentOutcome.Busy)
        {
            throw BusinessError.Oh(CommonErrorCode.ConcurrencyConflict);
        }

        if (result.Outcome is FulfillmentOutcome.Review or FulfillmentOutcome.NotDue)
        {
            throw BusinessError.Oh(OrderErrorCode.FulfillmentOutcomeUnknown);
        }
    }

    /// <summary>人工履约只接受账本主键：端点授权后按当前应用逐层校验账本及关联订单归属。</summary>
    private async Task<Entity.Business.Game.GameOrderEntity> RequireOrderAsync(long inputId, string route)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, route);
        var fulfillment = await Repository.GetFirstAsync(u => u.Id == inputId && u.IsDeleted == false);
        if (fulfillment == null || fulfillment.OrderId <= 0)
            { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
        return await RequireOwnedOrderAsync(fulfillment, applicationId);
    }

    /// <summary>账本行及其关联订单都必须属于当前应用，且订单的区服 / 分包等引用在该应用内成立。</summary>
    private async Task<Entity.Business.Game.GameOrderEntity> RequireOwnedOrderAsync(Entity.Business.Game.GameOrderFulfillmentEntity fulfillment, long applicationId)
    {
        if (fulfillment.OrderId <= 0)
            { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
        GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireSameApplication(applicationId, fulfillment.ApplicationId);
        var order = await _orderRepository.GetFirstAsync(u => u.Id == fulfillment.OrderId && u.IsDeleted == false)
            ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireSameApplication(applicationId, order.ApplicationId);
        await GameFrameX.Application.GmCenter.OperationsApplicationReferences.OrderAsync(Repository.Context, order, applicationId);
        return order;
    }

    /// <summary>
    /// 人工动作只要账本行已被接续（入账、作废或安排核对）即视为受理；发送前失败、转人工、
    /// 被其他持有者占用或未到重试时间按业务错误返回，账本行本身仍按投递结果留在原状态。
    /// 渠道退款已成功的退款登记例外：扣除请求未发出只表示稍后重试，不能把已完成的渠道退款报成失败。
    /// </summary>
    private static void EnsureAccepted(FulfillmentResult result, bool rejectionIsError = true)
    {
        if (result.Outcome is FulfillmentOutcome.Review or FulfillmentOutcome.Busy or FulfillmentOutcome.NotDue
            || (rejectionIsError && result.Outcome == FulfillmentOutcome.Rejected))
        {
            throw BusinessError.Oh(result.Message);
        }
    }
}
#pragma warning restore CS8602, CS8604, CS8629
