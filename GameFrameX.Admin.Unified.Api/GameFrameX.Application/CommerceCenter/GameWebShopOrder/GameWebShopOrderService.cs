using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Application.CommerceCenter.GamePlayerOrderFulfillment;
using GameFrameX.Application.CommerceCenter.GameWebShopOrder.Dto;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Core.Service.Application;
using GameFrameX.Application.GmCenter;
using GameFrameX.Core.Service.Base;
using GameFrameX.Core.Exceptions;

#pragma warning disable CS8602, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.CommerceCenter.GameWebShopOrder;

/// <summary>
/// 页面商城订单（网页商城失败单）。失败单的补发不再直接请求游戏服：按关联订单调用与玩家订单履约页「重发」同一服务方法，
/// 发货、重试、核对与累充全部由统一发货账本承担。
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 100)]
public class GameWebShopOrderService : GenericCrudSelectService<Entity.Business.Game.GameWebShopOrderEntity, AddGameWebShopOrderEntityRequest, UpdateGameWebShopOrderEntityRequest, GameWebShopOrderResponse, PageGameWebShopOrderEntityRequest>
{
    private readonly GamePlayerOrderFulfillmentIntentService _intents;
    private readonly GamePlayerOrderFulfillmentService _fulfillment;

    /// <summary>
    /// 页面商城订单订单失败
    /// </summary>
    /// <param name="repository"></param>
    /// <param name="intents">发货账本占位服务：按关联订单查找采购发放账本行。</param>
    /// <param name="fulfillment">玩家订单履约服务：补发与账本页「重发」走同一方法。</param>
    /// <returns></returns>
    public GameWebShopOrderService(
        SqlSugarRepository<Entity.Business.Game.GameWebShopOrderEntity> repository,
        GamePlayerOrderFulfillmentIntentService intents,
        GamePlayerOrderFulfillmentService fulfillment) : base(repository)
    {
        _intents = intents;
        _fulfillment = fulfillment;
    }

    /// <summary>
    /// 商城订单由可信客户端下单和支付回调链路产生，禁止管理后台直接创建。
    /// </summary>
    protected override Task OnAddingAsync(AddGameWebShopOrderEntityRequest input, MutationContext context)
    {
        throw new Exception("商城订单由客户端商城下单链路产生，不支持通过管理后台直接创建");
    }


    /// <summary>
    /// 构建分页查询条件
    /// </summary>
    protected override ISugarQueryable<GameWebShopOrderResponse> BuildPageQuery(PageGameWebShopOrderEntityRequest input)
    {
        return Repository.AsQueryable()
                         .WhereIF(!string.IsNullOrWhiteSpace(input.SearchKey), u =>
                                      u.Name.Contains(input.SearchKey.Trim())
                         )
                         .WhereIF(!string.IsNullOrWhiteSpace(input.Title), u => u.Name.Contains(input.Title.Trim()))
                         .Select<GameWebShopOrderResponse>();
    }

    /// <summary>
    /// 失败单补发的薄适配：事务内读取失败单、校验父链与版本，按侧表 <c>OrderId</c>（订单公开单号，应用内唯一）找到关联订单及其
    /// 采购发放账本行，再调用与账本页「重发」同一服务方法；成功后条件更新「已补发」。无关联订单或无采购账本行时返回稳定业务错误，
    /// 指向玩家订单履约页处理。本方法不直接请求游戏服。
    /// </summary>
    /// <param name="input">失败单主键与版本。</param>
    [HttpPost]
    [ApiDescriptionSettings(Name = "Redo")]
    public async Task RedoAsync(BaseUpdateRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameWebShopOrder/redo");
        if (Repository.Context.Ado.Transaction != null)
            { throw new InvalidOperationException("Order delivery requires an independently committed claim."); }
        var ledgerId = await InMutationTransactionAsync(async () =>
        {
            var entity = await ParentApplicationMutation.RequireRowAsync<Entity.Business.Game.GameWebShopOrderEntity>(Repository.Context, input.Id);
            ParentSnapshots.Track(entity);
            await ParentApplicationMutation.ValidateAsync(Repository.Context, entity, applicationId);
            if (input.RowVersion.HasValue && input.RowVersion != entity.RowVersion)
                { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed); }

            if (entity.OrderStatus)
            {
                throw new Exception("已经补发过");
            }

            // 侧表 OrderId 即订单公开单号，应用内唯一索引保证至多一张订单；跨应用的订单不会被当前应用命中。
            var order = await Repository.Context.Queryable<Entity.Business.Game.GamePlayerOrderEntity>()
                               .FirstAsync(u => u.ApplicationId == applicationId && u.OrderId == entity.OrderId && u.IsDeleted == false)
                           ?? throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
            var ledger = await _intents.FindPurchaseAsync(applicationId, order.Id)
                         ?? throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
            return ledger.Id;
        });
        // 重做走账本页「重发」同一方法（重发语义）：结果不明的行被 70100004 拒绝，异常先于标记抛出，侧表行不会被标记为已受理。
        await _fulfillment.ResendRowAsync(ledgerId, applicationId, reconcileOnly: false);
        await InMutationTransactionAsync(async () =>
        {
            var entity = await ParentApplicationMutation.RequireRowAsync<Entity.Business.Game.GameWebShopOrderEntity>(Repository.Context, input.Id);
            await ParentApplicationMutation.ValidateAsync(Repository.Context, entity, applicationId);
            // 账本行已被接续（入账、作废或安排核对）即视为已补发；只有仍为未补发的失败单才标记。
            entity.OrderStatus = true;
            OperationsApplicationReferences.RequireSingleRow(await Repository.Context.Updateable(entity)
                .Where(row => row.Id == entity.Id && row.IsDeleted == false && row.OrderStatus == false)
                .IncludeVersionedColumns(row => new { row.OrderStatus }).ExecuteCommandWithOptLockAsync(true));
            return true;
        });
    }
}
#pragma warning restore CS8602, CS8629
