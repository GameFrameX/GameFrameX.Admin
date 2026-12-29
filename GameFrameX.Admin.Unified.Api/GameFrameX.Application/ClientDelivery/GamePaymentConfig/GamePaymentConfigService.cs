using GameFrameX.Core.Service.Application;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Application.ClientDelivery.GamePaymentConfig.Dto;
using GameFrameX.Payment.Abstract;
using GameFrameX.Core.Service;
using GameFrameX.Core.Service.Business;

#pragma warning disable CS8604, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.ClientDelivery.GamePaymentConfig;

/// <summary>
/// 游戏支付配置管理服务
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 100)]
public class GamePaymentConfigService
    : GenericCrudService<Entity.Business.Game.GamePaymentConfigEntity,
        AddGamePaymentConfigRequest, UpdateGamePaymentConfigRequest,
        GamePaymentConfigResponse, PageGamePaymentConfigRequest>
{
    private readonly SqlSugarRepository<GameAppPackageEntity> _packageRepository;
    private readonly IPaymentConfigSchemaProvider _schemaProvider;

    public GamePaymentConfigService(
        SqlSugarRepository<Entity.Business.Game.GamePaymentConfigEntity> repository,
        SqlSugarRepository<GameAppPackageEntity> packageRepository,
        IPaymentConfigSchemaProvider schemaProvider)
        : base(repository)
    {
        _packageRepository = packageRepository;
        _schemaProvider = schemaProvider;
    }

    /// <summary>核验应用启用，并把分包主行快照登记到当前事务：支付配置的发布、更新、移除与分包模式变更在提交时以版本条件互斥。</summary>
    private async Task RequireApplicationAsync(long applicationId, long? packageId)
    {
        var app = await RowVersionGuard.ReadAsync<Entity.Business.ApplicationEntity>(Repository.Context, applicationId);
        if (app?.IsDeleted != false || app.IsEnabled != true) { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
        if (packageId is > 0)
            { ParentSnapshots.Track(await ParentApplicationMutation.RequireRowAsync<GameAppPackageEntity>(Repository.Context, packageId.Value)); }
    }

    /// <summary>支付配置写入事务：分包主行快照在提交前以版本条件确认，版本冲突时回滚重试；重试后仍失败按原语义折算为并发冲突提示。</summary>
    private async Task RunConfigTransactionAsync(Func<Task> action, string failureMessage)
    {
        try
        {
            await OptimisticRetry.ExecuteAsync(async () =>
            {
                using var scope = ParentSnapshots.BeginScope();
                await Repository.Context.Ado.BeginTranAsync();
                try
                {
                    await action();
                    await ParentSnapshots.ConfirmPendingAsync(Repository.Context);
                    await Repository.Context.Ado.CommitTranAsync();
                    return true;
                }
                catch
                {
                    await Repository.Context.Ado.RollbackTranAsync();
                    throw;
                }
            }, OptimisticRetry.IsVersionConflict);
        }
        catch (Exception)
        {
            throw BusinessError.Oh(CommonErrorCode.ConcurrencyConflict, failureMessage);
        }
    }

    /// <summary>移除前复核所有版本的订单引用，和分包模式变更串行化。</summary>
    [DisplayName("移除支付配置")]
    [HttpPost(CrudActionRoutes.Delete)]
    [ApiDescriptionSettings(Name = "Delete")]
    public override async Task DeleteAsync(BaseDeleteRequest input)
    {
        var app = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gamePaymentConfig/delete");
        await new SqlSugarTransactionRunner(Repository.Context).ExecuteAsync(async () =>
        {
            var entity = await Repository.GetFirstAsync(c => c.Id == input.Id && c.ApplicationId == app)
                ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
            await RequireApplicationAsync(app, entity.PackageId);
            await PaymentConfigRetirement.RetireAsync(Repository.Context, app, entity.PackageId, entity.Id, input.RowVersion);
            return true;
        });
    }

    protected override ISugarQueryable<GamePaymentConfigResponse> BuildPageQuery(PageGamePaymentConfigRequest input)
    {
        var searchKey = input.SearchKey?.Trim();
        return Repository.AsQueryable().ClearFilter<GameFrameX.Foundation.Orm.Entity.Filter.ISafeEnabledFilter>().Where(u => u.IsDeleted == false)
                         .WhereIF(!string.IsNullOrWhiteSpace(searchKey), u =>
                                      u.PayChannel.Contains(searchKey) ||
                                      u.Remark.Contains(searchKey))
                         .WhereIF(input.PackageId.HasValue, u => u.PackageId == input.PackageId.Value)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.PayChannel), u => u.PayChannel == NormalizeChannel(input.PayChannel))
                         .WhereIF(input.IsSandbox.HasValue, u => u.IsSandbox == input.IsSandbox.Value)
                         .WhereIF(input.IsActive.HasValue, u => u.IsEnabled == input.IsActive.Value)
                         .Select<GamePaymentConfigResponse>();
    }

    /// <summary>
    /// 新增支付配置
    /// </summary>
    [DisplayName("新增支付配置")]
    public override async Task<GamePaymentConfigResponse> AddAsync(AddGamePaymentConfigRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gamePaymentConfig/add");
        ValidateConfigJson(input.ConfigJson);
        var payChannel = NormalizeChannel(input.PayChannel);
        if (payChannel == MiniGameCredentialSchema.Channel) { MiniGameCredentialSchema.Validate(input.ConfigJson); }
        if (input.PackageId is not > 0) { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, "必须指定有效分包"); }
        var scope = BuildScope(input.PackageId);
        await ValidateScopeAsync(scope.PackageId, applicationId);
        await CheckUniqueAsync(scope.PackageId, payChannel, input.IsSandbox);

        var entity = input.Adapt<Entity.Business.Game.GamePaymentConfigEntity>();
        entity.ApplicationId = applicationId;
        entity.PayChannel = payChannel;
        ApplyScope(entity, scope);
        entity.IsEnabled = true;
        // C371：校验通过后（明文形态）、落库之前做渠道 schema 驱动的敏感字段级加密
        entity.ConfigJson = PaymentConfigCrypto.EncryptConfigJson(payChannel, input.ConfigJson);
        await RunConfigTransactionAsync(async () =>
        {
            await RequireApplicationAsync(applicationId, scope.PackageId);
            await ValidateScopeAsync(scope.PackageId, applicationId);
            var retired = await Repository.AsQueryable().ClearFilter().FirstAsync(c => c.ApplicationId == applicationId &&
                c.PackageId == entity.PackageId && c.PayChannel == payChannel && c.IsSandbox == input.IsSandbox && c.IsDeleted == true);
            if (retired == null) { await Repository.InsertAsync(entity); }
            else
            {
                entity.Id = retired.Id;
                entity.CurrentVersionId = retired.CurrentVersionId;
                entity.IsDeleted = false;
                await Repository.AsUpdateable(entity).UpdateColumns(c => new { c.ConfigJson, c.Remark, c.IsEnabled, c.IsDeleted })
                    .Where(c => c.Id == retired.Id && c.IsDeleted == true).ExecuteCommandAsync();
            }
            await PaymentVersions.PublishAsync(Repository.Context, entity, input.ConfigJson);
        }, "支付配置发布失败，请核对商户身份及分包");
        entity.ConfigJson = SensitiveFieldMask.MaskValue;
        return entity.Adapt<GamePaymentConfigResponse>();
    }

    /// <summary>
    /// 更新支付配置
    /// </summary>
    [DisplayName("更新支付配置")]
    public override async Task UpdateAsync(UpdateGamePaymentConfigRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gamePaymentConfig/update");
        var entity = await Repository.GetFirstAsync(e => e.Id == input.Id);
        ApplicationMutationGuard.RequireSameApplication(applicationId, entity?.ApplicationId);
        if (entity == null)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound, "支付配置不存在");
        }

        var payChannel = NormalizeChannel(input.PayChannel);
        if (payChannel == MiniGameCredentialSchema.Channel) { MiniGameCredentialSchema.Validate(input.ConfigJson); }
        if (input.PackageId is not > 0) { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, "必须指定有效分包"); }
        var scope = BuildScope(input.PackageId);
        await ValidateScopeAsync(scope.PackageId, applicationId);
        await CheckUniqueAsync(scope.PackageId, payChannel, input.IsSandbox, input.Id);

        if (entity.PackageId != scope.PackageId || entity.PayChannel != payChannel || entity.IsSandbox != input.IsSandbox)
            { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, "分包、渠道和环境不可修改，请新增支付配置"); }
        ApplyScope(entity, scope);
        entity.PayChannel = payChannel;
        entity.IsSandbox = input.IsSandbox;
        entity.Remark = input.Remark;

        ValidateConfigJson(input.ConfigJson);
        // C371：校验通过后（明文形态）、落库之前加密；前端回传密文原值时幂等跳过（不换密文）
        entity.ConfigJson = PaymentConfigCrypto.EncryptConfigJson(payChannel, input.ConfigJson);
        entity.RowVersion = input.RowVersion ?? entity.RowVersion;

        await RunConfigTransactionAsync(async () =>
        {
            await RequireApplicationAsync(applicationId, scope.PackageId);
            await ValidateScopeAsync(scope.PackageId, applicationId);
            await Repository.AsUpdateable(entity)
                        .UpdateColumns(e => new
                        {
                            e.PackageId,
                            e.PayChannel,
                            e.IsSandbox,
                            e.ConfigJson,
                            e.Remark,
                        })
                        .ExecuteCommandWithOptLockAsync(true);
            await PaymentVersions.PublishAsync(Repository.Context, entity, input.ConfigJson);
        }, "版本发布失败，请刷新并核对配置维度");
    }

    /// <summary>
    /// 分页查询（配置脱敏）
    /// </summary>
    [HttpPost(CrudActionRoutes.Page)]
    [ApiDescriptionSettings(Name = "Page")]
    [DisplayName("分页查询支付配置")]
    public override async Task<SqlSugarPagedList<GamePaymentConfigResponse>> PageAsync(PageGamePaymentConfigRequest input)
    {
        var result = await base.PageAsync(input);
        foreach (var item in result.Items)
        {
            item.ConfigJson = SensitiveFieldMask.MaskValue;
        }

        return result;
    }

    /// <summary>
    /// 详情（配置脱敏）
    /// </summary>
    [HttpGet(CrudActionRoutes.Detail)]
    [ApiDescriptionSettings(Name = "Detail")]
    [DisplayName("查看支付配置详情")]
    public override async Task<GamePaymentConfigResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        var entity = await InnerGetAsync(input);
        if (entity == null) { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
        var response = entity.Adapt<GamePaymentConfigResponse>();
        response.ConfigJson = SensitiveFieldMask.MaskValue;
        response.Versions = await Repository.Context.Queryable<Entity.Business.Game.GamePaymentConfigVersionEntity>()
            .Where(v => v.ApplicationId == entity.ApplicationId && v.PackageId == entity.PackageId && v.ConfigId == entity.Id)
            .OrderByDescending(v => v.VersionNumber).Select<PaymentVersionSummaryResponse>().ToListAsync();
        return response;
    }

    /// <summary>
    /// 取得支付渠道字段描述，返回元数据前实时验证当前应用和本入口动作权限。
    /// </summary>
    [HttpGet]
    [ApiDescriptionSettings(Name = "Schema")]
    public async Task<PaymentConfigSchema> GetSchemaAsync([FromQuery] string payChannel)
    {
        await ApplicationReadGuard.RequireAsync(Repository.Context, "api/gamePaymentConfig/schema", "GET");
        var channel = NormalizeChannel(payChannel);
        return channel == MiniGameCredentialSchema.Channel ? MiniGameCredentialSchema.Build() : _schemaProvider.GetSchema(channel);
    }

    /// <summary>
    /// 取得支持的支付渠道；渠道清单使用独立应用动作授权。
    /// </summary>
    [HttpGet]
    [ApiDescriptionSettings(Name = "Channels")]
    public async Task<List<PaymentConfigChannel>> GetChannelsAsync()
    {
        await ApplicationReadGuard.RequireAsync(Repository.Context, "api/gamePaymentConfig/channels", "GET");
        var channels = _schemaProvider.GetChannels().ToList();
        channels.Add(new PaymentConfigChannel { Value = MiniGameCredentialSchema.Channel, Label = MiniGameCredentialSchema.Label });
        return channels;
    }

    public static PaymentConfigScope BuildScope(long? packageId)
    {
        if (packageId is not > 0) { throw new ArgumentOutOfRangeException(nameof(packageId), "分包必须为正整数"); }
        return new PaymentConfigScope(packageId.Value);
    }

    public static Entity.Business.Game.GamePaymentConfigEntity? PickBestConfig(
        IEnumerable<Entity.Business.Game.GamePaymentConfigEntity> configs,
        long? packageId)
    {
        if (packageId is not > 0) { return null; }
        var matches = configs.Where(c => c.PackageId == packageId).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private async Task CheckUniqueAsync(long? packageId, string payChannel, bool isSandbox, long? excludeId = null)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context,
            excludeId.HasValue ? "api/gamePaymentConfig/update" : "api/gamePaymentConfig/add");
        var slotPackageId = BuildScope(packageId).PackageId;
        var exists = await Repository.AsQueryable().ClearFilter().Where(x => x.IsDeleted == false)
                                     .Where(x => x.ApplicationId == applicationId)
                                     .Where(x => x.PackageId == slotPackageId &&
                                                 x.PayChannel == payChannel && x.IsSandbox == isSandbox)
                                     .WhereIF(excludeId.HasValue, x => x.Id != excludeId.Value)
                                     .AnyAsync();
        if (exists)
        {
            throw BusinessError.Oh(CommonErrorCode.RecordAlreadyExists, "同一配置范围、支付渠道和沙盒标记下的支付配置已存在");
        }
    }

    private async Task ValidateScopeAsync(long? packageId, long applicationId)
    {
        if (packageId.HasValue && !await ApplicationResourceQuery.EnabledPackages(_packageRepository.Context, applicationId)
                .AnyAsync(u => u.Id == packageId.Value && u.PlatformInheritanceMode == GameFrameX.Entity.Enum.InheritanceModeEnum.Override))
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }
    }

    private static void ApplyScope(Entity.Business.Game.GamePaymentConfigEntity entity, PaymentConfigScope scope)
    {
        entity.PackageId = scope.PackageId;
    }

    private static string NormalizeChannel(string payChannel)
    {
        return payChannel?.Trim().ToLowerInvariant() ?? string.Empty;
    }

    private static void ValidateConfigJson(string configJson)
    {
        if (string.IsNullOrWhiteSpace(configJson))
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, "支付配置不能为空");
        }

        try
        {
            using (var document = JsonDocument.Parse(configJson))
            {
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, "支付配置必须是JSON对象");
                }
            }
        }
        catch (JsonException)
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, "支付配置格式错误");
        }
    }
}
#pragma warning restore CS8604, CS8629