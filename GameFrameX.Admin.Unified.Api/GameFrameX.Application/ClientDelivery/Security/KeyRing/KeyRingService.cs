using GameFrameX.Core.Service;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.Service.Base;
using GameFrameX.Core.Service.Business;
using GameFrameX.Entity.Base;
using GameFrameX.Foundation.Orm.Entity.Filter;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Application.ClientDelivery.Security.KeyRing;

/// <summary>密钥环的应用隔离、脱敏、签发、双活轮换和租约管理。</summary>
public abstract class KeyRingService<TEntity, TResponse, TReveal>
    : BaseService<TEntity>
    where TEntity : EntityBasic, IKeyRingEntity, new()
    where TResponse : class, IKeyMetadata, new()
    where TReveal : class, IKeyReveal, new()
{
    private readonly string _route;
    private readonly string _prefix;
    private readonly string _keyName;

    protected KeyRingService(SqlSugarRepository<TEntity> repository, string route, string prefix, string keyName)
        : base(repository)
    {
        _route = route;
        _prefix = prefix;
        _keyName = keyName;
    }

    protected async Task<SqlSugarPagedList<TResponse>> ReadPageAsync(BaseAppActivePageRequest input)
    {
        var applicationId = await ApplicationReadGuard.RequireAsync(Repository.Context, $"{_route}/page");
        var active = input.IsActive.GetValueOrDefault();
        // 管理员需要查询已禁用的密钥以便重新启用，保留应用与软删除隔离。
        var page = await Repository.AsQueryable().ClearFilter<ISafeEnabledFilter>()
                                   .Where(u => u.ApplicationId == applicationId)
                                   .Where(u => u.IsDeleted == false)
                                   .WhereIF(input.IsActive.HasValue, u => u.IsEnabled == active)
                                   .OrderBy(u => u.CreatedTime, OrderByType.Desc)
                                   .Select<TResponse>()
                                   .ToPagedListAsync(input.Page, input.PageSize);
        foreach (var item in page.Items)
        {
            // 按列投影后清除密文，禁止从查询接口返回凭据。
            item.Secret = SensitiveFieldMask.MaskValue;
        }

        return page;
    }

    protected async Task<TReveal> AddKeyAsync(long? start, long? expiration, string? remark)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, $"{_route}/add");
        var now = TimerHelper.UnixTimeSeconds();
        var notBefore = start ?? now;
        ValidateLease(notBefore, expiration, now);
        return await IssueAsync(applicationId, now, notBefore, expiration, remark ?? "Admin 手动新增");
    }

    protected async Task<TReveal> RotateKeyAsync(long? oldKeyExpireTime, string? remark)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, $"{_route}/rotate");
        var now = TimerHelper.UnixTimeSeconds();
        if (oldKeyExpireTime.HasValue && oldKeyExpireTime.Value <= now)
        {
            throw BusinessError.Oh("旧密钥到期时间必须晚于当前时间");
        }

        var issued = await IssueAsync(applicationId, now, now, null, remark ?? "Admin 手动轮换生成");
        await MarkOldKeyRotatedAsync(applicationId, issued.Id, now, oldKeyExpireTime);
        return issued;
    }

    private async Task<TReveal> IssueAsync(long applicationId, long now, long notBefore, long? expiration, string remark)
    {
        var plainSecret = KeyRingGenerator.GenerateSecret();
        var entity = new TEntity
        {
            ApplicationId = applicationId,
            Kid = KeyRingGenerator.GenerateKid(_prefix, now),
            Secret = SecretCrypto.Encrypt(plainSecret) ?? string.Empty,
            NotBeforeTime = notBefore,
            ExpireTime = expiration,
            IsEnabled = true,
            Remark = remark,
        };
        if (!await Repository.InsertAsync(entity))
        {
            throw new InvalidOperationException($"{_keyName}写入失败");
        }

        return new TReveal
        {
            Id = entity.Id,
            Kid = entity.Kid,
            Secret = plainSecret,
            NotBeforeTime = entity.NotBeforeTime,
            ExpireTime = entity.ExpireTime,
        };
    }

    protected async Task RenewKeyAsync(long id, long? expiration)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, $"{_route}/renew");
        var now = TimerHelper.UnixTimeSeconds();
        if (expiration.HasValue && expiration.Value <= now)
        {
            throw BusinessError.Oh("续租到期时间必须晚于当前时间");
        }

        var entity = await Repository.AsQueryable().ClearFilter()
            .FirstAsync(e => e.Id == id && e.ApplicationId == applicationId && e.IsDeleted == false);
        ApplicationMutationGuard.RequireSameApplication(applicationId, entity?.ApplicationId);
        if (entity == null)
        {
            throw BusinessError.Oh(CommonErrorCode.RecordNotFound);
        }

        entity.ExpireTime = expiration;
        await Repository.AsUpdateable(entity).UpdateColumns(e => new { e.ExpireTime, }).ExecuteCommandAsync();
    }

    protected async Task RejectDeletionAsync()
    {
        await ApplicationMutationGuard.RequireAsync(Repository.Context, $"{_route}/delete");
        throw BusinessError.Oh($"{_keyName}不允许删除，请改用禁用或轮换");
    }

    /// <summary>
    /// 双活收尾：给当前最新生效 key 打轮换标记；可选同时改其到期时间收窄双活窗口。
    /// <para>只挑「启用 + 未被轮换过」的最新一把（排除本轮刚插入的新 key —— CreatedTime 为秒级，
    /// 同秒内排序无法区分新旧），不动已禁用/已过期的历史 key。</para>
    /// </summary>
    private async Task MarkOldKeyRotatedAsync(long applicationId, long newKeyId, long now, long? oldKeyExpireTime)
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
        if (oldKeyExpireTime.HasValue)
        {
            oldKey.ExpireTime = oldKeyExpireTime.Value;
        }

        await Repository.AsUpdateable(oldKey).UpdateColumns(e => new { e.RotatedTime, e.ExpireTime, }).ExecuteCommandAsync();
    }

    protected async Task SetEnabledAsync(long id, bool enabled)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context,
            enabled ? $"{_route}/enable" : $"{_route}/disable");
        var entity = await Repository.AsQueryable().ClearFilter()
            .FirstAsync(e => e.Id == id && e.ApplicationId == applicationId && e.IsDeleted == false);
        ApplicationMutationGuard.RequireSameApplication(applicationId, entity?.ApplicationId);
        if (entity == null)
        {
            throw BusinessError.Oh($"{_keyName}不存在");
        }

        entity.IsEnabled = enabled;
        await Repository.AsUpdateable(entity).UpdateColumns(e => new { e.IsEnabled, }).ExecuteCommandAsync();
    }

    /// <summary>
    /// 租约合法性校验：ExpireTime 若提供必须晚于当前时间且晚于 NotBeforeTime（生效区间非空）。
    /// </summary>
    private static void ValidateLease(long notBefore, long? expireTime, long now)
    {
        if (expireTime.HasValue && expireTime.Value <= now)
        {
            throw BusinessError.Oh("密钥到期时间必须晚于当前时间");
        }

        if (expireTime.HasValue && expireTime.Value <= notBefore)
        {
            throw BusinessError.Oh("密钥到期时间必须晚于生效时间");
        }
    }
}
