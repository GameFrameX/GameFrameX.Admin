using GameFrameX.Application.CommerceCenter.GameWebShop.Dto;

#pragma warning disable CS8602, CS8604, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.CommerceCenter.GameWebShop;

/// <summary>
/// 游戏角色服务
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 100)]
public class GameWebShopService : GenericCrudSelectService<Entity.Business.Game.GameWebShopEntity, AddGameWebShopEntityRequest, UpdateGameWebShopEntityRequest, GameWebShopResponse, PageGameWebShopEntityRequest>
{
    private readonly HttpClient _httpClient;

    /// <summary>
    /// 页面商城服务
    /// </summary>
    /// <param name="repository"></param>
    /// <param name="httpClient"></param>
    /// <returns></returns>
    public GameWebShopService(SqlSugarRepository<Entity.Business.Game.GameWebShopEntity> repository, HttpClient httpClient) : base(repository)
    {
        _httpClient = httpClient;
    }

    /// <summary>新增货架时完整校验奖励道具均属于目标应用。</summary>
    protected override async Task OnAddingAsync(AddGameWebShopEntityRequest input)
    {
        await GameFrameX.Application.GmCenter.OperationsApplicationReferences.ValidateAsync(Repository.Context,
            input.Adapt<Entity.Business.Game.GameWebShopEntity>(), "api/gameWebShop/add");
    }

    /// <summary>
    /// 构建分页查询条件
    /// </summary>
    protected override ISugarQueryable<GameWebShopResponse> BuildPageQuery(PageGameWebShopEntityRequest input)
    {
        return Repository.AsQueryable()
                         .WhereIF(!string.IsNullOrWhiteSpace(input.SearchKey), u =>
                                      u.Name.Contains(input.SearchKey.Trim())
                         )
                         .WhereIF(!string.IsNullOrWhiteSpace(input.Title), u => u.Name.Contains(input.Title.Trim()))
                         .Select<GameWebShopResponse>();
    }

    /// <summary>
    /// 更新前验证记录存在。
    /// </summary>
    protected override async Task OnUpdatingAsync(UpdateGameWebShopEntityRequest input)
    {
        await GameFrameX.Application.GmCenter.OperationsApplicationReferences.ValidateAsync(Repository.Context,
            input.Adapt<Entity.Business.Game.GameWebShopEntity>(), "api/gameWebShop/update");
        var existing = await Repository.GetFirstAsync(u => u.Id == input.Id);
        if (existing == null)
        {
            throw BusinessError.Oh(CommonErrorCode.RecordNotFound);
        }
    }
}
#pragma warning restore CS8602, CS8604, CS8629