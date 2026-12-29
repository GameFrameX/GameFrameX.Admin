using GameFrameX.Core.Service.Application;
using GameFrameX.Application.ClientDelivery.Security.KeyRing;
using GameFrameX.Application.ClientDelivery.Security.SessionKey.Dto;
using GameFrameX.Core.Service.Base;
using GameFrameX.Core.Service;

namespace GameFrameX.Application.ClientDelivery.Security.SessionKey;

/// <summary>
/// App 会话密钥环管理服务（change server-envelope-middleware； 登录自动签发见 Client.Api 的 ClientApiSessionKeyIssuer）。
/// <para>密钥明文仅服务端随机生成（不接受外部提交，避免弱密钥入环），仅 AddAsync/RotateAsync 响应一次性回显；
/// 列表/详情一律脱敏 ******；实体禁删（历史 key 是在途加密信封的解密依据），退场走 DisableAsync 或租约到期。</para>
/// <para>作用域：主库。路由前缀 /api/sessionKey。</para>
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 114)]
public class SessionKeyService : KeyRingService<SessionKeyEntity, SessionKeyResponse, SessionKeyRevealResponse>
{
    public SessionKeyService(SqlSugarRepository<SessionKeyEntity> repository)
        : base(repository, "api/sessionKey", "session", "会话密钥")
    {
    }

    /// <summary>
    /// 分页查询会话密钥（元数据，密钥固定脱敏 ******，明文永不回显）。
    /// </summary>
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    [HttpPost(CrudActionRoutes.Page)]
    [ApiDescriptionSettings(Name = "Page")]
    [DisplayName("分页查询会话密钥")]
    public Task<SqlSugarPagedList<SessionKeyResponse>> PageAsync(PageSessionKeyRequest input)
        => ReadPageAsync(input);

    /// <summary>
    /// 新增会话密钥：服务端随机生成 Kid + AES 密钥明文，响应一次性回显。
    /// <para>适合为同一应用并行放置多把 key（多版本客户端各持一把互不影响）；多版本客户端共用主库密钥环。</para>
    /// </summary>
    [HttpPost(CrudActionRoutes.Add)]
    [ApiDescriptionSettings(Name = "Add")]
    [DisplayName("新增会话密钥")]
    public Task<SessionKeyRevealResponse> AddAsync(SessionKeyAddRequest input)
        => AddKeyAsync(input.NotBeforeTime, input.ExpireTime, input.Remark);

    /// <summary>
    /// 查询单条会话密钥元数据（密钥脱敏 ******）。
    /// </summary>
    [HttpGet(CrudActionRoutes.Detail)]
    [ApiDescriptionSettings(Name = "Detail")]
    [DisplayName("查看会话密钥详情")]
    public async Task<SessionKeyResponse> DetailAsync(BaseIdRequest input)
    {
        var applicationId = await ApplicationReadGuard.RequireAsync(Repository.Context, "api/sessionKey/detail", "GET");
        var item = await Repository.AsQueryable()
                                   .Where(u => u.ApplicationId == applicationId)
                                   .Where(u => u.IsDeleted == false && u.Id == input.Id)
                                   .Select<SessionKeyResponse>()
                                   .FirstAsync();
        if (item == null)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        // SqlSugar 按列名投影会带出密文，此处强制重置为脱敏占位
        item.Secret = SensitiveFieldMask.MaskValue;
        return item;
    }

    /// <summary>
    /// 轮换会话密钥（双活语义）：新插一把立即生效的 key，旧 key 不禁用不删除 ——
    /// 新旧在旧 key 到期/禁用前同时可解密，客户端可在双活窗口内任意时刻切换，切换零中断。
    /// <para>当前最新生效 key 会被打 RotatedTime 标记（纯元数据，不影响解密）；
    /// 可选同时收窄旧 key 到期时间（OldKeyExpireTime）以控制双活窗口长度。</para>
    /// </summary>
    [HttpPost("rotate")]
    [ApiDescriptionSettings(Name = "Rotate")]
    [DisplayName("轮换会话密钥")]
    public Task<SessionKeyRevealResponse> RotateAsync(SessionKeyRotateRequest input)
        => RotateKeyAsync(input.OldKeyExpireTime, input.Remark);

    /// <summary>
    /// 启用密钥。
    /// </summary>
    [HttpPost("enable")]
    [ApiDescriptionSettings(Name = "Enable")]
    [DisplayName("启用会话密钥")]
    public Task EnableAsync(BaseIdRequest input)
        => SetEnabledAsync(input.Id, true);

    /// <summary>
    /// 禁用密钥：立即拒用该 key 的信封（60105），不影响同应用其余 key（单 key 失效不殃及全应用）。
    /// </summary>
    [HttpPost("disable")]
    [ApiDescriptionSettings(Name = "Disable")]
    [DisplayName("停用会话密钥")]
    public Task DisableAsync(BaseIdRequest input)
        => SetEnabledAsync(input.Id, false);

    /// <summary>
    /// 续租：仅更新到期时间（null = 改为永不过期），不产生新密钥、不改动 Kid 与明文。
    /// <para>典型用途：RotateAsync 后客户端切换进度不及预期，延长旧 key 双活窗口。</para>
    /// </summary>
    [HttpPost("renew")]
    [ApiDescriptionSettings(Name = "Renew")]
    [DisplayName("续期会话密钥")]
    public Task RenewAsync(SessionKeyRenewRequest input)
        => RenewKeyAsync(input.Id, input.ExpireTime);

    /// <summary>
    /// 禁止删除会话密钥：历史 key 是在途加密信封与未升级客户端的解密依据，删除会直接打断存量流量；
    /// 请改用禁用（立即拒用）或到期退场（租约自然排除）。
    /// </summary>
    [DisplayName("删除会话密钥")]
    [HttpPost(CrudActionRoutes.Delete)]
    [ApiDescriptionSettings(Name = "Delete")]
    public Task DeleteAsync(BaseDeleteRequest input)
        => RejectDeletionAsync();
}
