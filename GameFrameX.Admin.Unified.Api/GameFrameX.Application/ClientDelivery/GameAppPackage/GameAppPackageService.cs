using GameFrameX.Core.Enum.Errors;
using GameFrameX.Core.Service.Application;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Application.ClientDelivery.GameAppPackage.Dto;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.System;

#pragma warning disable CS8602, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.ClientDelivery.GameAppPackage;

/// <summary>
/// 游戏应用分包管理服务
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 101)]
public class GameAppPackageService
    : GenericCrudSelectService<GameAppPackageEntity,
        AddGameAppPackageRequest, UpdateGameAppPackageRequest,
        GameAppPackageResponse, PageGameAppPackageRequest>
{
    private readonly SqlSugarRepository<GlobalPlatformEntity> _globalPlatformRepository;
    private readonly SqlSugarRepository<GlobalChannelDefinitionEntity> _globalChannelDefinitionRepository;
    private readonly SqlSugarRepository<ChannelDefinitionEntity> _channelDefinitionRepository;

    public GameAppPackageService(
        SqlSugarRepository<GameAppPackageEntity> repository,
        SqlSugarRepository<GlobalPlatformEntity> globalPlatformRepository,
        SqlSugarRepository<GlobalChannelDefinitionEntity> globalChannelDefinitionRepository,
        SqlSugarRepository<ChannelDefinitionEntity> channelDefinitionRepository)
        : base(repository)
    {
        _globalPlatformRepository = globalPlatformRepository;
        _globalChannelDefinitionRepository = globalChannelDefinitionRepository;
        _channelDefinitionRepository = channelDefinitionRepository;
    }

    protected override ISugarQueryable<GameAppPackageResponse> BuildPageQuery(PageGameAppPackageRequest input)
    {
        return Repository.AsQueryable()
                         .Filter(null, true)
                         .Where(u => u.IsDeleted == false)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.Name), u => u.Name.Contains(input.Name.Trim()))
                         .WhereIF(!string.IsNullOrWhiteSpace(input.PackageName), u => u.PackageName.Contains(input.PackageName.Trim()))
                         .WhereIF(!string.IsNullOrWhiteSpace(input.PackageVersion), u => u.PackageVersion.Contains(input.PackageVersion.Trim()))
                         .WhereIF(input.IsEnabled.HasValue, u => u.IsEnabled == input.IsEnabled)
                         .Select(u => new GameAppPackageResponse
                         {
                             Id = u.Id,
                             Name = u.Name,
                             PackageName = u.PackageName,
                             PlatformCode = u.PlatformCode,
                             PlatformName = u.PlatformName,
                             ChannelId = u.ChannelId,
                             ChannelCode = u.ChannelCode,
                             ChannelName = u.ChannelName,
                             ParentPackageId = u.ParentPackageId,
                             PackageKind = u.PackageKind,
                             PlatformInheritanceMode = u.PlatformInheritanceMode,
                             PackageVersion = u.PackageVersion,
                             IsDefault = u.IsDefault,
                             IsEnabled = u.IsEnabled,
                             CreatedTime = u.CreatedTime,
#pragma warning disable CS8601 // u.CreatedName 来自实体（string?），DTO CreatedName 字段在 DB 实际允许 null；下游序列化容忍 null
                             CreatedName = u.CreatedName,
#pragma warning restore CS8601
                             UpdateTime = u.UpdateTime ?? 0,
#pragma warning disable CS8601 // u.UpdatedName 来自实体（string?），DTO UpdatedName 字段在 DB 实际允许 null；下游序列化容忍 null
                             UpdatedName = u.UpdatedName,
#pragma warning restore CS8601
                             RowVersion = u.RowVersion ?? 0,
                             Remark = u.Remark,
                         });
    }

    /// <summary>
    /// 获取分包选择器列表。
    /// </summary>
    [HttpPost(CrudActionRoutes.Select)]
    [ApiDescriptionSettings(Name = "Select")]
    [DisplayName("查询应用包选项")]
    public override async Task<List<BaseSelectPageResponse>> SelectAsync(BaseSelectPageRequest input)
    {
        var applicationId = await ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameAppPackage/select");
        var searchKey = input.SearchKey?.Trim() ?? string.Empty;
        var pageSize = Math.Min(input.PageSize > 0 ? input.PageSize : BaseSelectPageRequest.DefaultPageSize, BaseSelectPageRequest.MaxPageSize);
        var packages = await Repository.AsQueryable()
                                       .Where(u => u.ApplicationId == applicationId && u.IsDeleted == false)
                                       .Where(u => u.IsEnabled != false)
                                       .WhereIF(!string.IsNullOrWhiteSpace(searchKey), u =>
                                                    u.Name.Contains(searchKey) ||
                                                    u.PackageName.Contains(searchKey) ||
                                                    u.PackageVersion.Contains(searchKey))
                                       .OrderByDescending(u => u.IsDefault)
                                       .OrderBy(u => u.CreatedTime)
                                       .Take(pageSize)
                                       .Select(u => new
                                       {
                                           u.Id,
                                           u.Name,
                                           u.PackageName,
                                           u.PackageVersion,
                                       })
                                       .ToListAsync();

        return packages.Select(u => new BaseSelectPageResponse
                       {
                           Id = u.Id,
                           Value = u.Name,
                           Label = FormatPackageLabel(u.PackageName, u.PackageVersion),
                       })
                       .ToList();
    }

    /// <summary>
    /// 新增分包
    /// </summary>
    [DisplayName("新增应用包")]
    public override async Task<GameAppPackageResponse> AddAsync(AddGameAppPackageRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameAppPackage/add");
        var entity = input.Adapt<GameAppPackageEntity>();
        entity.ApplicationId = applicationId;
        await WritePackagesAsync(applicationId, async () =>
        {
            await ValidateParentPackageAsync(input.ParentPackageId, input.PackageKind);
            var channel = await ValidatePackageAsync(input.PackageName, input.PlatformCode, input.ChannelId);
            NormalizePackageKind(entity);
            await ValidatePaymentModeAsync(entity);
            FillChannel(entity, channel);
            await FillSnapshotsAsync(entity);
            entity.IsEnabled = true;
            if (entity.IsDefault) { await ClearOtherDefaultsAsync(entity.Id, applicationId); }
            await Repository.AsInsertable(entity).ExecuteCommandAsync();
        });

        var output = entity.Adapt<GameAppPackageResponse>();
        return output;
    }

    /// <summary>
    /// 更新分包
    /// </summary>
    [DisplayName("更新应用包")]
    public override async Task UpdateAsync(UpdateGameAppPackageRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameAppPackage/update");
        await WritePackagesAsync(applicationId, async () =>
        {
            var existing = await Repository.AsQueryable().Filter(null, true).FirstAsync(u => u.Id == input.Id && u.IsDeleted == false);
            ApplicationMutationGuard.RequireSameApplication(applicationId, existing?.ApplicationId);
            await ApplyImmutableFieldsAsync(input);
            await ValidateParentPackageAsync(input.ParentPackageId, input.PackageKind, input.Id);
            var channel = await ValidatePackageAsync(input.PackageName, input.PlatformCode, input.ChannelId, input.Id);

            var entity = input.Adapt<GameAppPackageEntity>();
            entity.ApplicationId = applicationId;
            NormalizePackageKind(entity);
            if (input.RetireOwnPaymentConfigs)
            {
                if (entity.PlatformInheritanceMode != InheritanceModeEnum.Inherit)
                    { throw BusinessError.Oh(PaymentErrorCode.PaymentInheritRejected); }
                await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gamePaymentConfig/delete");
                await GamePaymentConfig.PaymentConfigRetirement.RetireAsync(Repository.Context, applicationId, input.Id, null, null);
            }
            await ValidatePaymentModeAsync(entity);
            FillChannel(entity, channel);
            await FillSnapshotsAsync(entity);
            if (input.IsDefault) { await ClearOtherDefaultsAsync(input.Id, applicationId); }
            await Repository.AsUpdateable(entity)
                .IgnoreColumns(u => new { u.CreatedTime, u.CreatedId, u.CreatedName, })
                .IgnoreColumns(true)
                .ExecuteCommandWithOptLockAsync(true);
        });
    }

    /// <summary>
    /// 获取主库启用分包列表
    /// </summary>
    [HttpGet]
    [ApiDescriptionSettings(Name = "List")]
    public async Task<List<GameAppPackageListResponse>> ListAsync()
    {
        var applicationId = await ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameAppPackage/list", "GET");
        return await Repository.AsQueryable()
                               .Where(u => u.ApplicationId == applicationId && u.IsDeleted == false)
                               .Where(u => u.IsEnabled != false)
                               .OrderByDescending(u => u.IsDefault)
                               .OrderBy(u => u.CreatedTime)
                               .Select(u => new GameAppPackageListResponse
                               {
                                   Id = u.Id,
                                   Name = u.Name,
                                   PackageName = u.PackageName,
                                   PackageVersion = u.PackageVersion,
                                   ParentPackageId = u.ParentPackageId,
                                   PlatformInheritanceMode = u.PlatformInheritanceMode,
                                   IsDefault = u.IsDefault,
                               })
                               .ToListAsync();
    }

    /// <summary>
    /// 启用或停用分包
    /// </summary>
    [HttpPost]
    [ApiDescriptionSettings(Name = "SetStatus")]
    public async Task SetStatusAsync(SetGameAppPackageStatusRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameAppPackage/setStatus");
        await WritePackagesAsync(applicationId, async () =>
        {
            var entity = await Repository.AsQueryable()
                                         .Filter(null, true)
                                         .Where(u => u.IsDeleted == false)
                                         .FirstAsync(u => u.Id == input.Id) ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
            ApplicationMutationGuard.RequireSameApplication(applicationId, entity.ApplicationId);
            if (!input.IsEnabled) { await RejectInheritedChildrenAsync(entity.Id); }
            entity.IsEnabled = input.IsEnabled;
            if (!input.IsEnabled)
            {
                entity.IsDefault = false;
            }

            await Repository.AsUpdateable(entity).UpdateColumns(u => new { u.IsEnabled, u.IsDefault, }).ExecuteCommandAsync();
        });
    }

    /// <summary>
    /// 设置默认分包
    /// </summary>
    [HttpPost]
    [ApiDescriptionSettings(Name = "SetDefault")]
    public async Task SetDefaultAsync(BaseIdRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameAppPackage/setDefault");
        await WritePackagesAsync(applicationId, async () =>
        {
            var entity = await Repository.GetFirstAsync(u => u.Id == input.Id && u.IsDeleted == false) ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
            ApplicationMutationGuard.RequireSameApplication(applicationId, entity.ApplicationId);
            if (entity.IsEnabled == false)
            {
                throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, "停用分包不能设为默认");
            }

            await ClearOtherDefaultsAsync(entity.Id, applicationId);
            entity.IsDefault = true;
            await Repository.AsUpdateable(entity).UpdateColumns(u => u.IsDefault).ExecuteCommandAsync();
        });
    }

    /// <summary>
    /// 删除分包
    /// </summary>
    [DisplayName("删除应用包")]
    public override async Task DeleteAsync(BaseDeleteRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameAppPackage/delete");
        await WritePackagesAsync(applicationId, async () =>
        {
            var entity = await Repository.GetFirstAsync(u => u.Id == input.Id && u.IsDeleted == false) ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
            ApplicationMutationGuard.RequireSameApplication(applicationId, entity.ApplicationId);
            entity.IsDefault = false;
            await Repository.AsUpdateable(entity).UpdateColumns(u => u.IsDefault).ExecuteCommandAsync();
            await RejectInheritedChildrenAsync(entity.Id);
            await Repository.FakeDeleteAsync(entity);
        });
    }

    /// <summary>包名在本应用未软删记录内唯一；停用不释放名称，业务渠道必须属于同一应用。</summary>
    private async Task<GameFrameX.Entity.System.ChannelDefinition> ValidatePackageAsync(string packageName, string platformCode, long channelId, long? excludeId = null)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context,
            excludeId.HasValue ? "api/gameAppPackage/update" : "api/gameAppPackage/add");
        var exists = excludeId.HasValue
                         ? await Repository.AsQueryable().ClearFilter().AnyAsync(u => u.ApplicationId == applicationId && u.IsDeleted == false && u.PackageName == packageName && u.Id != excludeId.Value)
                         : await Repository.AsQueryable().ClearFilter().AnyAsync(u => u.ApplicationId == applicationId && u.IsDeleted == false && u.PackageName == packageName);
        if (exists)
        {
            throw BusinessError.Oh(CommonErrorCode.RecordAlreadyExists, "包名已存在");
        }

        var platformExists = await _globalPlatformRepository.IsAnyAsync(u => u.Name == platformCode && (u.IsEnabled == true || u.IsEnabled == null));
        if (!platformExists)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound, "平台不存在或已停用");
        }

        return await ResolveAvailableChannelAsync(channelId, applicationId);
    }

    private async Task ApplyImmutableFieldsAsync(UpdateGameAppPackageRequest input)
    {
        var existing = await Repository.GetFirstAsync(u => u.Id == input.Id && u.IsDeleted == false) ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        input.PackageName = existing.PackageName;
        input.PlatformCode = existing.PlatformCode;
        input.ChannelId = existing.ChannelId;
    }

    private async Task ValidateParentPackageAsync(long? parentPackageId, PackageKindEnum packageKind, long? currentId = null)
    {
        EnsurePackageKindConsistency(parentPackageId, packageKind);

        if (!parentPackageId.HasValue || parentPackageId.Value <= 0)
        {
            return;
        }

        if (currentId.HasValue && parentPackageId.Value == currentId.Value)
        {
            throw BusinessError.Oh(PaymentErrorCode.PaymentInheritRejected, "子包不能继承自身");
        }
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context,
            currentId.HasValue ? "api/gameAppPackage/update" : "api/gameAppPackage/add");

        var parent = await Repository.GetFirstAsync(u => u.Id == parentPackageId.Value) ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        ApplicationMutationGuard.RequireSameApplication(applicationId, parent.ApplicationId);
        if (parent.IsEnabled != true || parent.IsDeleted == true) { throw BusinessError.Oh(CommonErrorCode.NotFound); }
        if (parent.ParentPackageId.HasValue)
        {
            throw BusinessError.Oh(PaymentErrorCode.PaymentInheritRejected, "子包最多只能继承一层母包");
        }
    }

    /// <summary>
    /// 校验 <see cref="PackageKindEnum"/> 与母包关系的一致性：声明为子包（Derived）却未指定母包属于自相矛盾，直接拒绝。
    /// 其余无母包组合（Normal/Master）合法，留待 <see cref="NormalizePackageKind"/> 在写入侧进一步规整。
    /// </summary>
    internal static void EnsurePackageKindConsistency(long? parentPackageId, PackageKindEnum packageKind)
    {
        var hasParent = parentPackageId.HasValue && parentPackageId.Value > 0;
        if (!hasParent && packageKind == PackageKindEnum.Derived)
        {
            throw BusinessError.Oh(PaymentErrorCode.PaymentInheritRejected, "子包必须指定母包");
        }
    }

    /// <summary>
    /// 规整 <see cref="GameAppPackageEntity.PackageKind"/> 与 <see cref="GameAppPackageEntity.ParentPackageId"/> 的一致性：
    /// 指定母包即视为子包，强制 <see cref="PackageKindEnum.Derived"/>（自动纠正 Master/Normal→Derived），避免运行时按子包语义回退时字段表达与实际关系冲突。
    /// </summary>
    internal static void NormalizePackageKind(GameAppPackageEntity entity)
    {
        if (entity.ParentPackageId.HasValue)
        {
            entity.PackageKind = PackageKindEnum.Derived;
        }
    }

    private async Task RejectInheritedChildrenAsync(long id)
    {
        if (await Repository.IsAnyAsync(c => c.ParentPackageId == id && c.IsDeleted == false &&
                c.PlatformInheritanceMode == InheritanceModeEnum.Inherit))
            { throw BusinessError.Oh(PaymentErrorCode.PaymentInheritRejected, "请先处理仍在继承此母包的子包"); }
    }

    private async Task ValidatePaymentModeAsync(GameAppPackageEntity entity)
    {
        if (entity.Id > 0 && (entity.PlatformInheritanceMode != InheritanceModeEnum.Override ||
            entity.ParentPackageId != null || entity.IsEnabled == false)) { await RejectInheritedChildrenAsync(entity.Id); }
        if (entity.PlatformInheritanceMode is InheritanceModeEnum.Disable or InheritanceModeEnum.Override) { return; }
        if (entity.PlatformInheritanceMode != InheritanceModeEnum.Inherit || entity.ParentPackageId is not > 0 ||
            entity.PackageKind != PackageKindEnum.Derived)
            { throw BusinessError.Oh(PaymentErrorCode.PaymentInheritRejected, "只有子包可以继承母包支付配置"); }
        var parentId = entity.ParentPackageId.Value;
        if (!await Repository.IsAnyAsync(p => p.Id == parentId && p.ApplicationId == entity.ApplicationId &&
            p.IsEnabled == true && p.IsDeleted == false && p.ParentPackageId == null &&
            p.PackageKind != PackageKindEnum.Derived && p.PlatformInheritanceMode == InheritanceModeEnum.Override))
            { throw BusinessError.Oh(PaymentErrorCode.PaymentInheritRejected, "请选择同应用中启用自有支付配置的母包"); }
        if (entity.Id > 0 && await Repository.Context.Queryable<Entity.Business.Game.GamePaymentConfigEntity>()
                .ClearFilter().AnyAsync(c => c.PackageId == entity.Id && c.IsDeleted == false))
            { throw BusinessError.Oh(PaymentErrorCode.PaymentInheritRejected, "存在自有支付配置，不能同时继承母包"); }
    }

    private async Task FillSnapshotsAsync(GameAppPackageEntity entity)
    {
        var platform = await _globalPlatformRepository.GetFirstAsync(u => u.Name == entity.PlatformCode);
        entity.PlatformName = platform?.Name ?? entity.PlatformCode;
        if (entity.ChannelId > 0)
        {
            var channel = await FindAvailableChannelByIdAsync(entity.ChannelId, entity.ApplicationId);
            if (channel != null)
            {
                FillChannel(entity, channel);
                return;
            }
        }

        entity.ChannelName = entity.ChannelName ?? entity.ChannelCode;
    }

    private async Task<GameFrameX.Entity.System.ChannelDefinition> ResolveAvailableChannelAsync(long channelId, long applicationId)
    {
        var channel = channelId > 0 ? await FindAvailableChannelByIdAsync(channelId, applicationId) : null;
        return channel ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
    }

    private async Task<GameFrameX.Entity.System.ChannelDefinition> FindAvailableChannelByIdAsync(long channelId, long applicationId)
    {
        var globalChannel = await _globalChannelDefinitionRepository.AsQueryable()
                                                                    .Filter(null, true)
                                                                    .Where(u => u.IsDeleted == false)
                                                                    .Where(u => (u.IsEnabled == true || u.IsEnabled == null) &&
                                                                                u.Scope == ChannelScopeEnum.System)
                                                                    .FirstAsync(u => u.Id == channelId);
        if (globalChannel != null)
        {
            return globalChannel;
        }

        return await _channelDefinitionRepository.AsQueryable()
                                                       .Filter(null, true)
                                                       .Where(u => u.IsDeleted == false)
                                                       .Where(u => u.ApplicationId == applicationId)
                                                       .Where(u => (u.IsEnabled == true || u.IsEnabled == null))
                                                       .FirstAsync(u => u.Id == channelId);
    }

    private static void FillChannel(GameAppPackageEntity entity, GameFrameX.Entity.System.ChannelDefinition channel)
    {
        entity.ChannelId = channel.Id;
        entity.ChannelCode = string.IsNullOrWhiteSpace(channel.Code) ? channel.Name : channel.Code;
        entity.ChannelName = channel.Name;
    }

    private static string FormatPackageLabel(string packageName, string packageVersion)
    {
        return string.IsNullOrWhiteSpace(packageVersion)
                   ? packageName
                   : $"{packageName} / {packageVersion}";
    }

    /// <summary>先以所属应用主行的版本条件确认串行化同应用的全部分包写入（清旧默认与写新默认之间没有并发写入），再清旧默认和写入目标分包；任何写入失败均整体回滚，版本冲突时重试。</summary>
    private Task WritePackagesAsync(long applicationId, Func<Task> write)
    {
        var database = Repository.Context;
        return new SqlSugarTransactionRunner(database).ExecuteAsync(async () =>
        {
            var application = await RowVersionGuard.ReadAsync<ApplicationEntity>(database, applicationId);
            if (application?.IsDeleted != false || application.IsEnabled != true)
                { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
            await RowVersionGuard.ConfirmUnchangedAsync(database, application);
            await write();
        });
    }

    private async Task ClearOtherDefaultsAsync(long currentPackageId, long applicationId)
    {
        await Repository.AsUpdateable()
                        .SetColumns(u => u.IsDefault == false)
                        .Where(u => u.Id != currentPackageId && u.IsDefault)
                        .Where(u => u.ApplicationId == applicationId)
                        .ExecuteCommandAsync();
    }
}
#pragma warning restore CS8602, CS8629