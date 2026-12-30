using GameFrameX.Core.Service.Application;
using System.Security.Cryptography;
using GameFrameX.Foundation.Logger;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Application.ClientDelivery.LoginTicket.GameLoginTicketKey.Dto;
using GameFrameX.Core.Service.Business;
using GameFrameX.Core.Service.User;

#pragma warning disable CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.ClientDelivery.LoginTicket.GameLoginTicketKey;

/// <summary>
/// Game 登录票据签名密钥管理服务。
/// <para>私钥永不回显：所有输出仅含公钥与元数据。密钥由系统签发或手动轮换生成，不支持手动新增 / 删除。</para>
/// <para>作用域：主库。</para>
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 114)]
public class GameLoginTicketKeyService : BaseService<GameLoginTicketKeyEntity>
{
    private readonly CurrentUserContext _currentUserContext;

    public GameLoginTicketKeyService(SqlSugarRepository<GameLoginTicketKeyEntity> repository, CurrentUserContext currentUserContext)
        : base(repository)
    {
        _currentUserContext = currentUserContext;
    }

    /// <summary>
    /// 分页查询签名密钥（仅公钥与元数据，私钥永不回显）。
    /// </summary>
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    [HttpPost("page")]
    [ApiDescriptionSettings(Name = "Page")]
    [DisplayName("分页查询登录票据密钥")]
    public async Task<SqlSugarPagedList<GameLoginTicketKeyResponse>> PageAsync(PageGameLoginTicketKeyRequest input)
    {
        var applicationId = await ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameLoginTicketKey/page");
        return await Repository.AsQueryable()
                               .Where(u => u.ApplicationId == applicationId)
                               .Where(u => u.IsDeleted == false)
                               .WhereIF(input.IsActive.HasValue, u => u.IsEnabled == input.IsActive.Value)
                               .OrderBy(u => u.CreatedTime, OrderByType.Desc)
                               .Select<GameLoginTicketKeyResponse>()
                               .ToPagedListAsync(input.Page, input.PageSize);
    }

    /// <summary>
    /// 密钥详情（仅公钥与元数据，私钥永不回显）。
    /// </summary>
    [HttpGet("detail")]
    [ApiDescriptionSettings(Name = "Detail")]
    [DisplayName("查看登录票据密钥详情")]
    public async Task<GameLoginTicketKeyResponse> DetailAsync([FromQuery] BaseIdRequest input)
    {
        var applicationId = await ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameLoginTicketKey/detail", "GET");
        var entity = await Repository.AsQueryable().FirstAsync(u => u.Id == input.Id && u.ApplicationId == applicationId && u.IsDeleted == false);
        if (entity == null)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        return entity.Adapt<GameLoginTicketKeyResponse>();
    }

    /// <summary>
    /// 手动轮换：立即生成新 key（ExpireTime 为 null 则永不过期）；
    /// 旧 key 打 RotatedTime 标记并收窄到期时间到退场时刻（默认 now + 7 天、上限 now + 30 天），
    /// 到点被生效查询自然排除——轮换后旧公钥在退场窗口内仍可验签在途票据，窗口外自然退场。
    /// </summary>
    [HttpPost("rotate")]
    [ApiDescriptionSettings(Name = "Rotate")]
    [DisplayName("轮换登录票据密钥")]
    public async Task RotateAsync(GameLoginTicketKeyRotateRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameLoginTicketKey/rotate");
        var now = TimerHelper.UnixTimeSeconds();
        var oldKeyExpireTime = input.OldKeyExpireTime ?? now + OldKeyDefaultExpireSeconds;
        if (oldKeyExpireTime <= now)
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
        }

