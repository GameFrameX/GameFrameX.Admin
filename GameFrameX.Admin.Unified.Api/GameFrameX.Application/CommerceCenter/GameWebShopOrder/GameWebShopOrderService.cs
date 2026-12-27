using GameFrameX.Application.ServerCenter;
using GameFrameX.Application.NoticeCenter.GameMail.Dto;
using GameFrameX.Application.CommerceCenter.GameWebShopOrder.Dto;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.System;
using GameFrameX.Foundation.Http.Extension;
using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Foundation.Json;

#pragma warning disable CS8602, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.CommerceCenter.GameWebShopOrder;

/// <summary>
/// 页面商城订单
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 100)]
public class GameWebShopOrderService : GenericCrudSelectService<Entity.Business.Game.GameWebShopOrderEntity, AddGameWebShopOrderEntityRequest, UpdateGameWebShopOrderEntityRequest, GameWebShopOrderResponse, PageGameWebShopOrderEntityRequest>
{
    private readonly SqlSugarRepository<SystemConfigEntity> _configService;
    private readonly SqlSugarRepository<Entity.Business.Game.GameWebShopEntity> _webShopService;
    private readonly SqlSugarRepository<Entity.Business.Game.GameAreaEntity> _gameAreaService;
    private readonly HttpClient _httpClient;

    /// <summary>
    /// 页面商城订单订单失败
    /// </summary>
    /// <param name="repository"></param>
    /// <param name="configService">系统参数</param>
    /// <param name="webShopService"></param>
    /// <param name="gameAreaService">区服信息</param>
    /// <param name="httpClient"></param>
    /// <returns></returns>
    public GameWebShopOrderService(
        SqlSugarRepository<Entity.Business.Game.GameWebShopOrderEntity> repository,
        SqlSugarRepository<SystemConfigEntity> configService,
        SqlSugarRepository<Entity.Business.Game.GameWebShopEntity> webShopService,
        SqlSugarRepository<Entity.Business.Game.GameAreaEntity> gameAreaService,
        HttpClient httpClient) : base(repository)
    {
        _configService = configService;
        _webShopService = webShopService;
        _gameAreaService = gameAreaService;
        _httpClient = httpClient;
    }

