using GameFrameX.Core.Export;
using GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;
using GameFrameX.Application.CommerceCenter.GameOrder.Dto;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.Enum;

#pragma warning disable CS8602, CS8604, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.CommerceCenter.GameOrder;

/// <summary>
/// 游戏支付订单服务
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 100)]
public class GameOrderService : GenericCrudService<Entity.Business.Game.GameOrderEntity, AddGameOrderEntityRequest, UpdateGameOrderEntityRequest, GameOrderResponse, PageGameOrderEntityRequest>
{
    // 订单导出只提供运营页面展示的字段，支付回执与内部交易载荷不进入工作簿。
    private static readonly HashSet<string> ExportFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "Id", "Status", "Amount", "AreaId", "PlayerId", "AccountId", "Content", "PayChannel",
        "Sku", "Channel", "IsSandbox", "AdventureSuffix", "OrderId", "SubChannel", "RoleRegisterTime", "CreatedTime",
    };

    private readonly FulfillmentIntentService _intents;
    private readonly FulfillmentDispatcher _dispatcher;
    private readonly CurrentUserContext _currentUserContext;

    public GameOrderService(SqlSugarRepository<Entity.Business.Game.GameOrderEntity> repository, FulfillmentIntentService intents,
        FulfillmentDispatcher dispatcher, CurrentUserContext currentUserContext) : base(repository)
    {
        _intents = intents;
        _dispatcher = dispatcher;
        _currentUserContext = currentUserContext;
    }

    /// <summary>
    /// 按当前应用的订单查看权与独立导出权生成受控 Excel 导出文件并持久化文件记录（不提供静态直链）。
    /// </summary>
    [HttpPost(CrudActionRoutes.Export)]
    [ApiDescriptionSettings(Name = "Export")]
    [NonUnify]
    [DisplayName("导出游戏订单")]
    public async Task<IActionResult> ExportAsync(DataExportRequest<PageGameOrderEntityRequest> input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameOrder/export");
        if (!await GameFrameX.Application.GmCenter.OperationsReadAuthorization.CanReadAsync(Repository.Context, applicationId, "api/gameOrder/page"))
            { throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403); }
        return await ExportCoreAsync(input.Query, input.Columns.Where(column => ExportFields.Contains(column.Field)).ToList(), input.Range, "游戏订单");
    }

    /// <summary>
    /// 订单由可信客户端下单和支付回调链路产生，禁止管理后台直接创建。
    /// </summary>
    protected override Task OnAddingAsync(AddGameOrderEntityRequest input)
    {
        throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
    }

    /// <summary>订单编辑保留持久化应用，并校验更改后的区服与角色关联。</summary>
    protected override async Task OnUpdatingAsync(UpdateGameOrderEntityRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameOrder/update");
        var entity = await Repository.GetFirstAsync(u => u.Id == input.Id && u.ApplicationId == applicationId && u.IsDeleted == false)
                     ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        if (entity.IsDirectPurchase)
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, "直连订单不可手工修改");
        }
        input.Adapt(entity);
        entity.ApplicationId = applicationId;
        await GameFrameX.Application.GmCenter.OperationsApplicationReferences.OrderAsync(Repository.Context, entity, applicationId);
    }

    /// <summary>详情与列表采用相同的有效区服归属，损坏父链、跨应用与不存在的订单统一隐藏。</summary>
    [HttpGet(CrudActionRoutes.Detail)]
    [ApiDescriptionSettings(Name = "Detail")]
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    [DisplayName("获取游戏订单详情")]
    public override async Task<GameOrderResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameOrder/detail", "GET");
        return await GameFrameX.Core.Service.Application.ApplicationReadQuery.Apply(Repository.AsQueryable(), applicationId)
            .Where(order => order.Id == input.Id && SqlFunc.Subqueryable<Entity.Business.Game.GameAreaEntity>()
                .Where(area => area.Id == order.AreaId && area.ApplicationId == applicationId && area.IsDeleted == false).Any())
            .Select<GameOrderResponse>().FirstAsync() ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
    }

    protected override ISugarQueryable<GameOrderResponse> BuildPageQuery(PageGameOrderEntityRequest input)
    {
        return Repository.AsQueryable()
                         // 列表与报表使用同一有效父区服集合，损坏的跨应用关联不计入分页总数。
                         .Where(u => SqlFunc.Subqueryable<Entity.Business.Game.GameAreaEntity>()
                             .Where(area => area.Id == u.AreaId && area.ApplicationId == u.ApplicationId && area.IsDeleted == false).Any())
                         .WhereIF(input.Status.HasValue, u => u.Status == input.Status)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.PlayerId), u => u.PlayerId == input.PlayerId)
                         .WhereIF(input.Amount > 0, u => u.Amount == input.Amount)
                         .WhereIF(input.AreaId > 0, u => u.AreaId == input.AreaId)
                         .WhereIF(input.SourcePackageId.HasValue, u => u.SourcePackageId == input.SourcePackageId)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.OrderId), u => u.OrderId == input.OrderId)
                         .WhereIF(input.Sku > 0, u => u.Sku == input.Sku)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.PayChannel), u => u.PayChannel.Contains(input.PayChannel.Trim()))
                         .WhereIF(!string.IsNullOrWhiteSpace(input.Channel), u => u.Channel.Contains(input.Channel.Trim()))
                         .WhereIF(!string.IsNullOrWhiteSpace(input.Platform), u => u.Platform.Contains(input.Platform.Trim()))
                         .WhereIF(input.IsSandbox.HasValue, u => u.IsSandbox == input.IsSandbox)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.AccountId), u => u.AccountId == input.AccountId)
                         .WhereIF(input.CreateTimeRange != null && input.CreateTimeRange.Count == 2 && input.CreateTimeRange[0] < input.CreateTimeRange[1],
                                  u => u.CreatedTime >= input.CreateTimeRange[0]
                                       && u.CreatedTime <= input.CreateTimeRange[1])
                         .Select<GameOrderResponse>();
    }

    /// <summary>
    /// 独立校验统计动作后，仅汇总当前应用有效区服的订单；区服筛选不扩大应用范围。
    /// </summary>
    [HttpPost]
    [ApiDescriptionSettings(Name = "Summary")]
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    public async Task<GameOrderSummaryResponse> SummaryAsync(PageGameOrderEntityRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameOrder/summary");
        // 范围先于金额和数量聚合，全部区服也只包含当前应用的有效区服。
        var baseQuery = Repository.AsQueryable()
                                  .Where(u => u.ApplicationId == applicationId && u.IsDeleted == false)
                                  .Where(u => SqlFunc.Subqueryable<Entity.Business.Game.GameAreaEntity>()
                                      .Where(area => area.Id == u.AreaId && area.ApplicationId == applicationId && area.IsDeleted == false).Any())
                                  .WhereIF(input.Status.HasValue, u => u.Status == input.Status)
                                  .WhereIF(!string.IsNullOrWhiteSpace(input.PlayerId), u => u.PlayerId == input.PlayerId)
                                  .WhereIF(input.Amount > 0, u => u.Amount == input.Amount)
                                  .WhereIF(input.AreaId > 0, u => u.AreaId == input.AreaId)
                         .WhereIF(input.SourcePackageId.HasValue, u => u.SourcePackageId == input.SourcePackageId)
                                  .WhereIF(!string.IsNullOrWhiteSpace(input.OrderId), u => u.OrderId == input.OrderId)
                                  .WhereIF(input.Sku > 0, u => u.Sku == input.Sku)
                                  .WhereIF(!string.IsNullOrWhiteSpace(input.PayChannel), u => u.PayChannel.Contains(input.PayChannel.Trim()))
                                  .WhereIF(!string.IsNullOrWhiteSpace(input.Channel), u => u.Channel.Contains(input.Channel.Trim()))
                                  .WhereIF(!string.IsNullOrWhiteSpace(input.Platform), u => u.Platform.Contains(input.Platform.Trim()))
                                  .WhereIF(input.IsSandbox.HasValue, u => u.IsSandbox == input.IsSandbox)
                                  .WhereIF(!string.IsNullOrWhiteSpace(input.AccountId), u => u.AccountId == input.AccountId)
                                  .WhereIF(input.CreateTimeRange != null && input.CreateTimeRange.Count == 2 && input.CreateTimeRange[0] < input.CreateTimeRange[1],
                                           u => u.CreatedTime >= input.CreateTimeRange[0]
                                                && u.CreatedTime <= input.CreateTimeRange[1]);

        var paidStatuses = new[] { OrderStatusEnum.NotShipped, OrderStatusEnum.Shipped, OrderStatusEnum.InitiateRefund, OrderStatusEnum.RefundRefused, OrderStatusEnum.Completed, };

        var totalStats = await baseQuery.Clone()
                               .Select(u => new AggregateRow { Amount = SqlFunc.AggregateSum(u.Amount), Count = SqlFunc.AggregateCount(u.Id), })
                               .FirstAsync();

        var paidQuery = baseQuery.Clone().Where(u => paidStatuses.Contains(u.Status));
        var paidStats = await paidQuery
                              .Select(u => new AggregateRow { Amount = SqlFunc.AggregateSum(u.Amount), Count = SqlFunc.AggregateCount(u.Id), })
                              .FirstAsync();

        var channelBreakdown = await baseQuery.Clone().GroupBy(u => u.PayChannel)
                                              .Select(u => new GameOrderChannelBreakdownResponse
                                              {
                                                  PayChannel = u.PayChannel,
                                                  Amount = SqlFunc.AggregateSum(u.Amount),
                                                  Count = SqlFunc.AggregateCount(u.Id),
                                              })
                                              .ToListAsync();

        var packageBreakdown = await baseQuery.Clone().GroupBy(u => u.SourcePackageId)
                                              .Select(u => new GameOrderPackageBreakdownResponse
                                              {
                                                  SourcePackageId = u.SourcePackageId,
                                                  Amount = SqlFunc.AggregateSum(u.Amount),
                                                  Count = SqlFunc.AggregateCount(u.Id),
                                              })
                                              .ToListAsync();

        var effectivePackageBreakdown = await baseQuery.Clone().GroupBy(u => u.EffectivePackageId)
                                              .Select(u => new GameOrderEffectivePackageBreakdownResponse
                                              {
                                                  EffectivePackageId = u.EffectivePackageId,
                                                  Amount = SqlFunc.AggregateSum(u.Amount),
                                                  Count = SqlFunc.AggregateCount(u.Id),
                                              })
                                              .ToListAsync();

        var statusBreakdown = await baseQuery.Clone().GroupBy(u => u.Status)
                                             .Select(u => new GameOrderStatusBreakdownResponse
                                             {
                                                 Status = u.Status,
                                                 Amount = SqlFunc.AggregateSum(u.Amount),
                                                 Count = SqlFunc.AggregateCount(u.Id),
                                             })
                                             .ToListAsync();

        return new GameOrderSummaryResponse
        {
            TotalAmount = totalStats?.Amount ?? 0,
            TotalCount = totalStats?.Count ?? 0,
            PaidAmount = paidStats?.Amount ?? 0,
            PaidCount = paidStats?.Count ?? 0,
            PayChannelBreakdown = channelBreakdown,
            PackageBreakdown = packageBreakdown,
            EffectivePackageBreakdown = effectivePackageBreakdown,
            StatusBreakdown = statusBreakdown,
        };
    }

    /// <summary>
    /// 游戏支付订单人工补发（高风险）。在订单上新建一条独立的补偿意图并立即投递，必须带操作人（当前登录 Admin）：
    /// 独立幂等键 + OperatorId 落账，不改动订单状态、不重复累加角色累充。采购意图在途或重试耗尽时拒绝。
    /// </summary>
    [HttpPost]
    [ApiDescriptionSettings(Name = "Send")]
    public async Task SendAsync(AddGameOrderEntityRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameOrder/send");
        var order = await Repository.GetFirstAsync(u => u.Id == input.Id && u.IsDeleted == false)
                    ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireSameApplication(applicationId, order.ApplicationId);
        await GameFrameX.Application.GmCenter.OperationsApplicationReferences.OrderAsync(Repository.Context, order, applicationId);
        GameOrderFulfillmentEntity ledger;
        try
        {
            ledger = await _intents.CreateCompensateIntentAsync(order, _currentUserContext.UserId);
        }
        catch (FulfillmentException exception)
        {
            throw BusinessError.Oh(exception.Message);
        }

        var result = await _dispatcher.DispatchAsync(ledger.Id, FulfillmentDispatcher.InlineWorker);
        if (result.Outcome is FulfillmentOutcome.Review or FulfillmentOutcome.Busy or FulfillmentOutcome.NotDue or FulfillmentOutcome.Rejected)
        {
            throw BusinessError.Oh(result.Message);
        }
    }

    private class AggregateRow
    {
        public long? Amount { get; set; }
        public int? Count { get; set; }
    }
}
#pragma warning restore CS8602, CS8604, CS8629