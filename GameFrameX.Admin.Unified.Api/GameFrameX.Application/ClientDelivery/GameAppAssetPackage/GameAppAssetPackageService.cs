using GameFrameX.Core.Service.Application;
using GameFrameX.Application.ClientDelivery.GameAppAssetPackage.Dto;

namespace GameFrameX.Application.ClientDelivery.GameAppAssetPackage;

/// <summary>
/// 资源包服务
/// </summary>
[ApiDescriptionSettings(ClientConst.GroupName, Order = 100)]
public class GameAppAssetPackageService : GenericCrudSelectService<Entity.Business.Game.Resource.GameAppAssetPackageEntity, AddGameAppAssetPackageRequest, UpdateGameAppAssetPackageRequest, GameAppAssetPackageResponse, PageGameAppAssetPackageRequest>
{
    public GameAppAssetPackageService(SqlSugarRepository<Entity.Business.Game.Resource.GameAppAssetPackageEntity> repository) : base(repository)
    {
    }

    /// <summary>
    /// 构建分页查询条件
    /// </summary>
    protected override ISugarQueryable<GameAppAssetPackageResponse> BuildPageQuery(PageGameAppAssetPackageRequest input)
    {
        var name = input.Name?.Trim() ?? string.Empty;
        return Repository.AsQueryable()
                                                  .WhereIF(!string.IsNullOrEmpty(name), u => u.Name.Contains(name))
                         .Select<GameAppAssetPackageResponse>();
    }

    /// <summary>
    /// 获取主库中的资源包选择器列表。
    /// </summary>
    [HttpPost(CrudActionRoutes.Select)]
    [DisplayName("查询资源包选项")]
    public override async Task<List<BaseSelectPageResponse>> SelectAsync(BaseSelectPageRequest input)
    {
        var applicationId = await ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameAppAssetPackage/select");
        var searchKey = input.SearchKey?.Trim() ?? string.Empty;
        var pageSize = Math.Min(input.PageSize > 0 ? input.PageSize : BaseSelectPageRequest.DefaultPageSize, BaseSelectPageRequest.MaxPageSize);
        var query = await Repository.AsQueryable()
                                    .Where(u => u.ApplicationId == applicationId)
                                    .Where(u => u.IsDeleted == false)
                                    .WhereIF(!string.IsNullOrWhiteSpace(searchKey), u =>
                                                 (u.Name ?? string.Empty).Contains(searchKey))
                                    .OrderBy(u => u.CreatedTime)
                                    .Take(pageSize)
                                    .ToListAsync();
        return query.Select(ts => new BaseSelectPageResponse { Id = ts.Id, Value = ts.Name, Label = ts.Description, }).ToList();
    }

    /// <summary>
    /// 新增前校验当前应用未软删资源包的名称唯一。
    /// </summary>
    protected override async Task OnAddingAsync(AddGameAppAssetPackageRequest input)
    {
        await CheckPackageNameUniqueAsync(input.Name);
    }

    /// <summary>
    /// 更新前校验记录归属，并验证本应用未软删资源包的名称唯一。
    /// </summary>
    protected override async Task OnUpdatingAsync(UpdateGameAppAssetPackageRequest input)
    {
        var existing = await Repository.GetFirstAsync(u => u.Id == input.Id);
        if (existing == null)
        {
            throw BusinessError.Oh(CommonErrorCode.RecordNotFound);
        }

        await CheckPackageNameUniqueAsync(input.Name, input.Id);
    }

    private async Task CheckPackageNameUniqueAsync(string name, long? excludeId = null)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context,
            excludeId.HasValue ? "api/gameAppAssetPackage/update" : "api/gameAppAssetPackage/add");
        var normalized = name?.Trim() ?? string.Empty;
        var query = Repository.AsQueryable().ClearFilter().Where(u => u.ApplicationId == applicationId && u.IsDeleted == false && u.Name == normalized);
        if (excludeId.HasValue)
        {
            var id = excludeId.Value;
            query = query.Where(u => u.Id != id);
        }

        var exists = await query.AnyAsync();
        if (exists)
        {
            throw BusinessError.Oh(CommonErrorCode.RecordAlreadyExists);
        }
    }
}