using GameFrameX.Core.Service.Application;
using GameFrameX.Application.ClientDelivery.GameAppRemoteConfigKey.Dto;

namespace GameFrameX.Application.ClientDelivery.GameAppRemoteConfigKey;

/// <summary>
/// 远程配置内容键定义管理服务
/// </summary>
[ApiDescriptionSettings(ClientConst.GroupName, Order = 100)]
public class GameAppRemoteConfigKeyService : GenericCrudService<Entity.Business.Game.RemoteConfig.GameAppRemoteConfigKeyEntity, AddGameAppRemoteConfigKeyRequest, UpdateGameAppRemoteConfigKeyRequest, GameAppRemoteConfigKeyResponse, PageGameAppRemoteConfigKeyRequest>
{
    private static readonly string[] AllowedValueTypes = { "string", "bool", "long", };

    public GameAppRemoteConfigKeyService(SqlSugarRepository<Entity.Business.Game.RemoteConfig.GameAppRemoteConfigKeyEntity> repository) : base(repository)
    {
    }

    /// <summary>
    /// 构建分页查询条件
    /// </summary>
    protected override ISugarQueryable<GameAppRemoteConfigKeyResponse> BuildPageQuery(PageGameAppRemoteConfigKeyRequest input)
    {
        var keyName = input.KeyName?.Trim() ?? string.Empty;
        var displayName = input.DisplayName?.Trim() ?? string.Empty;
        var valueType = NormalizeValueType(input.ValueType);
        var isEnabled = input.IsEnabled.GetValueOrDefault();

        return Repository.AsQueryable()
                         .WhereIF(!string.IsNullOrEmpty(keyName), x => x.KeyName.Contains(keyName))
                         .WhereIF(!string.IsNullOrEmpty(displayName), x => x.DisplayName.Contains(displayName))
                         .WhereIF(!string.IsNullOrEmpty(input.ValueType), x => x.ValueType == valueType)
                         .WhereIF(input.IsEnabled.HasValue, x => x.IsEnabled == isEnabled)
                         .Select<GameAppRemoteConfigKeyResponse>();
    }

    /// <summary>
    /// 新增前的名称唯一性校验
    /// </summary>
    protected override async Task OnAddingAsync(AddGameAppRemoteConfigKeyRequest input, MutationContext context)
    {
        var applicationId = context.RequiredApplicationId;
        var keyName = input.KeyName?.Trim() ?? string.Empty;
        input.KeyName = keyName;
        input.ValueType = NormalizeValueType(input.ValueType);

        var exists = await Repository.AsQueryable().ClearFilter().Where(x => x.IsDeleted == false)
                                     .Where(x => x.ApplicationId == applicationId)
                                     .Where(x => x.KeyName == keyName)
                                     .AnyAsync();
        if (exists)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.ConfigurationKeyDuplicate);
        }
    }

    /// <summary>
    /// 更新前的名称唯一性校验
    /// </summary>
    protected override async Task OnUpdatingAsync(UpdateGameAppRemoteConfigKeyRequest input, MutationContext context)
    {
        var applicationId = context.RequiredApplicationId;
        var keyName = input.KeyName?.Trim() ?? string.Empty;
        input.KeyName = keyName;
        input.ValueType = NormalizeValueType(input.ValueType);

        var current = context.OriginalEntity!;

        if (!string.Equals(current.KeyName, input.KeyName, StringComparison.Ordinal))
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.MetadataKeyImmutable);
        }

        if (!string.Equals(current.ValueType, input.ValueType, StringComparison.OrdinalIgnoreCase))
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.MetadataTypeImmutable);
        }

        var exists = await Repository.AsQueryable().ClearFilter().Where(x => x.IsDeleted == false)
                                     .Where(x => x.ApplicationId == applicationId)
                                     .Where(x => x.KeyName == keyName && x.Id != input.Id)
                                     .AnyAsync();
        if (exists)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.ConfigurationKeyDuplicate);
        }
    }

    private static string NormalizeValueType(string? valueType)
    {
        var normalized = valueType?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(normalized))
        {
            normalized = "string";
        }

        if (!AllowedValueTypes.Contains(normalized))
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.ValueTypeUnsupported);
        }

        return normalized;
    }
}