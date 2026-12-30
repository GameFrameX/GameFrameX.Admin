using GameFrameX.Core.Service.Application;
using GameFrameX.Application.ClientDelivery.ChannelDefinition.Dto;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;

namespace GameFrameX.Application.ClientDelivery.ChannelDefinition;

/// <summary>
/// 渠道定义管理服务基类
/// </summary>
public abstract class ChannelDefinitionManagementServiceBase<TEntity>
    : GenericCrudSelectService<TEntity,
        AddChannelDefinitionRequest, UpdateChannelDefinitionRequest,
        ChannelDefinitionResponse, PageChannelDefinitionRequest>
    where TEntity : GameFrameX.Entity.System.ChannelDefinition, new()
{
    private readonly SqlSugarRepository<GlobalChannelDefinitionEntity>? _globalChannelRepository;
    private readonly CurrentUserContext _currentUserContext;

    /// <summary>
    /// 渠道定义管理服务基类
    /// </summary>
    /// <param name="repository"></param>
    /// <param name="globalChannelRepository"></param>
    /// <param name="currentUserContext"></param>
    protected ChannelDefinitionManagementServiceBase(
        SqlSugarRepository<TEntity> repository,
        SqlSugarRepository<GlobalChannelDefinitionEntity>? globalChannelRepository,
        CurrentUserContext currentUserContext)
        : base(repository)
    {
        _globalChannelRepository = globalChannelRepository;
        _currentUserContext = currentUserContext;
    }

    /// <summary>
    /// 当前服务管理的渠道作用域
    /// </summary>
    protected abstract ChannelScopeEnum ManagedScope { get; }

    /// <summary>
    /// 渠道是否已被分包引用。业务作用域由派生类用分包仓储判定；
    /// 系统作用域（SuperAdmin）默认不拦截——超管侧无单一业务归属可判定。
    /// </summary>
    /// <param name="channelId">渠道 Id。</param>
    /// <returns>被引用返回 true。</returns>
    protected virtual Task<bool> IsPackageReferencedAsync(long channelId)
    {
        return Task.FromResult(false);
    }

    /// <summary>
    /// 构建分页查询
    /// </summary>
    protected override ISugarQueryable<ChannelDefinitionResponse> BuildPageQuery(PageChannelDefinitionRequest input)
    {
        var searchKey = input.SearchKey?.Trim();
        var code = input.Code?.Trim();
        var platformCode = input.PlatformCode?.Trim();
        var channelType = input.ChannelType;
        var isEnabled = input.IsEnabled;

        return Repository.AsQueryable()
                         .Filter(null, true)
                         // Filter(null,true) 绕过作用域过滤的同时也关掉了软删全局过滤，显式恢复
                         .Where(u => u.IsDeleted == false)
                         .Where(u => u.Scope == ManagedScope)
                         .WhereIF(!string.IsNullOrWhiteSpace(searchKey), u =>
                                      u.Name.Contains(searchKey!) || u.Code.Contains(searchKey!))
                         .WhereIF(!string.IsNullOrWhiteSpace(code), u => u.Code.Contains(code!))
                         .WhereIF(!string.IsNullOrWhiteSpace(platformCode), u => u.PlatformCode == platformCode)
                         .WhereIF(channelType.HasValue, u => u.ChannelType == channelType!.Value)
                         .WhereIF(isEnabled.HasValue, u => u.IsEnabled == isEnabled)
                         .Select<ChannelDefinitionResponse>();
    }

    protected override async Task OnAddingAsync(AddChannelDefinitionRequest input, MutationContext context)
    {
        input.Description ??= string.Empty;
        input.Scope = ManagedScope;
        Normalize(input);
        EnsureScopePermission();
        await CheckCodeUniqueAsync(context, input.Code, input.Scope);
    }

    protected override async Task OnAddedAsync(AddChannelDefinitionRequest input, TEntity entity)
    {
        ApplyScope(entity, input.Scope);
        await Repository.AsUpdateable(entity)
                        .UpdateColumns(u => new
                        {
                            u.Code,
                            u.Scope,
                            u.PlatformCode,
                            u.ChannelType,
                            u.IsSystemLocked,
                        })
                        .ExecuteCommandAsync();
    }

    protected override async Task OnUpdatingAsync(UpdateChannelDefinitionRequest input, MutationContext context)
    {
        input.Scope = ManagedScope;
        Normalize(input);

        var existing = context.OriginalEntity!;
        if (existing.Scope != ManagedScope)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.ChannelScopeMismatch);
        }

        if (ManagedScope == ChannelScopeEnum.System && !_currentUserContext.SuperAdmin)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.SystemChannelEditingForbidden);
        }

        EnsureScopePermission();
        await CheckCodeUniqueAsync(context, input.Code, input.Scope, input.Id);

        var referenced = await IsPackageReferencedAsync(input.Id);
        if (referenced && !string.Equals(existing.Code, input.Code, StringComparison.OrdinalIgnoreCase))
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.ChannelCodeLocked);
        }

        if (referenced && existing.Scope != input.Scope)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.ChannelScopeLocked);
        }
    }

    protected override Task OnUpdatedAsync(UpdateChannelDefinitionRequest input, MutationContext context)
    {
        var after = context.CurrentEntity;
        ApplyScope(after, input.Scope);
        return Repository.AsUpdateable(after)
                         .UpdateColumns(u => new
                         {
                             u.Code,
                             u.Name,
                             u.Description,
                             u.IsDefault,
                             u.Scope,
                              u.PlatformCode,
                             u.ChannelType,
                             u.IsSystemLocked,
                             u.IsEnabled,
                         })
                         .Where(u => u.Id == input.Id)
                         .IgnoreColumns(true)
                         .ExecuteCommandAsync();
    }

    /// <summary>
    /// 查询当前用户可用渠道
    /// </summary>
    protected async Task<List<AvailableChannelDefinitionResponse>> QueryAvailableAsync([FromQuery] BaseSelectPageRequest input)
    {
        var applicationId = await ApplicationReadGuard.RequireAsync(Repository.Context, "api/channelDefinition/available", "GET");
        var searchKey = input?.SearchKey?.Trim();
        var pageSize = Math.Min(input.PageSize > 0 ? input.PageSize : BaseSelectPageRequest.DefaultPageSize, BaseSelectPageRequest.MaxPageSize);
        var channels = new List<GameFrameX.Entity.System.ChannelDefinition>();
        if (ManagedScope == ChannelScopeEnum.Business && _globalChannelRepository != null)
        {
            channels.AddRange(await _globalChannelRepository.AsQueryable()
                                                            .Filter(null, true)
                                                            .Where(u => u.IsDeleted == false)
                                                            .Where(u => (u.IsEnabled == true || u.IsEnabled == null) &&
                                                                        u.Scope == ChannelScopeEnum.System)
                                                            .WhereIF(!string.IsNullOrWhiteSpace(searchKey), u =>
                                                                         u.Name.Contains(searchKey!) || u.Code.Contains(searchKey!))
                                                            .OrderBy(u => u.Name)
                                                            .Take(pageSize)
                                                            .ToListAsync());
        }

        // 合并只读公共渠道与当前应用业务渠道；清除启用过滤后仍保留显式归属条件。
        channels.AddRange(await ApplicationReadQuery.Apply(Repository.AsQueryable().Filter(null, true), applicationId)
                                          .Where(u => (u.IsEnabled == true || u.IsEnabled == null) &&
                                                      u.Scope == ManagedScope)
                                          .WhereIF(!string.IsNullOrWhiteSpace(searchKey), u =>
                                                       u.Name.Contains(searchKey!) || u.Code.Contains(searchKey!))
                                          .OrderBy(u => u.Name)
                                          .Take(pageSize)
                                          .ToListAsync());

        return channels.Select(u => new AvailableChannelDefinitionResponse
                       {
                           Id = u.Id,
                           Code = string.IsNullOrWhiteSpace(u.Code) ? u.Name : u.Code,
                           Name = u.Name,
                           DisplayName = u.Name,
                           Scope = u.Scope,
                           ChannelType = u.ChannelType,
                           PlatformCode = string.IsNullOrWhiteSpace(u.PlatformCode) ? "all" : u.PlatformCode,
                       })
                       .ToList();
    }

    /// <summary>
    /// 删除渠道
    /// </summary>
    public override async Task DeleteAsync(BaseDeleteRequest input)
    {
        long? applicationId = ManagedScope == ChannelScopeEnum.Business
            ? await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/channelDefinition/delete") : null;
        var entity = await Repository.AsQueryable()
                                     .Filter(null, true)
                                     .FirstAsync(u => u.Id == input.Id) ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        if (applicationId.HasValue)
            { ApplicationMutationGuard.RequireSameApplication(applicationId.Value, (entity as GameFrameX.Entity.Business.ChannelDefinitionEntity)?.ApplicationId); }
        if (entity.Scope != ManagedScope)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.ChannelScopeMismatch);
        }

        if (ManagedScope == ChannelScopeEnum.System && !_currentUserContext.SuperAdmin)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.SystemChannelDeletionForbidden);
        }

        var referenced = await IsPackageReferencedAsync(input.Id);
        if (referenced)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.ChannelInUse);
        }

        await Repository.FakeDeleteAsync(entity);
    }

    private async Task CheckCodeUniqueAsync(MutationContext context, string code, ChannelScopeEnum scope, long? excludeId = null)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.ChannelCodeRequired);
        }

        bool existsSystemCode;
        if (ManagedScope == ChannelScopeEnum.System || _globalChannelRepository == null)
        {
            existsSystemCode = excludeId.HasValue
                                   ? await Repository.AsQueryable().Filter(null, true)
                                                     .AnyAsync(u => u.Scope == ChannelScopeEnum.System &&
                                                                    u.Code == code &&
                                                                    u.Id != excludeId.Value)
                                   : await Repository.AsQueryable().Filter(null, true)
                                                     .AnyAsync(u => u.Scope == ChannelScopeEnum.System && u.Code == code);
        }
        else
        {
            existsSystemCode = excludeId.HasValue
                                   ? await _globalChannelRepository.AsQueryable().Filter(null, true)
                                                                   .AnyAsync(u => u.Scope == ChannelScopeEnum.System &&
                                                                                  u.Code == code &&
                                                                                  u.Id != excludeId.Value)
                                   : await _globalChannelRepository.AsQueryable().Filter(null, true)
                                                                   .AnyAsync(u => u.Scope == ChannelScopeEnum.System && u.Code == code);
        }

        if (scope == ChannelScopeEnum.System)
        {
            if (existsSystemCode)
            {
                throw BusinessError.Oh(PlatformConfigErrorCode.SystemChannelDuplicate);
            }

            return;
        }

        if (existsSystemCode)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.SystemChannelCodeReserved);
        }

        var applicationId = context.RequiredApplicationId;
        var existsCode = await Repository.Context.Queryable<GameFrameX.Entity.Business.ChannelDefinitionEntity>()
            .ClearFilter().Where(u => u.ApplicationId == applicationId && u.Scope == ChannelScopeEnum.Business && u.Code == code)
            .WhereIF(excludeId.HasValue, u => u.Id != excludeId!.Value).AnyAsync();
        if (existsCode)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.ChannelCodeDuplicate);
        }
    }

    private void EnsureScopePermission()
    {
        if (ManagedScope == ChannelScopeEnum.System && !_currentUserContext.SuperAdmin)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.SystemChannelRestricted);
        }
    }

    private void ApplyScope(GameFrameX.Entity.System.ChannelDefinition entity, ChannelScopeEnum scope)
    {
        entity.Scope = scope;
        entity.PlatformCode = string.IsNullOrWhiteSpace(entity.PlatformCode) ? "all" : entity.PlatformCode.Trim();
        entity.Code = entity.Code?.Trim() ?? string.Empty;
    }

    private static void Normalize(AddChannelDefinitionRequest input)
    {
        input.Code = input.Code?.Trim() ?? string.Empty;
        input.Name = input.Name?.Trim();
        input.PlatformCode = string.IsNullOrWhiteSpace(input.PlatformCode) ? "all" : input.PlatformCode.Trim();
        input.IsSystemLocked = input.Scope == ChannelScopeEnum.System || input.IsSystemLocked;
    }

    private static void Normalize(UpdateChannelDefinitionRequest input)
    {
        input.Code = input.Code?.Trim() ?? string.Empty;
        input.Name = input.Name?.Trim();
        input.PlatformCode = string.IsNullOrWhiteSpace(input.PlatformCode) ? "all" : input.PlatformCode.Trim();
        input.IsSystemLocked = input.Scope == ChannelScopeEnum.System || input.IsSystemLocked;
    }
}
