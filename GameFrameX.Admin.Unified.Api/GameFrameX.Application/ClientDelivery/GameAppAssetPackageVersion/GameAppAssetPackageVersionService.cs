using GameFrameX.Core.Service.Application;
using GameFrameX.Application.ClientDelivery.AppScope;
using GameFrameX.Application.ClientDelivery.GameAppAssetPackageVersion.Dto;
using GameFrameX.Application.ClientDelivery.GameAppAssetPackageVersionHistory.Dto;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Business.Game.Resource;


namespace GameFrameX.Application.ClientDelivery.GameAppAssetPackageVersion;

/// <summary>
/// 资源包版本服务
/// </summary>
[ApiDescriptionSettings(ClientConst.GroupName, Order = 100)]
public class GameAppAssetPackageVersionService : GenericCrudService<Entity.Business.Game.Release.GameAppAssetPackageVersionEntity, AddGameAppAssetPackageVersionRequest, UpdateGameAppAssetPackageVersionRequest, GameAppAssetPackageVersionResponse, PageGameAppAssetPackageVersionRequest>
{
    protected readonly SqlSugarRepository<Entity.Business.Game.Release.GameAppAssetPackageVersionHistoryEntity> RepositoryAssetPackageVersionHistory;
    private readonly SqlSugarRepository<GameAppPackageEntity> _packageRepository;
    private readonly SqlSugarRepository<GameAppAssetPackageEntity> _assetPackageRepository;

    public GameAppAssetPackageVersionService(
        SqlSugarRepository<Entity.Business.Game.Release.GameAppAssetPackageVersionEntity> service,
        SqlSugarRepository<Entity.Business.Game.Release.GameAppAssetPackageVersionHistoryEntity> rep2,
        SqlSugarRepository<GameAppPackageEntity> packageRepository,
        SqlSugarRepository<GameAppAssetPackageEntity> assetPackageRepository) : base(service)
    {
        RepositoryAssetPackageVersionHistory = rep2;
        _packageRepository = packageRepository;
        _assetPackageRepository = assetPackageRepository;
    }

    /// <summary>
    /// 构建分页查询条件
    /// </summary>
    protected override ISugarQueryable<GameAppAssetPackageVersionResponse> BuildPageQuery(PageGameAppAssetPackageVersionRequest input)
    {
        var channel = input.Channel?.Trim() ?? string.Empty;
        var platform = input.Platform?.Trim() ?? string.Empty;
        var appVersion = input.AppVersion?.Trim() ?? string.Empty;
        var package = input.Package?.Trim() ?? string.Empty;
        var language = input.Language?.Trim() ?? string.Empty;
        var assetPackageName = input.AssetPackageName?.Trim() ?? string.Empty;
        return Repository.AsQueryable()
                         .WhereIF(!string.IsNullOrEmpty(channel), u => (u.Channel ?? string.Empty).Contains(channel))
                         .WhereIF(!string.IsNullOrEmpty(platform), u => (u.Platform ?? string.Empty).Contains(platform))
                         .WhereIF(!string.IsNullOrEmpty(appVersion), u => (u.AppVersion ?? string.Empty).Contains(appVersion))
                         .WhereIF(!string.IsNullOrEmpty(package), u => u.Package == package)
                         .WhereIF(!string.IsNullOrEmpty(language), u => (u.Language ?? string.Empty).Contains(language))
                         .WhereIF(!string.IsNullOrEmpty(assetPackageName), u => (u.AssetPackageName ?? string.Empty).Contains(assetPackageName))

                         .Select<GameAppAssetPackageVersionResponse>();
    }

    /// <summary>
    /// 新增前：校验包名属于主库中启用分包或为 default
    /// </summary>
    protected override async Task OnAddingAsync(AddGameAppAssetPackageVersionRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameAppAssetPackageVersion/add");
        await ValidateReferencesAsync(applicationId, input.Package, input.AssetPackageName, input.DeviceGroupId);
        await CheckAssetPackageVersionUniqueAsync(input.Channel, input.Platform, input.AppVersion, input.Package, input.Language, input.AssetPackageName);
    }

    /// <summary>更新只接受本应用的分包、资源定义和设备分组，写入前完成全部关联校验。</summary>
    protected override async Task OnUpdatingAsync(UpdateGameAppAssetPackageVersionRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameAppAssetPackageVersion/update");
        var existing = await Repository.AsQueryable().ClearFilter()
            .FirstAsync(item => item.Id == input.Id && item.IsDeleted == false);
        ApplicationMutationGuard.RequireSameApplication(applicationId, existing?.ApplicationId);
        await ValidateReferencesAsync(applicationId, existing!.Package, existing.AssetPackageName, input.DeviceGroupId);
    }

