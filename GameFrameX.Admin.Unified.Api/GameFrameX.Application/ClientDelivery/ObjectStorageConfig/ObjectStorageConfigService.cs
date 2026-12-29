using GameFrameX.Core.Authorization;
using System.ComponentModel;
using GameFrameX.Core.Const;
using GameFrameX.Core.Extension.Const;
using GameFrameX.Core.Service;
using GameFrameX.Core.Service.Business;
using GameFrameX.Core.Service.Business.ObjectStorage;
using GameFrameX.Entity.Business.ObjectStorage;
using GameFrameX.ObjectStorage.Abstract;

#pragma warning disable CS8604, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.ClientDelivery.ObjectStorageConfig;

/// <summary>
/// 对象存储配置管理服务：CRUD + 提供商/Schema 查询 + 连通性测试。
/// 业务规则：Provider 创建后不可变更；至多一条启用；ConfigJson 白名单规范化与脱敏。
/// </summary>
[PlatformScoped]
[ApiDescriptionSettings(GameConst.GroupName, Order = 111)]
public class ObjectStorageConfigService
    : GenericCrudService<ObjectStorageConfigEntity,
        AddObjectStorageConfigRequest, UpdateObjectStorageConfigRequest,
        ObjectStorageConfigResponse, PageObjectStorageConfigRequest>
{
    /// <summary>
    /// 启用切换进程级串行锁。“停用其它 + 写当前启用”必须串行，避免并发 AddAsync/UpdateAsync 产生多条启用配置。
    /// <para>注：当前为单实例部署的进程级锁；未来水平扩展为多实例时，需升级为分布式锁或 DB 级唯一约束。</para>
    /// </summary>
    private static readonly SemaphoreSlim ActiveConfigTransitionLock = new(1, 1);

    private readonly IObjectStorageConfigSchemaProvider _schemaProvider;
    private readonly IObjectStorageAdapterFactory _adapterFactory;

    public ObjectStorageConfigService(
        SqlSugarRepository<ObjectStorageConfigEntity> repository,
        IObjectStorageConfigSchemaProvider schemaProvider,
        IObjectStorageAdapterFactory adapterFactory)
        : base(repository)
    {
        _schemaProvider = schemaProvider;
        _adapterFactory = adapterFactory;
    }

    protected override ISugarQueryable<ObjectStorageConfigResponse> BuildPageQuery(PageObjectStorageConfigRequest input)
    {
        var searchKey = input.SearchKey?.Trim();
        var provider = NormalizeProvider(input.Provider);
        return Repository.AsQueryable()
                         .WhereIF(!string.IsNullOrWhiteSpace(searchKey), u =>
                                      (u.Provider ?? string.Empty).Contains(searchKey) ||
                                      (u.Remark ?? string.Empty).Contains(searchKey))
                         .WhereIF(!string.IsNullOrWhiteSpace(provider), u => u.Provider == provider)
                         .WhereIF(input.IsEnabled.HasValue, u => (u.IsEnabled ?? false) == input.IsEnabled.Value)
                         .Select<ObjectStorageConfigResponse>();
    }

    /// <summary>
    /// 新增配置。校验 Provider 已注册、规范化 ConfigJson；若启用则在事务内停用其它配置。
    /// </summary>
    [DisplayName("新增对象存储配置")]
    public override async Task<ObjectStorageConfigResponse> AddAsync(AddObjectStorageConfigRequest input)
    {
        var provider = NormalizeProvider(input.Provider);
        EnsureProviderRegistered(provider);

        var entity = input.Adapt<ObjectStorageConfigEntity>();
        entity.Provider = provider;
#pragma warning disable CS8625 // 第 4 参数 existingConfigJson=null 表示新增场景无旧值，跨项目方法签名不可改
        entity.ConfigJson = ObjectStorageConfigNormalizer.Normalize(_schemaProvider, provider, input.ConfigJson ?? string.Empty, null);
#pragma warning restore CS8625
        // 凭证静态加密收口：规范化之后、落库之前对 schema 敏感字段加密
        entity.ConfigJson = ObjectStorageConfigCrypto.EncryptConfigJson(provider, entity.ConfigJson);

        await ActiveConfigTransitionLock.WaitAsync();
        try
        {
            var tran = await Repository.Context.Ado.UseTranAsync(async () =>
            {
                if (entity.IsEnabled == true)
                {
                    await DeactivateOthersAsync(entity.Id);
                }

                await Repository.InsertAsync(entity);
            });
            if (!tran.IsSuccess)
            {
                throw BusinessError.Oh("保存对象存储配置失败：" + (tran.ErrorException?.Message ?? tran.ErrorMessage));
            }
        }
        finally
        {
            ActiveConfigTransitionLock.Release();
        }

        return entity.Adapt<ObjectStorageConfigResponse>();
    }

    /// <summary>
    /// 更新配置。Provider 必须与既有记录一致；ConfigJson 规范化（****** 沿用旧值）；启用时事务停用其它。
    /// </summary>
    [DisplayName("更新对象存储配置")]
    public override async Task UpdateAsync(UpdateObjectStorageConfigRequest input)
    {
        var entity = await Repository.GetFirstAsync(e => e.Id == input.Id);
        if (entity == null)
        {
            throw BusinessError.Oh("对象存储配置不存在");
        }

        var provider = NormalizeProvider(input.Provider);
        if (!string.Equals(provider, entity.Provider, StringComparison.OrdinalIgnoreCase))
        {
            throw BusinessError.Oh("存储提供商不可变更，如需切换请新建配置");
        }

        entity.PathTemplate = input.PathTemplate;
        entity.MaxFileSizeBytes = input.MaxFileSizeBytes;
        entity.AllowedContentTypesJson = input.AllowedContentTypesJson;
        entity.EnableMd5 = input.EnableMd5;
        entity.IsEnabled = input.IsEnabled;
        entity.Remark = input.Remark;
        entity.ConfigJson = ObjectStorageConfigNormalizer.Normalize(_schemaProvider, entity.Provider, input.ConfigJson ?? string.Empty, entity.ConfigJson);
        // 凭证静态加密收口：Normalize 的 ****** 保留语义从旧值（密文）取回的仍是密文，Encrypt 幂等跳过；新明文字段在此加密
        entity.ConfigJson = ObjectStorageConfigCrypto.EncryptConfigJson(entity.Provider, entity.ConfigJson);
        entity.RowVersion = input.RowVersion;

        await ActiveConfigTransitionLock.WaitAsync();
        try
        {
            var tran = await Repository.Context.Ado.UseTranAsync(async () =>
            {
                if (entity.IsEnabled == true)
                {
                    await DeactivateOthersAsync(entity.Id);
                }

                await Repository.AsUpdateable(entity)
                                .IncludeVersionedColumns(e => new
                                {
                                    e.PathTemplate,
                                    e.MaxFileSizeBytes,
                                    e.AllowedContentTypesJson,
                                    e.EnableMd5,
                                    e.IsEnabled,
                                    e.Remark,
                                    e.ConfigJson,
                                    e.RowVersion,
                                })
                                .ExecuteCommandWithOptLockAsync(true);
            });
            if (!tran.IsSuccess)
            {
                throw BusinessError.Oh("更新对象存储配置失败：" + (tran.ErrorException?.Message ?? tran.ErrorMessage));
            }
        }
        finally
        {
            ActiveConfigTransitionLock.Release();
        }
    }

    /// <summary>
    /// 分页查询，ConfigJson 整体脱敏。
    /// </summary>
    [HttpPost(CrudActionRoutes.Page)]
    [ApiDescriptionSettings(Name = "Page")]
    [DisplayName("分页查询对象存储配置")]
    public override async Task<SqlSugarPagedList<ObjectStorageConfigResponse>> PageAsync(PageObjectStorageConfigRequest input)
    {
        var result = await base.PageAsync(input);
        foreach (var item in result.Items)
        {
            item.ConfigJson = SensitiveFieldMask.MaskValue;
        }

        return result;
    }

    /// <summary>
    /// 详情，ConfigJson 字段级脱敏（仅敏感字段替换为 ******）。
    /// </summary>
    [HttpGet(CrudActionRoutes.Detail)]
    [ApiDescriptionSettings(Name = "Detail")]
    [DisplayName("查看对象存储配置详情")]
    public override async Task<ObjectStorageConfigResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        var entity = await Repository.GetFirstAsync(e => e.Id == input.Id);
        if (entity == null)
        {
            throw BusinessError.Oh("对象存储配置不存在");
        }

        entity.ConfigJson = ObjectStorageConfigNormalizer.MaskFields(_schemaProvider, entity.Provider, entity.ConfigJson);
        return entity.Adapt<ObjectStorageConfigResponse>();
    }

    /// <summary>
    /// 获取所有支持的存储提供商清单。
    /// </summary>
    [HttpGet]
    [ApiDescriptionSettings(Name = "Providers")]
    public List<ObjectStorageProviderItem> GetProviders()
    {
        return _schemaProvider.GetProviders();
    }

    /// <summary>
    /// 获取指定提供商的配置字段 Schema。
    /// </summary>
    [HttpGet]
    [ApiDescriptionSettings(Name = "Schema")]
    public ObjectStorageConfigSchema GetSchema([FromQuery] string provider)
    {
        var normalized = NormalizeProvider(provider);
        return _schemaProvider.GetSchema(normalized);
    }

    /// <summary>
    /// 使用已保存配置测试连通性（不回显凭证）。
    /// </summary>
    [HttpGet]
    [ApiDescriptionSettings(Name = "TestConnection")]
    public async Task<bool> TestConnectionAsync([FromQuery] BaseIdRequest input)
    {
        var entity = await Repository.GetFirstAsync(e => e.Id == input.Id);
        if (entity == null)
        {
            throw BusinessError.Oh("对象存储配置不存在");
        }

        if (!_adapterFactory.TryResolve(entity.Provider, out var adapter))
        {
            throw BusinessError.Oh("不支持的存储提供商: " + entity.Provider);
        }

        var context = _adapterFactory.BuildContext(entity.Provider, ObjectStorageConfigCrypto.DecryptConfigJson(entity.Provider, entity.ConfigJson), entity.PathTemplate);
        return await adapter.TestConnectionAsync(context, default);
    }

    private async Task DeactivateOthersAsync(long currentId)
    {
        await Repository.AsUpdateable()
                        .SetColumns(e => new ObjectStorageConfigEntity { IsEnabled = false, })
                        .Where(e => e.IsEnabled == true && e.Id != currentId)
                        .ExecuteCommandAsync();
    }

    private static void EnsureProviderRegistered(string provider)
    {
        if (!ObjectStorageProviderRegistry.TryGet(provider, out _))
        {
            throw BusinessError.Oh("不支持的存储提供商: " + provider);
        }
    }

    private static string NormalizeProvider(string provider)
    {
        return (provider ?? string.Empty).Trim().ToLowerInvariant();
    }
}
#pragma warning restore CS8604, CS8629
