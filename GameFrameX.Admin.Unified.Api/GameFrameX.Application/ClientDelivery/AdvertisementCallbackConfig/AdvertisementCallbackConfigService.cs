using GameFrameX.Foundation.Json;
using GameFrameX.Core.Service.Application;
using System.Text.Json.Nodes;
using GameFrameX.Advertisement.Abstract;
using GameFrameX.Core.Service;
using GameFrameX.Core.Service.Business;
using GameFrameX.Application.ClientDelivery.AdvertisementCallbackConfig.Dto;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Core.Enum.Errors;

#pragma warning disable CS8604, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.ClientDelivery.AdvertisementCallbackConfig;

/// <summary>
/// 广告回调配置管理服务。
/// <para>只管理各广告平台服务端回调所需的最小配置材料，不实现广告回调接收和发奖处理。</para>
/// <para>敏感字段（SigningSecret / VerificationKeys）输出脱敏，更新回传 <c>******</c> 保留原值。</para>
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 111)]
public class AdvertisementCallbackConfigService
    : GenericCrudService<Entity.Business.ClientApiConfig.AdvertisementCallbackConfigEntity,
        AddAdvertisementCallbackConfigRequest, UpdateAdvertisementCallbackConfigRequest,
        AdvertisementCallbackConfigResponse, PageAdvertisementCallbackConfigRequest>
{
    private readonly IAdvertisementCallbackConfigSchemaProvider _schemaProvider;
    private readonly SqlSugarRepository<GameAppPackageEntity> _packageRepository;

    public AdvertisementCallbackConfigService(
        SqlSugarRepository<Entity.Business.ClientApiConfig.AdvertisementCallbackConfigEntity> repository,
        IAdvertisementCallbackConfigSchemaProvider schemaProvider,
        SqlSugarRepository<GameAppPackageEntity> packageRepository)
        : base(repository)
    {
        _schemaProvider = schemaProvider;
        _packageRepository = packageRepository;
    }

    protected override ISugarQueryable<AdvertisementCallbackConfigResponse> BuildPageQuery(PageAdvertisementCallbackConfigRequest input)
    {
        var searchKey = input.SearchKey?.Trim();
        var provider = NormalizeProvider(input.Provider, false);
        return Repository.AsQueryable()
                         .WhereIF(!string.IsNullOrWhiteSpace(searchKey), u => u.Remark.Contains(searchKey) || u.CallbackUrl.Contains(searchKey))
                         .WhereIF(!string.IsNullOrWhiteSpace(provider), u => u.Provider == provider)
                         .WhereIF(input.PackageId.HasValue, u => u.PackageId == input.PackageId.Value)
                         .WhereIF(input.IsActive.HasValue, u => u.IsEnabled == input.IsActive.Value)
                         .Select<AdvertisementCallbackConfigResponse>();
    }

    protected override Task InsertEntityAsync(Entity.Business.ClientApiConfig.AdvertisementCallbackConfigEntity entity) => Repository.InsertAsync(entity);

    protected override Task<int> UpdateEntityAsync(IUpdateable<Entity.Business.ClientApiConfig.AdvertisementCallbackConfigEntity> update)
    {
        return update.IncludeVersionedColumns(e => new
        {
            e.Provider,
            e.PackageId,
            e.CallbackUrl,
            e.SigningSecret,
            e.VerificationKeys,
            e.ConfigJson,
            e.ParameterPurposeJson,
            e.IsEnabled,
            e.Remark,
            e.RowVersion,
        })
            .ExecuteCommandWithOptLockAsync(true);
    }

    protected override void PrepareAddResponse(AdvertisementCallbackConfigResponse response) => MaskSecrets(response, false);

    protected override Task PrepareAddEntityAsync(AddAdvertisementCallbackConfigRequest input, MutationContext context)
        => PrepareConfigurationAsync(input.Provider, input.PackageId, input.ConfigJson, context);

    protected override Task PrepareUpdateEntityAsync(UpdateAdvertisementCallbackConfigRequest input, MutationContext context)
        => PrepareConfigurationAsync(input.Provider, input.PackageId, input.ConfigJson, context);

    private async Task PrepareConfigurationAsync(string providerName, long? packageIdentifier, string configuration, MutationContext context)
    {
        var entity = context.CurrentEntity;
        var provider = NormalizeProvider(providerName, true);
        var packageId = await ValidatePackageAsync(packageIdentifier, context.RequiredApplicationId);
        var configJson = NormalizeConfigJson(provider, configuration, context.OriginalEntity?.ConfigJson);
        await CheckUniqueScopeAsync(packageId, provider, context.OriginalEntity?.Id);
        entity.Provider = provider;
        entity.PackageId = packageId;
        entity.ConfigJson = AdvertisementCallbackConfigCrypto.EncryptConfigJson(provider, configJson);
        ApplyConfigSummary(entity, entity.ConfigJson);
        entity.SigningSecret = SecretCrypto.Encrypt(entity.SigningSecret) ?? string.Empty;
        entity.VerificationKeys = SecretCrypto.Encrypt(entity.VerificationKeys) ?? string.Empty;
        entity.ParameterPurposeJson = BuildParameterPurposeJson(provider);
    }

    protected override void PreparePageResponse(AdvertisementCallbackConfigResponse response) => MaskSecrets(response, true);

    protected override Task PrepareDetailResponseAsync(Entity.Business.ClientApiConfig.AdvertisementCallbackConfigEntity entity, AdvertisementCallbackConfigResponse response)
    {
        PrepareAddResponse(response);
        return Task.CompletedTask;
    }

    /// <summary>
    /// 取得当前应用已授权广告配置动作的字段描述，返回元数据前实时验证该独立入口权限。
    /// </summary>
    [HttpGet]
    [ApiDescriptionSettings(Name = "Schema")]
    public async Task<AdvertisementCallbackConfigSchema?> GetSchemaAsync([FromQuery] string provider)
    {
        await ApplicationReadGuard.RequireAsync(Repository.Context, "api/advertisementCallbackConfig/schema", "GET");
        var normalized = NormalizeProvider(provider, true);
        return _schemaProvider.GetSchema(normalized);
    }

    /// <summary>
    /// 取得广告 Provider 清单；平台身份不能代替当前应用的清单动作授权。
    /// </summary>
    [HttpGet]
    [ApiDescriptionSettings(Name = "Providers")]
    public async Task<List<AdvertisementCallbackProviderItem>> GetProvidersAsync()
    {
        await ApplicationReadGuard.RequireAsync(Repository.Context, "api/advertisementCallbackConfig/providers", "GET");
        return _schemaProvider.GetProviders();
    }

    /// <summary>
    /// 校验并返回配置绑定的分包 Id：必填正数，且分包必须存在并启用（与回调解析的启用校验一致）。分包行快照登记到当前事务，提交前统一确认。
    /// </summary>
    private async Task<long> ValidatePackageAsync(long? packageId, long applicationId)
    {
        if (packageId == null || packageId <= 0)
        {
            throw BusinessError.Oh(AdvertisementCallbackConfigErrorCode.PackageIdRequired);
        }

        var package = await ParentApplicationMutation.RequireRowAsync<GameAppPackageEntity>(_packageRepository.Context, packageId.Value);
        ParentSnapshots.Track(package);
        ApplicationMutationGuard.RequireSameApplication(applicationId, package.ApplicationId);
        if (package.IsEnabled != true)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        return packageId.Value;
    }

    private async Task CheckUniqueScopeAsync(long packageId, string provider, long? excludeId)
    {
        var exists = excludeId.HasValue
                         ? await Repository.AsQueryable().ClearFilter().AnyAsync(x => x.IsDeleted == false && x.PackageId == packageId && x.Provider == provider && x.Id != excludeId.Value)
                         : await Repository.AsQueryable().ClearFilter().AnyAsync(x => x.IsDeleted == false && x.PackageId == packageId && x.Provider == provider);
        if (exists)
        {
            throw BusinessError.Oh(AdvertisementCallbackConfigErrorCode.PackageProviderAlreadyExists);
        }
    }

    private static string NormalizeProvider(string provider, bool required)
    {
        var value = AdvertisementCallbackConfigSchemaProvider.NormalizeProvider(provider);
        if (value.Length == 0 && !required)
        {
            return string.Empty;
        }

        return value.Length > 0 ? value : throw BusinessError.Oh(AdvertisementCallbackConfigErrorCode.ProviderUnsupported);
    }

    private string NormalizeConfigJson(string provider, string configJson, string? existingConfigJson)
    {
        var schema = _schemaProvider.GetSchema(provider);
        if (schema == null)
        {
            throw BusinessError.Oh(AdvertisementCallbackConfigErrorCode.ProviderUnsupported);
        }

        if (string.IsNullOrWhiteSpace(configJson))
        {
            throw BusinessError.Oh(AdvertisementCallbackConfigErrorCode.ConfigurationRequired);
        }

        JsonObject? current;
        JsonObject? existing = null;
        try
        {
            current = JsonNode.Parse(configJson) as JsonObject;
            if (!string.IsNullOrWhiteSpace(existingConfigJson))
            {
                existing = JsonNode.Parse(existingConfigJson) as JsonObject;
            }
        }
        catch (JsonException)
        {
            throw BusinessError.Oh(AdvertisementCallbackConfigErrorCode.InvalidJson);
        }

        if (current == null)
        {
            throw BusinessError.Oh(AdvertisementCallbackConfigErrorCode.ObjectRequired);
        }

        foreach (var field in schema.Fields)
        {
            if (!current.TryGetPropertyValue(field.Key, out var value) || value == null)
            {
                current[field.Key] = field.Default == null ? string.Empty : JsonValue.Create(field.Default);
                value = current[field.Key];
            }

            if (IsSensitiveField(field) && IsMask(value) && existing != null &&
                existing.TryGetPropertyValue(field.Key, out var existingValue) && existingValue != null)
            {
                current[field.Key] = existingValue.DeepClone();
                value = current[field.Key];
            }

            if (field.Required && IsEmpty(value))
            {
                throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
            }
        }

        return JsonHelper.Serialize(current, JsonSerializerOptions.Default);
    }

    private static bool IsMask(JsonNode? value)
    {
        return value is JsonValue jsonValue &&
               jsonValue.TryGetValue<string>(out var text) &&
               SensitiveFieldMask.MaskValue.Equals(text, StringComparison.Ordinal);
    }

    private static bool IsEmpty(JsonNode? value)
    {
        if (value == null)
        {
            return true;
        }

        if (value is JsonValue jsonValue && jsonValue.TryGetValue<string>(out var text))
        {
            return string.IsNullOrWhiteSpace(text) || SensitiveFieldMask.MaskValue.Equals(text, StringComparison.Ordinal);
        }

        return false;
    }

    private static bool IsSensitiveField(AdvertisementCallbackConfigField field)
    {
        return field.Sensitive || field.Type == "secret";
    }

    private static void ApplyConfigSummary(Entity.Business.ClientApiConfig.AdvertisementCallbackConfigEntity entity, string configJson)
    {
        entity.CallbackUrl = GetConfigString(configJson, "callbackUrl");
        entity.SigningSecret = GetConfigString(configJson, "signingSecret");
        entity.VerificationKeys = GetConfigString(configJson, "verificationKeys");
    }

    private static string BuildParameterPurposeJson(string provider)
    {
        return JsonHelper.Serialize(new
        {
            provider,
            callbackHandling = "clientApiPublicCallback",
            source = "schema",
        }, JsonSerializerOptions.Default);
    }

    private static string GetConfigString(string configJson, string key)
    {
        if (string.IsNullOrWhiteSpace(configJson))
        {
            return string.Empty;
        }

        try
        {
            using (var document = JsonDocument.Parse(configJson))
            {
                return document.RootElement.ValueKind == JsonValueKind.Object &&
                       document.RootElement.TryGetProperty(key, out var value) &&
                       value.ValueKind == JsonValueKind.String
                           ? value.GetString() ?? string.Empty
                           : string.Empty;
            }
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    private void MaskSecrets(AdvertisementCallbackConfigResponse output, bool maskWholeConfig)
    {
        output.SigningSecret = string.IsNullOrWhiteSpace(output.SigningSecret) ? string.Empty : SensitiveFieldMask.MaskValue;
        output.VerificationKeys = string.IsNullOrWhiteSpace(output.VerificationKeys) ? string.Empty : SensitiveFieldMask.MaskValue;
        if (string.IsNullOrWhiteSpace(output.ConfigJson))
        {
            return;
        }

        if (maskWholeConfig)
        {
            output.ConfigJson = SensitiveFieldMask.MaskValue;
            return;
        }

        var schema = _schemaProvider.GetSchema(output.Provider);
        if (schema == null)
        {
            output.ConfigJson = SensitiveFieldMask.MaskValue;
            return;
        }

        var current = JsonNode.Parse(output.ConfigJson) as JsonObject;
        if (current == null)
        {
            output.ConfigJson = SensitiveFieldMask.MaskValue;
            return;
        }

        foreach (var field in schema.Fields.Where(IsSensitiveField))
        {
            if (current.TryGetPropertyValue(field.Key, out var value) && !IsEmpty(value))
            {
                current[field.Key] = SensitiveFieldMask.MaskValue;
            }
        }

        output.ConfigJson = JsonHelper.Serialize(current, JsonSerializerOptions.Default);
    }
}
#pragma warning restore CS8604, CS8629