    /// <summary>默认分包仅在已授权应用内兜底；非默认关联必须属于同一应用。</summary>
    private async Task ValidateReferencesAsync(long applicationId, string? package, string? assetPackageName, long deviceGroupId)
    {
        await PackageScopeValidator.ValidateAsync(package, _packageRepository.AsQueryable().Where(u => u.ApplicationId == applicationId));
        await AssetPackageScopeValidator.ValidateAsync(assetPackageName, _assetPackageRepository.AsQueryable().Where(u => u.ApplicationId == applicationId));
        if (deviceGroupId > 0 && !await Repository.Context.Queryable<GameFrameX.Entity.Business.Device.GameAppDeviceGroupEntity>()
            .AnyAsync(group => group.Id == deviceGroupId && group.ApplicationId == applicationId && group.IsDeleted == false))
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }
    }

    /// <summary>
    /// 获取当前分包下可选的资源版本列表。
    /// </summary>
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    [HttpPost(CrudActionRoutes.Select)]
    [ApiDescriptionSettings(Name = "Select")]
    [DisplayName("查询资源包版本选项")]
    public async Task<List<BaseSelectPageResponse>> SelectAsync(PageGameAppAssetPackageVersionSelectRequest input)
    {
        var applicationId = await ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameAppAssetPackageVersion/select");
        if (input.AppPackageId is null or <= 0)
        {
            return new List<BaseSelectPageResponse>();
        }

        var package = await _packageRepository.AsQueryable()
                                              .Where(u => u.ApplicationId == applicationId && u.IsDeleted == false)
                                              .Where(u => u.Id == input.AppPackageId.Value)
                                              .Select(u => new { u.Id, u.PackageName, })
                                              .FirstAsync();
        if (package == null)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        var searchKey = input.SearchKey?.Trim() ?? string.Empty;
        var versions = await Repository.AsQueryable()
                                       // 同名分包可属于不同应用，版本字典必须同时限定权威应用。
                                       .Where(u => u.ApplicationId == applicationId && u.IsDeleted == false)
                                       .Where(u => u.Package == package.PackageName)
                                       .WhereIF(!string.IsNullOrWhiteSpace(searchKey), u =>
                                                    (u.ResourceVersion ?? string.Empty).Contains(searchKey)
                                                    || (u.Description ?? string.Empty).Contains(searchKey))
                                       .OrderByDescending(u => u.CreatedTime)
                                       .OrderByDescending(u => u.Id)
                                       .Take(100)
                                       .Select(u => new
                                       {
                                           u.Id,
                                           u.ResourceVersion,
                                       })
                                       .ToListAsync();

        var list = new List<BaseSelectPageResponse>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in versions)
        {
            var version = item.ResourceVersion?.Trim() ?? string.Empty;
            if (version.Length == 0 || !seen.Add(version))
            {
                continue;
            }

            list.Add(new BaseSelectPageResponse
            {
                Id = item.Id,
                Value = version,
                Label = version,
            });
        }

        return list;
    }

    private async Task CheckAssetPackageVersionUniqueAsync(string? channel, string? platform, string? appVersion, string? package, string? language, string? assetPackageName)
    {
        var normalizedChannel = channel?.Trim() ?? string.Empty;
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameAppAssetPackageVersion/add");
        var normalizedPlatform = platform?.Trim() ?? string.Empty;
        var normalizedAppVersion = appVersion?.Trim() ?? string.Empty;
        var normalizedPackage = package?.Trim() ?? string.Empty;
        var normalizedLanguage = language?.Trim() ?? string.Empty;
        var normalizedAssetPackageName = assetPackageName?.Trim() ?? string.Empty;
        var exists = await Repository.AsQueryable().ClearFilter().Where(u => u.IsDeleted == false)
                                     .Where(u => u.ApplicationId == applicationId)
                                     .Where(u => u.Channel == normalizedChannel
                                                 && u.Platform == normalizedPlatform
                                                 && u.AppVersion == normalizedAppVersion
                                                 && u.Package == normalizedPackage
                                                 && u.Language == normalizedLanguage
                                                 && u.AssetPackageName == normalizedAssetPackageName)
                                     .AnyAsync();
        if (exists)
        {
            throw BusinessError.Oh(CommonErrorCode.RecordAlreadyExists);
        }
    }

    /// <summary>
    /// 新增后自动插入版本历史记录
    /// </summary>
    protected override async Task OnAddedAsync(AddGameAppAssetPackageVersionRequest input, Entity.Business.Game.Release.GameAppAssetPackageVersionEntity entity)
    {
        var historyInput = new AddGameAppAssetPackageVersionHistoryRequest();
        var historyEntity = historyInput.Adapt<Entity.Business.Game.Release.GameAppAssetPackageVersionHistoryEntity>();
        historyEntity.CreatedTime = entity.CreatedTime;
        historyEntity.CreatedId = entity.CreatedId;
        historyEntity.CreatedName = entity.CreatedName;
        historyEntity.ResourceVersion = input.ResourceVersion;
        historyEntity.OldVersion = string.Empty;
        historyEntity.VersionId = entity.Id;
        await RepositoryAssetPackageVersionHistory.InsertAsync(historyEntity);
    }

    /// <summary>
    /// 更新后自动插入版本历史记录（仅当版本号变化时）
    /// </summary>
    protected override async Task OnUpdatedAsync(UpdateGameAppAssetPackageVersionRequest input, Entity.Business.Game.Release.GameAppAssetPackageVersionEntity before, Entity.Business.Game.Release.GameAppAssetPackageVersionEntity after)
    {
        if (input.ResourceVersion == before.ResourceVersion)
        {
            return;
        }

        var historyInput = new AddGameAppAssetPackageVersionHistoryRequest();
        var entity = historyInput.Adapt<Entity.Business.Game.Release.GameAppAssetPackageVersionHistoryEntity>();
        entity.CreatedTime = after.CreatedTime;
        entity.CreatedId = after.CreatedId;
        entity.CreatedName = after.CreatedName;
        entity.ResourceVersion = input.ResourceVersion;
        entity.OldVersion = before.ResourceVersion;
        entity.VersionId = input.Id;
        await RepositoryAssetPackageVersionHistory.InsertAsync(entity);
    }

    /// <summary>
    /// 回退资源包版本
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ApiDescriptionSettings(Name = "Return")]
    // C368：方法名与基类 CRUD UpdateAsync 同名构成双路由重载（update/return），MenuSeedRouteName.Of 按方法名
    // 推导无法消歧；按语义（回退）改名，路由经 Name="Return" 保持 api/.../return 不变。
    public async Task ReturnAsync(GameAppAssetPackageVersionReturnByIdRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameAppAssetPackageVersion/return");
        var gameAppAssetPackageVersion = await Repository.GetByIdAsync(input.Id);
        ApplicationMutationGuard.RequireSameApplication(applicationId, gameAppAssetPackageVersion?.ApplicationId);
        if (gameAppAssetPackageVersion == null)
        {
            return;
        }

        //查询资源包
        var repositoryAssetPackageVersionHistory = await RepositoryAssetPackageVersionHistory.GetByIdAsync(input.ResourceVersionHistoryId);
        if (repositoryAssetPackageVersionHistory == null || repositoryAssetPackageVersionHistory.VersionId != input.Id)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }
        if (string.IsNullOrWhiteSpace(repositoryAssetPackageVersionHistory.OldVersion))
        {
            return;
        }

        var version = gameAppAssetPackageVersion.ResourceVersion;
        gameAppAssetPackageVersion.ResourceVersion = repositoryAssetPackageVersionHistory.OldVersion;
        gameAppAssetPackageVersion.RowVersion = input.RowVersion;

        var result = await Repository.Context.UpdateWithOptimisticLockAsync(gameAppAssetPackageVersion);
        if (result == 0)
        {
            return;
        }

        var historyInput = new AddGameAppAssetPackageVersionHistoryRequest();
        var entity = historyInput.Adapt<Entity.Business.Game.Release.GameAppAssetPackageVersionHistoryEntity>();
        entity.VersionId = input.Id;
        entity.CreatedId = repositoryAssetPackageVersionHistory.CreatedId;
        entity.CreatedName = repositoryAssetPackageVersionHistory.CreatedName;
        entity.ResourceVersion = repositoryAssetPackageVersionHistory.OldVersion;
        entity.OldVersion = version;

        await RepositoryAssetPackageVersionHistory.InsertAsync(entity);
    }
}