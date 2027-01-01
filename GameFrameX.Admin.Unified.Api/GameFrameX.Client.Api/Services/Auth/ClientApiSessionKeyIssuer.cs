using GameFrameX.Application.ClientDelivery.Security.KeyRing;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Client.Api.Services.Auth;

/// <summary>
/// 登录期会话密钥签发服务。
/// <para>每次登录生成一把 Kid 会话密钥写入会话密钥环（<see cref="SessionKeyEntity"/>，AES-256-GCM 信封对称密钥），
/// NotBefore=now、Expire 与 AccessToken 到期时间对齐，随登录响应一次性回显 Kid/Secret。</para>
/// <para>Kid 使用随机标识；Secret 复用管理面 <see cref="KeyRingGenerator"/> 的安全随机源。</para>
/// </summary>
public sealed class ClientApiSessionKeyIssuer
{
    private readonly SqlSugarRepository<SessionKeyEntity> _repository;

    /// <summary>
    ///
    /// </summary>
    /// <param name="repository">会话密钥仓储（主库）。</param>
    public ClientApiSessionKeyIssuer(SqlSugarRepository<SessionKeyEntity> repository)
    {
        _repository = repository;
    }

    /// <summary>
    /// 签发一把 per-session 会话密钥并落库，同时懒清理主库已过期密钥。
    /// </summary>
    /// <param name="expireAtUnixSeconds">到期时间（Unix 秒），与 AccessToken ExpireTime 对齐。</param>
    /// <param name="applicationId">服务端确认的应用归属；不得使用零值或请求头猜测。</param>
    /// <param name="sessionKeyId">会话密钥标识；缺省时随机生成。</param>
    /// <param name="packageId">登录请求体声明并已核对的分包，写入会话绑定；之后的支付请求必须携带同一分包。</param>
    public async Task<ClientApiSessionKeyIssueResponse> IssueAsync(long expireAtUnixSeconds, long applicationId, string? sessionKeyId = null, long? packageId = null)
    {
        if (applicationId <= 0)
        {
            throw new BadHttpRequestException("缺少可信应用上下文", 403);
        }

        var now = TimerHelper.UnixTimeSeconds();

        // ponytail: 每次登录插一行，过期行（ExpireTime < now）靠下一次登录签发顺带硬删；
        // 若登录频次高到清理追不上堆积，需升级为定时清理任务。硬删不触碰禁用/已软删行（连接级查询过滤器自动叠加）。
        await _repository.AsDeleteable()
            .Where(e => e.ApplicationId == applicationId && e.ExpireTime != null && e.ExpireTime < now)
            .ExecuteCommandAsync();

        var plainSecret = KeyRingGenerator.GenerateSecret();
        var entity = new SessionKeyEntity
        {
            ApplicationId = applicationId,
            Kid = sessionKeyId ?? Guid.NewGuid().ToString("N"),
            PackageId = packageId,
            Secret = Core.Service.Business.SecretCrypto.Encrypt(plainSecret) ?? string.Empty,
            NotBeforeTime = now,
            ExpireTime = expireAtUnixSeconds,
            IsEnabled = true,
            Remark = "C7 auto-issue on login"
        };
        if (!await _repository.InsertAsync(entity))
        {
            throw new InvalidOperationException("会话密钥写入失败");
        }

        // 登录响应一次性回显明文（库内密文，响应明文，与 Admin Add/Rotate 同构）
        return new ClientApiSessionKeyIssueResponse(entity.Kid, plainSecret, expireAtUnixSeconds);
    }
}