    /// <summary>
    /// 商城订单由可信客户端下单和支付回调链路产生，禁止管理后台直接创建。
    /// </summary>
    protected override Task OnAddingAsync(AddGameWebShopOrderEntityRequest input)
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
    /// 补发仅依据事务内读取并在提交前以版本条件确认的原订单及本应用父链构造请求；先提交操作占位，再请求远端，结果未知保留待核对且不自动重发。
    /// </summary>
    /// <param name="input"></param>
    [HttpPost]
    [ApiDescriptionSettings(Name = "Redo")]
    public async Task RedoAsync(BaseUpdateRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameWebShopOrder/redo");
        if (Repository.Context.Ado.Transaction != null)
            { throw new InvalidOperationException("Order delivery requires an independently committed claim."); }
        var prepared = await InMutationTransactionAsync(async () =>
        {
        var entity = await ParentApplicationMutation.RequireRowAsync<Entity.Business.Game.GameWebShopOrderEntity>(Repository.Context, input.Id);
        ParentSnapshots.Track(entity);
        await ParentApplicationMutation.ValidateAsync(Repository.Context, entity, applicationId);
        if (input.RowVersion.HasValue && input.RowVersion != entity.RowVersion)
            { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, new { message = "记录版本已变化" }); }

        if (entity.OrderStatus)
        {
            throw new Exception("已经补发过");
        }

        //获取服务器信息
        var gameAreaEntity = await _gameAreaService.GetFirstAsync(u => u.Id == entity.AreaId && u.IsDeleted == false && u.ApplicationId == applicationId)
                            ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        var role = await Repository.Context.Queryable<Entity.Business.Game.GameRoleEntity>()
            .FirstAsync(u => u.Id == entity.RoleId && u.AreaId == entity.AreaId && u.IsDeleted == false)
            ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        if (gameAreaEntity.ServerStatus != GameServerStatus.Online)
        {
            throw new Exception("服务器不在线");
        }

        //查询商品
        var shop = await _webShopService.GetFirstAsync(u => u.Id == entity.GameShopId && u.ApplicationId == applicationId && u.IsDeleted == false)
                   ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        var list = JsonHelper.Deserialize<List<GamePropItem>>(shop.ItemJson);

        // 批量预加载所有商品，避免 N+1 查询
        var goodsIds = list.Select(p => p.Id).Distinct().ToList();
        var goodsDict = (await Repository.AsSugarClient()
                                         .Queryable<Entity.Business.Game.GameGoodsEntity>()
                                         .Where(m => goodsIds.Contains(m.Id) && m.ApplicationId == applicationId && m.IsDeleted == false)
                                         .ToListAsync())
            .ToDictionary(m => m.Id);
        if (goodsDict.Count != goodsIds.Count)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }
        foreach (var goodsId in goodsIds.OrderBy(id => id))
        {
            var good = await ParentApplicationMutation.RequireRowAsync<Entity.Business.Game.GameGoodsEntity>(Repository.Context, goodsId);
            ParentSnapshots.Track(good);
            GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireSameApplication(applicationId, good.ApplicationId);
            goodsDict[goodsId] = good;
        }

        var newList = new List<GamePropItem>();
        foreach (var propertyItem in list)
        {
            if (goodsDict.TryGetValue(propertyItem.Id, out var gameGoodsEntity))
            {
                propertyItem.Id = gameGoodsEntity.ConfigId;
                newList.Add(propertyItem);
            }
        }

        //获取邮件的标题
        var reqPostMailRequest = new PostMailRequest
        {
            Roles = new List<long>
            {
                entity.RoleId,
            },
            Title = (await _configService.GetFirstAsync(g => g.Code == "web_shop_title"))?.Value ?? string.Empty,
            SubTitle = (await _configService.GetFirstAsync(g => g.Code == "web_shop_sub_title"))?.Value ?? string.Empty,
            Content = (await _configService.GetFirstAsync(g => g.Code == "web_shop_content"))?.Value ?? string.Empty,
            PostType = false,
            ExpirationTime = TimerHelper.UnixTimeSeconds() + 30 * 24 * 60 * 60,
            Items = newList,
            IsTranslate = true,
        };
        var address = GameServerEndpointUrlBuilder.Build(gameAreaEntity, GameServerEndpointKindEnum.Fulfillment, "post_mail");
        var operation = await GameFrameX.Application.GmCenter.OperationsParentMutation.ClaimAsync(Repository.Context,
            applicationId, entity.Id, "api/gameWebShopOrder/redo", new { Order = entity, Request = reqPostMailRequest }, once: true);
        return new PreparedWebShopOrderRedo(entity, address, reqPostMailRequest, operation);
        });
        var content = await _httpClient.PostJsonToStringAsync(prepared.Address, prepared.Request);
        var resultData = content.ToHttpJsonResult<PostMailResponse>();
        if (resultData.IsSuccess)
        {
            await InMutationTransactionAsync(async () =>
            {
                var entity = await ParentApplicationMutation.RequireRowAsync<Entity.Business.Game.GameWebShopOrderEntity>(Repository.Context, prepared.Entity.Id);
                await ParentApplicationMutation.ValidateAsync(Repository.Context, entity, applicationId);
                if (entity.AreaId != prepared.Entity.AreaId || entity.RowVersion != prepared.Entity.RowVersion)
                    { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, new { message = "发货结果待核对，原记录已变化" }); }
                entity.OrderStatus = true;
                GameFrameX.Application.GmCenter.OperationsApplicationReferences.RequireSingleRow(await Repository.Context.Updateable(entity)
                    .Where(row => row.Id == entity.Id && row.IsDeleted == false && row.OrderStatus == false)
                    .UpdateColumns(row => new { row.OrderStatus }).ExecuteCommandWithOptLockAsync(true));
                await GameFrameX.Application.GmCenter.OperationsParentMutation.CompleteAsync(Repository.Context, prepared.Operation);
                return true;
            });
        }
        else
        {
            throw new Exception("邮件发送未获成功确认，结果待核对，禁止自动重试");
        }
    }

    /// <summary>
    /// 网页商城订单补发准备结果（事务内锁定并占位后的不可变上下文，避免匿名元组）。
    /// </summary>
    private sealed class PreparedWebShopOrderRedo
    {
        public PreparedWebShopOrderRedo(
            Entity.Business.Game.GameWebShopOrderEntity entity,
            string address,
            PostMailRequest request,
            Entity.Business.Game.OperationsParentMutationEntity operation)
        {
            Entity = entity;
            Address = address;
            Request = request;
            Operation = operation;
        }

        public Entity.Business.Game.GameWebShopOrderEntity Entity { get; }
        public string Address { get; }
        public PostMailRequest Request { get; }
        public Entity.Business.Game.OperationsParentMutationEntity Operation { get; }
    }
}
#pragma warning restore CS8602, CS8629