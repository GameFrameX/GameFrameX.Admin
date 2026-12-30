using GameFrameX.Core.Authorization;
using GameFrameX.Application.Platform.Email.Dto;
using GameFrameX.Core.Service;
using GameFrameX.Core.Service.Business;
using GameFrameX.Email.Abstract;
using Microsoft.Extensions.Logging;

#pragma warning disable CS8604, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.Platform.Email;

/// <summary>
/// 平台系统邮件 Provider 配置管理服务。
/// <para>主库 / SuperAdmin-only；与业务邮件（<c>EmailConfigEntity</c>）分域，禁止互相 fallback。</para>
/// <para>敏感字段（UserName / Password / SecretId / SecretKey）输出脱敏 <c>******</c>；更新时回传 <c>******</c> 保留原值。</para>
/// <para>调用方必须显式传入 <c>SystemEmailPurpose</c>；缺配置时 <see cref="SendTestEmailAsync"/> 与 <c>SystemMessageService.SendEmailAsync</c> 均返回明确错误，禁止静默成功。</para>
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 105)]
[PlatformScoped]
public class SystemEmailProviderService
    : GenericCrudService<GameFrameX.Entity.System.SystemEmailProviderEntity,
        AddSystemEmailProviderRequest, UpdateSystemEmailProviderRequest,
        SystemEmailProviderResponse, PageSystemEmailProviderRequest>
{
    private readonly ILogger<SystemEmailProviderService> _logger;

    public SystemEmailProviderService(SqlSugarRepository<GameFrameX.Entity.System.SystemEmailProviderEntity> repository,
        ILogger<SystemEmailProviderService> logger)
        : base(repository)
    {
        _logger = logger;
    }

    protected override ISugarQueryable<SystemEmailProviderResponse> BuildPageQuery(PageSystemEmailProviderRequest input)
    {
        var searchKey = input.SearchKey?.Trim();
        // superadmin 上下文会跳过全局 QueryFilter（SqlSugarSetup 超管豁免），
        // 软删除行会漏进列表；与 GenericCrudService 默认 BuildPageQuery 一致显式过滤
        return Repository.AsQueryable()
                         .Where(u => u.IsDeleted == false)
                         .WhereIF(!string.IsNullOrWhiteSpace(searchKey), u =>
                                      (u.DefaultFromEmail ?? string.Empty).Contains(searchKey) ||
                                      (u.Remark ?? string.Empty).Contains(searchKey))
                         .WhereIF(input.Purpose.HasValue, u => u.Purpose == input.Purpose.Value)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.Provider), u => u.Provider == input.Provider)
                         .WhereIF(input.IsActive.HasValue, u => u.IsEnabled == input.IsActive.Value)
                         .Select<SystemEmailProviderResponse>();
    }

    protected override Task InsertEntityAsync(GameFrameX.Entity.System.SystemEmailProviderEntity entity) => Repository.InsertAsync(entity);

    protected override Task<int> UpdateEntityAsync(IUpdateable<GameFrameX.Entity.System.SystemEmailProviderEntity> update)
    {
        return update.IncludeVersionedColumns(e => new
        {
            e.Purpose,
            e.Provider,
            e.Host,
            e.Port,
            e.EnableSsl,
            e.UseDefaultCredentials,
            e.UserName,
            e.Password,
            e.Region,
            e.SecretId,
            e.SecretKey,
            e.DefaultFromEmail,
            e.DefaultFromName,
            e.DefaultToEmail,
            e.TemplateId,
            e.TemplateDataJson,
            e.Priority,
            e.IsEnabled,
            e.Remark,
        })
            .ExecuteCommandWithOptLockAsync(true);
    }

    protected override Task PrepareAddEntityAsync(AddSystemEmailProviderRequest input, MutationContext context)
    {
        PrepareProvider(context.CurrentEntity);
        return Task.CompletedTask;
    }

    protected override Task PrepareUpdateEntityAsync(UpdateSystemEmailProviderRequest input, MutationContext context)
    {
        var entity = context.CurrentEntity;
        var original = context.OriginalEntity!;
        entity.UserName = SensitiveFieldMask.PreserveIfMasked(input.UserName, original.UserName);
        entity.Password = SensitiveFieldMask.PreserveIfMasked(input.Password, original.Password);
        entity.SecretId = SensitiveFieldMask.PreserveIfMasked(input.SecretId, original.SecretId);
        entity.SecretKey = SensitiveFieldMask.PreserveIfMasked(input.SecretKey, original.SecretKey);
        PrepareProvider(entity);
        return Task.CompletedTask;
    }

    private static void PrepareProvider(GameFrameX.Entity.System.SystemEmailProviderEntity entity)
    {
        ValidateProviderRequiredFields(entity.Provider, entity.DefaultFromEmail, entity.Host, entity.Port, entity.SecretId, entity.SecretKey, entity.TemplateId);
        EncryptProviderSecrets(entity);
    }

    protected override void PreparePageResponse(SystemEmailProviderResponse response) => MaskSensitiveFields(response);

    protected override SystemEmailProviderResponse MissingDetail() => throw BusinessError.Oh(CommonErrorCode.RecordNotFound);

    /// <summary>
    /// 受权限控制的测试发送接口。
    /// <para>按当前 <c>Id</c> 读取配置，缺凭据或发送失败返回明确错误，不向 API 输出敏感字段。</para>
    /// </summary>
    [HttpPost]
    [ApiDescriptionSettings(Name = "SendTest")]
    public async Task<bool> SendTestEmailAsync(SystemEmailProviderTestSendRequest input)
    {
        if (input == null)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.TestEmailRequired);
        }

        if (input.Id <= 0)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.EmailIdentifierRequired);
        }

        var entity = await Repository.GetFirstAsync(e => e.Id == input.Id && e.IsEnabled == true);
        if (entity == null)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.EmailUnavailable);
        }

        EmailSendResult result;
        try
        {
            result = await SystemEmailDispatcher.SendAsync(entity, input.ReceiverEmail, input.Subject, input.Body);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "平台系统邮件测试发送失败：purpose={Purpose}, provider={Provider}, receiver={Receiver}", entity.Purpose, entity.Provider, input.ReceiverEmail);
            throw BusinessError.Oh(SystemErrorCode.SystemEmailTestSendFailed);
        }

        if (!result.IsSuccess)
        {
            _logger.LogError("平台系统邮件测试发送失败：purpose={Purpose}, provider={Provider}, receiver={Receiver}, reason={Reason}", entity.Purpose, entity.Provider, input.ReceiverEmail, result.FailureReason);
            throw BusinessError.Oh(SystemErrorCode.SystemEmailTestSendFailed);
        }

        return true;
    }

    /// <summary>
    /// 对实体进行敏感字段脱敏（输出前调用）：非空值替换为占位符，空值保持为空。
    /// </summary>
    private static void MaskSensitiveFields(SystemEmailProviderResponse output)
    {
        if (output == null)
        {
            return;
        }

        output.UserName = SensitiveFieldMask.MaskIfNotEmpty(output.UserName);
        output.Password = SensitiveFieldMask.MaskIfNotEmpty(output.Password);
        output.SecretId = SensitiveFieldMask.MaskIfNotEmpty(output.SecretId);
        output.SecretKey = SensitiveFieldMask.MaskIfNotEmpty(output.SecretKey);
    }

    /// <summary>
    /// 凭证敏感字段落库前静态加密（<see cref="SecretCrypto"/> 收口）：新明文加密为 <c>enc:sec:v1:</c> 密文，
    /// <see cref="SensitiveFieldMask.PreserveIfMasked"/> 保留的库中旧值已是密文则幂等透传。
    /// </summary>
    private static void EncryptProviderSecrets(GameFrameX.Entity.System.SystemEmailProviderEntity entity)
    {
        entity.UserName = SecretCrypto.Encrypt(entity.UserName);
        entity.Password = SecretCrypto.Encrypt(entity.Password);
        entity.SecretId = SecretCrypto.Encrypt(entity.SecretId);
        entity.SecretKey = SecretCrypto.Encrypt(entity.SecretKey);
    }

    /// <summary>
    /// 校验 Provider 必填字段；SMTP 必须提供主机和端口，腾讯云 SES 必须提供 SecretId/SecretKey/TemplateId。
    /// </summary>
    private static void ValidateProviderRequiredFields(string provider, string? defaultFromEmail, string? host, int? port, string? secretId, string? secretKey, ulong? templateId)
    {
        if (string.IsNullOrWhiteSpace(defaultFromEmail))
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.SenderRequired);
        }

        if (string.Equals(provider, "Smtp", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(host))
            {
                throw BusinessError.Oh(PlatformConfigErrorCode.MailHostRequired);
            }

            if (!port.HasValue || port.Value <= 0)
            {
                throw BusinessError.Oh(PlatformConfigErrorCode.MailPortInvalid);
            }
        }

        if (string.Equals(provider, "TencentCloudSes", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(secretId) || string.IsNullOrWhiteSpace(secretKey))
            {
                throw BusinessError.Oh(PlatformConfigErrorCode.EmailCredentialsRequired);
            }

            if (!templateId.HasValue || templateId.Value == 0)
            {
                throw BusinessError.Oh(PlatformConfigErrorCode.EmailTemplateRequired);
            }
        }
    }
}
#pragma warning restore CS8604, CS8629
