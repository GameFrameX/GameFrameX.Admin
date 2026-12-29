using GameFrameX.Core.Service.Application;
using System.ComponentModel;
using System.Security.Cryptography;
using GameFrameX.Foundation.Logger;
using GameFrameX.Application.ClientDelivery.ClientApiPolicy.Dto;
using GameFrameX.Core.Enum.Errors;
using GameFrameX.Core.Service;
using GameFrameX.Core.Service.Business;

#pragma warning disable CS8604, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.ClientDelivery.ClientApiPolicy;

/// <summary>
/// Client API 运行策略管理服务（四表合一：Token / 登录票据 / 区服输出 / 订单策略单页管理）。
/// <para>后台写入按应用独立维护运行策略，成员关系和动作权限在写入前重新校验。</para>
/// <para>敏感字段（SigningKey）承载 空值防护语义：新增空白自动生成 64-hex、更新空白与 <c>******</c> 同义保留原值；
/// 输出恒为脱敏占位；该密钥纯服务端内部使用，任何响应均不回显明文。</para>
/// <para>签名密钥以 <see cref="SecretCrypto"/> 密文落库：PreserveIfMasked 先换回库中原值（密文形态），
/// Encrypt 幂等跳过已密文值，新明文在落库前加密。</para>
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 112)]
public class ClientApiPolicyService
    : GenericCrudService<GameFrameX.Entity.Business.ClientApiConfig.ClientApiPolicyEntity,
        AddClientApiPolicyRequest, UpdateClientApiPolicyRequest,
        ClientApiPolicyResponse, PageClientApiPolicyRequest>
{
    /// <summary>
    /// 票据固定到期时间上限（秒）：30 天（决策口径）。
    /// </summary>
    private const long TicketExpireSecondsMax = 30L * 24 * 60 * 60;

    private readonly GameFrameX.Core.Service.User.CurrentUserContext _currentUserContext;

    public ClientApiPolicyService(SqlSugarRepository<GameFrameX.Entity.Business.ClientApiConfig.ClientApiPolicyEntity> repository,
                                              GameFrameX.Core.Service.User.CurrentUserContext currentUserContext)
        : base(repository)
    {
        _currentUserContext = currentUserContext;
    }

    /// <summary>
    /// 轮换策略签名密钥：生成新 64-hex 加密落库，旧值即刻作废——该密钥纯服务端内部使用，
    /// 无双轨需求（区别于 HMAC 密钥环/票据 RSA 的租约退场模型）。
    /// <para>响应不回显密钥（背景已论证：任何响应均不回显明文/密文）。</para>
    /// </summary>
    [HttpPost("rotate")]
    [ApiDescriptionSettings(Name = "Rotate")]
    [DisplayName("轮换 Client API 策略签名密钥")]
    public async Task RotateAsync(BaseIdRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/clientApiPolicy/rotate");
        var entity = await Repository.GetFirstAsync(e => e.Id == input.Id);
        ApplicationMutationGuard.RequireSameApplication(applicationId, entity?.ApplicationId);
        if (entity == null)
        {
            throw BusinessError.Oh(CommonErrorCode.RecordNotFound);
        }

        var plain = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        entity.SigningKey = SecretCrypto.Encrypt(plain) ?? string.Empty;
        entity.UpdateTime = TimerHelper.UnixTimeSeconds();
        await Repository.AsUpdateable(entity)
                        .UpdateColumns(e => new { e.SigningKey, e.UpdateTime, })
                        .ExecuteCommandAsync();

        // 审计：密钥生命周期操作结构化审计行；DB 操作日志管线断链期先落应用日志，管线修复后统一接入
        LogHelper.Info($"[KeyAudit] action=PolicySigningKeyRotate policyId={entity.Id} oldKeyRevoked=immediately operator={_currentUserContext.Account}");
    }

    protected override ISugarQueryable<ClientApiPolicyResponse> BuildPageQuery(PageClientApiPolicyRequest input)
    {
        var searchKey = input.SearchKey?.Trim();
        return Repository.AsQueryable()
                         .WhereIF(!string.IsNullOrWhiteSpace(searchKey), u => u.Remark.Contains(searchKey))
                         .WhereIF(input.IsActive.HasValue, u => u.IsEnabled == input.IsActive.Value)
                         .Select<ClientApiPolicyResponse>();
    }

    /// <summary>
    /// 新增当前授权应用的唯一运行策略。SigningKey 空白时服务端生成 64 位十六进制密钥。
    /// </summary>
    [DisplayName("新增 Client API 运行策略")]
    public override async Task<ClientApiPolicyResponse> AddAsync(AddClientApiPolicyRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/clientApiPolicy/add");
        await CheckUniqueScopeAsync(null);
        ValidateTicketExpireTime(input.TicketExpireTime);

        var entity = input.Adapt<GameFrameX.Entity.Business.ClientApiConfig.ClientApiPolicyEntity>();
        entity.SigningKey = ResolveSigningKeyForStorage(input.SigningKey, null);
        entity.ApplicationId = applicationId;
        entity.IsEnabled = true;
        await Repository.InsertAsync(entity);
        var response = entity.Adapt<ClientApiPolicyResponse>();
        // 与 Page/Detail 同口径：SigningKey 不出 wire（库内密文形态也不回显，掩码替代）
        response.SigningKey = SensitiveFieldMask.MaskValue;
        return response;
    }

    /// <summary>
    /// 更新运行策略。SigningKey 回传 <c>******</c> 或留空均保留原值（空白与掩码同义），新明文加密落库。
    /// </summary>
    [DisplayName("更新 Client API 运行策略")]
    public override async Task UpdateAsync(UpdateClientApiPolicyRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/clientApiPolicy/update");
        var entity = await Repository.GetFirstAsync(e => e.Id == input.Id);
        ApplicationMutationGuard.RequireSameApplication(applicationId, entity?.ApplicationId);
        if (entity == null)
        {
            {
                throw BusinessError.Oh(CommonErrorCode.RecordNotFound);
            }
        }

        await CheckUniqueScopeAsync(input.Id);
        ValidateTicketExpireTime(input.TicketExpireTime);

        entity.SigningKey = ResolveSigningKeyForStorage(input.SigningKey, entity.SigningKey);
        entity.LifetimeMinutes = input.LifetimeMinutes;
        entity.TicketExpireTime = input.TicketExpireTime;
        entity.EnableKeyAutoCreate = input.EnableKeyAutoCreate;
        entity.EnableReturnHttpManager = input.EnableReturnHttpManager;
        entity.EnableSandBoxRecharge = input.EnableSandBoxRecharge;
        entity.SignatureRequired = input.SignatureRequired;
        entity.DeviceProofRequired = input.DeviceProofRequired;
        entity.RiskPolicy = input.RiskPolicy;
        entity.Remark = input.Remark;
        entity.RowVersion = input.RowVersion;

        await Repository.AsUpdateable(entity)
                        .IncludeVersionedColumns(e => new
                        {
                            e.SigningKey,
                            e.LifetimeMinutes,
                            e.TicketExpireTime,
                            e.EnableKeyAutoCreate,
                            e.EnableReturnHttpManager,
                            e.EnableSandBoxRecharge,
                            e.SignatureRequired,
                            e.DeviceProofRequired,
                            e.RiskPolicy,
                            e.Remark,
                        })
                        .ExecuteCommandWithOptLockAsync(true);
    }

    /// <summary>
    /// 分页查询（敏感字段脱敏）。
    /// </summary>
    [HttpPost(CrudActionRoutes.Page)]
    [ApiDescriptionSettings(Name = "Page")]
    [DisplayName("分页查询 Client API 运行策略")]
    public override async Task<SqlSugarPagedList<ClientApiPolicyResponse>> PageAsync(PageClientApiPolicyRequest input)
    {
        var result = await base.PageAsync(input);
        foreach (var item in result.Items)
        {
            item.SigningKey = SensitiveFieldMask.MaskValue;
        }

        return result;
    }

    /// <summary>
    /// 详情（敏感字段脱敏）。
    /// </summary>
    [HttpGet(CrudActionRoutes.Detail)]
    [ApiDescriptionSettings(Name = "Detail")]
    [DisplayName("Client API 运行策略详情")]
    public override async Task<ClientApiPolicyResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        var entity = await InnerGetAsync(input);
        if (entity == null)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        entity.SigningKey = SensitiveFieldMask.MaskValue;
        return entity.Adapt<ClientApiPolicyResponse>();
    }

    /// <summary>
    /// 解析签名密钥最终落库值（+ 组合语义）。
    /// <para>新增：空白 → CSPRNG 生成 64-hex；非空明文透传。</para>
    /// <para>更新：<c>******</c> 或空白 → 保留库中原值（密文形态）；新明文透传。</para>
    /// <para>最终值经 <see cref="SecretCrypto.Encrypt"/>：明文加密为 <c>enc:sec:v1:</c> 密文，已密文值幂等透传。</para>
    /// </summary>
    private static string ResolveSigningKeyForStorage(string? inputKey, string? storedKey)
    {
        string plain;
        if (SensitiveFieldMask.IsMasked(inputKey) || string.IsNullOrWhiteSpace(inputKey))
        {
            if (string.IsNullOrEmpty(storedKey))
            {
                // 新增（无库中原值）或库中为空：空白提交 → 服务端生成 64-hex（CSPRNG 32 字节，与传输签名/会话密钥同源风格）
                plain = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            }
            else
            {
                // 保留库中原值：明文形态（存量）或密文形态（加密后）均由 Encrypt 幂等处理
                plain = storedKey;
            }
        }
        else
        {
            plain = inputKey.Trim();
        }

        return SecretCrypto.Encrypt(plain) ?? string.Empty;
    }

    /// <summary>
    /// 校验当前应用未软删运行策略唯一性，停用策略仍占有本应用的配置范围。
    /// </summary>
    private async Task CheckUniqueScopeAsync(long? excludeId)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context,
            excludeId.HasValue ? "api/clientApiPolicy/update" : "api/clientApiPolicy/add");
        var exists = excludeId.HasValue
                         ? await Repository.AsQueryable().ClearFilter().AnyAsync(x => x.ApplicationId == applicationId && x.IsDeleted == false && x.Id != excludeId.Value)
                         : await Repository.AsQueryable().ClearFilter().AnyAsync(x => x.ApplicationId == applicationId && x.IsDeleted == false);
        if (exists)
        {
            throw BusinessError.Oh(CommonErrorCode.RecordAlreadyExists, "Client API 运行策略已存在");
        }
    }

    /// <summary>
    /// 校验票据固定到期时间：0 放行（永不过期）；非 0 必须晚于当前时间且不超过 30 天。
    /// </summary>
    private static void ValidateTicketExpireTime(long ticketExpireTime)
    {
        if (ticketExpireTime == 0)
        {
            return;
        }

        var now = TimerHelper.UnixTimeSeconds();
        if (ticketExpireTime <= now)
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, "票据到期时间必须晚于当前时间");
        }

        if (ticketExpireTime > now + TicketExpireSecondsMax)
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, "票据到期时间不能超过 30 天");
        }
    }
}
#pragma warning restore CS8604, CS8629