        if (oldKeyExpireTime > now + OldKeyMaxExpireSeconds)
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
        }

        using (var rsa = RSA.Create(2048))
        {
            var entity = new GameLoginTicketKeyEntity
            {
                ApplicationId = applicationId,
                Kid = $"admin-rotate-{TimerHelper.TimestampSecondsToDateTime(now, true):yyyyMMddHHmmss}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant()}",
                Algorithm = "RS256",
                PrivateKeyPem = SecretCrypto.Encrypt(rsa.ExportPkcs8PrivateKeyPem()) ?? string.Empty,
                PublicKeyPem = rsa.ExportSubjectPublicKeyInfoPem(),
                NotBeforeTime = now,
                ExpireTime = input.ExpireTime,
                IsEnabled = true,
                Remark = "Admin 手动轮换生成",
            };
            await Repository.InsertAsync(entity);
            await MarkOldKeyRotatedAsync(applicationId, entity.Id, now, oldKeyExpireTime);

            // 审计：密钥生命周期操作结构化审计行；DB 操作日志管线断链期先落应用日志，管线修复后统一接入
            LogHelper.Info($"[KeyAudit] action=TicketKeyRotate newKid={entity.Kid} oldKeyExpireTime={oldKeyExpireTime} operator={_currentUserContext.Account}");
        }
    }

    /// <summary>
    /// 旧钥退场默认窗口：7 天。
    /// </summary>
    public const int OldKeyDefaultExpireSeconds = 7 * 24 * 3600;

    /// <summary>
    /// 旧钥退场上限窗口：30 天（对齐票据固定到期 30 天上限口径）。
    /// </summary>
    public const int OldKeyMaxExpireSeconds = 30 * 24 * 3600;

    /// <summary>
    /// 标记旧钥退场：最新一把未标记的生效旧钥打 RotatedTime=now 并收窄 ExpireTime（与传输签名密钥环 MarkOldKeyRotatedAsync 同模型）。
    /// </summary>
    private async Task MarkOldKeyRotatedAsync(long applicationId, long newKeyId, long now, long oldKeyExpireTime)
    {
        var oldKey = await Repository.AsQueryable()
                                     .Where(e => e.ApplicationId == applicationId)
                                     .Where(e => e.Id != newKeyId && e.IsDeleted == false && e.IsEnabled == true && e.RotatedTime == null
                                                 && (e.ExpireTime == null || e.ExpireTime > now))
                                     .OrderByDescending(e => e.CreatedTime)
                                     .OrderByDescending(e => e.Id)
                                     .FirstAsync();
        if (oldKey == null)
        {
            return;
        }

        oldKey.RotatedTime = now;
        oldKey.ExpireTime = oldKeyExpireTime;
        await Repository.AsUpdateable(oldKey).UpdateColumns(e => new { e.RotatedTime, e.ExpireTime, }).ExecuteCommandAsync();
    }

    /// <summary>
    /// 启用密钥。
    /// </summary>
    [HttpPost("enable")]
    [ApiDescriptionSettings(Name = "Enable")]
    [DisplayName("启用登录票据密钥")]
    public async Task EnableAsync(BaseIdRequest input)
    {
        await SetEnabledAsync(input.Id, true);
    }

    /// <summary>
    /// 禁用密钥。
    /// </summary>
    [HttpPost("disable")]
    [ApiDescriptionSettings(Name = "Disable")]
    [DisplayName("停用登录票据密钥")]
    public async Task DisableAsync(BaseIdRequest input)
    {
        await SetEnabledAsync(input.Id, false);
    }

    /// <summary>
    /// 禁止删除签名密钥：历史 key 是 Server 验签在途票据的依据，删除会导致验签失败；请改用禁用或轮换。
    /// </summary>
    [DisplayName("删除登录票据密钥")]
    [HttpPost(CrudActionRoutes.Delete)]
    [ApiDescriptionSettings(Name = "Delete")]
    public async Task DeleteAsync(BaseDeleteRequest input)
    {
        await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameLoginTicketKey/delete");
        throw BusinessError.Oh(PlatformConfigErrorCode.SigningKeyDeletionForbidden);
    }

    private async Task SetEnabledAsync(long id, bool enabled)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context,
            enabled ? "api/gameLoginTicketKey/enable" : "api/gameLoginTicketKey/disable");
        var entity = await Repository.AsQueryable().ClearFilter()
            .FirstAsync(e => e.Id == id && e.ApplicationId == applicationId && e.IsDeleted == false);
        ApplicationMutationGuard.RequireSameApplication(applicationId, entity?.ApplicationId);
        if (entity == null)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.SigningKeyMissing);
        }

        entity.IsEnabled = enabled;
        await Repository.AsUpdateable(entity).UpdateColumns(e => new { e.IsEnabled, }).ExecuteCommandAsync();
    }
}
#pragma warning restore CS8629
