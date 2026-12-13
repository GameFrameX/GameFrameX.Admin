using GameFrameX.Application.CommerceCenter.GameGoods.Dto;

#pragma warning disable CS8602, CS8604, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.CommerceCenter.GameGoods;

/// <summary>
/// 游戏资源服务
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 100)]
public class GameGoodsService
    : GenericCrudSelectService<Entity.Business.Game.GameGoodsEntity,
        AddGameGoodsEntityRequest, UpdateGameGoodsEntityRequest,
        GameGoodsResponse, PageGameGoodsEntityRequest>
{
    public GameGoodsService(SqlSugarRepository<Entity.Business.Game.GameGoodsEntity> repository)
        : base(repository)
    {
    }

    protected override async Task OnAddingAsync(AddGameGoodsEntityRequest input)
    {
        var applicationId = await GameFrameX.Application.GmCenter.OperationsApplicationReferences.ValidateAsync(Repository.Context,
            input.Adapt<Entity.Business.Game.GameGoodsEntity>(), "api/gameGoods/add");
        var exists = await Repository.IsAnyAsync(u => u.ConfigId == input.ConfigId && u.ApplicationId == applicationId);
        if (exists)
        {
            throw BusinessError.Oh(CommonErrorCode.RecordAlreadyExists);
        }
    }

    /// <summary>
    /// 更新前校验记录存在。
    /// </summary>
    protected override async Task OnUpdatingAsync(UpdateGameGoodsEntityRequest input)
    {
        await GameFrameX.Application.GmCenter.OperationsApplicationReferences.ValidateAsync(Repository.Context,
            input.Adapt<Entity.Business.Game.GameGoodsEntity>(), "api/gameGoods/update");
        var existing = await Repository.GetFirstAsync(u => u.Id == input.Id);
        if (existing == null)
        {
            throw BusinessError.Oh(CommonErrorCode.RecordNotFound);
        }
    }

    protected override ISugarQueryable<GameGoodsResponse> BuildPageQuery(PageGameGoodsEntityRequest input)
    {
        return Repository.AsQueryable()
                         .WhereIF(!string.IsNullOrWhiteSpace(input.SearchKey), u =>
                                      u.Name.Contains(input.SearchKey.Trim()))
                         .WhereIF(input.ConfigId > 0, u => u.ConfigId == input.ConfigId)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.Name), u => u.Name.Contains(input.Name.Trim()))
                         .Select<GameGoodsResponse>();
    }

    /// <summary>
    /// 获取物品选择列表（含分类信息）
    /// </summary>
    [HttpPost(CrudActionRoutes.SelectString)]
    [ApiDescriptionSettings(Name = "SelectString")]
    [DisplayName("查询商品选项")]
    public override async Task<List<BaseSelectPageStringResponse>> SelectStringAsync(BaseSelectPageRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameGoods/selectString");
        var query = await Repository.AsQueryable()
                                    .Where(g => g.ApplicationId == applicationId && g.IsDeleted == false)
                                    .WhereIF(!string.IsNullOrWhiteSpace(input.SearchKey), u =>
                                                 u.Name.Contains(input.SearchKey.Trim()))
                                    .LeftJoin<Entity.Business.Game.GameGoodsCatalogueEntity>((g, c) => g.ClassifyId == c.Id && c.ApplicationId == g.ApplicationId && c.IsDeleted == false)
                                    .Select((g, c) => new GameGoodsSelectPageStringResponse
                                    {
                                        Id = g.Id.ToString(),
                                        Value = g.Name,
                                        Label = g.Description,
                                        Star = g.Star,
                                        ClassifyId = g.ClassifyId,
                                        ClassifyIdName = c.Name,
                                    })
                                    .Take(Math.Min(input.PageSize > 0 ? input.PageSize : BaseSelectPageRequest.DefaultPageSize, BaseSelectPageRequest.MaxPageSize))
                                    .ToListAsync();

        return query.Cast<BaseSelectPageStringResponse>().ToList();
    }
}
#pragma warning restore CS8602, CS8604, CS8629