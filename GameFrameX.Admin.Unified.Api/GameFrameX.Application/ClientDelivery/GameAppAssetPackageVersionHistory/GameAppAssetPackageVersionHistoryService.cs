using GameFrameX.Application.ClientDelivery.GameAppAssetPackageVersionHistory.Dto;

namespace GameFrameX.Application.ClientDelivery.GameAppAssetPackageVersionHistory;

/// <summary>
/// 资源包版本历史查询。历史记录由版本操作产生。
/// </summary>
[ApiDescriptionSettings(ClientConst.GroupName, Order = 100)]
public class GameAppAssetPackageVersionHistoryService : GenericCrudService<Entity.Business.Game.Release.GameAppAssetPackageVersionHistoryEntity, AddGameAppAssetPackageVersionHistoryRequest, BaseUpdateRequest, GameAppAssetPackageVersionHistoryResponse, PageGameAppAssetPackageVersionHistoryRequest>
{
    public GameAppAssetPackageVersionHistoryService(SqlSugarRepository<Entity.Business.Game.Release.GameAppAssetPackageVersionHistoryEntity> repository) : base(repository)
    {
    }


    /// <summary>
    /// 构建分页查询条件
    /// </summary>
    protected override ISugarQueryable<GameAppAssetPackageVersionHistoryResponse> BuildPageQuery(PageGameAppAssetPackageVersionHistoryRequest input)
    {
        return Repository.AsQueryable()
                         .WhereIF(input.VersionId > 0, u => u.VersionId == input.VersionId)
                         .Select<GameAppAssetPackageVersionHistoryResponse>();
    }

    /// <summary>事实记录由来源流程维护，管理端禁止直接写入。</summary>
    [NonAction]
    public override Task<GameAppAssetPackageVersionHistoryResponse> AddAsync(AddGameAppAssetPackageVersionHistoryRequest input) => throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);

    /// <summary>事实记录由来源流程维护，管理端禁止直接写入。</summary>
    [NonAction]
    public override Task UpdateAsync(BaseUpdateRequest input) => throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);

    /// <summary>事实记录由来源流程维护，管理端禁止直接写入。</summary>
    [NonAction]
    public override Task DeleteAsync(BaseDeleteRequest input) => throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
}