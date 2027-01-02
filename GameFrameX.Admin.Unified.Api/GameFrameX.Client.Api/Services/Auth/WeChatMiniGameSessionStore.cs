using GameFrameX.Core.Logging;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Core.Service.Business;
using GameFrameX.Entity.Business.Game;
using SqlSugar;
using GameFrameX.Payment.WechatMiniGame;

namespace GameFrameX.Client.Api.Services.Auth;

/// <summary>
/// 基于主库的会话存储实现。
/// </summary>
public sealed class WeChatMiniGameSessionStore : IWeChatMiniGameSessionStore
{
    private readonly ISqlSugarClient _database;

    /// <summary>
    /// 创建实现。
    /// </summary>
    /// <param name="database">主库连接 / Main database connection</param>
    public WeChatMiniGameSessionStore(ISqlSugarClient database)
    {
        _database = database;
    }

    /// <inheritdoc />
    public async Task<WeChatMiniGameSession?> FindLatestAsync(long applicationId, long packageId, string wechatApplicationId, long userId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        ClientRequestTrace.Current?.Step("查询最新微信支付会话");
        var row = await _database.Queryable<GameWeChatMiniGameSessionEntity>()
            .Where(session => session.ApplicationId == applicationId && session.PackageId == packageId && session.WeChatApplicationId == wechatApplicationId && session.UserId == userId)
            .OrderByDescending(session => session.ExpiresAt)
            .FirstAsync(cancellationToken);
        ClientRequestTrace.Current?.Write($"会话记录存在={row != null} 已过期={row?.ExpiresAt <= now}");
        if (row == null || row.ExpiresAt <= now)
        {
            return null;
        }

        ClientRequestTrace.Current?.Step("检查会话密文");
        if (!SecretCrypto.IsEncrypted(row.SessionKeyCipherText))
        {
            return null;
        }

        ClientRequestTrace.Current?.Step("解密支付会话");
        var sessionKey = SecretCrypto.Decrypt(row.SessionKeyCipherText);
        if (string.IsNullOrEmpty(sessionKey))
        {
            return null;
        }

        return new WeChatMiniGameSession { OpenId = row.OpenId, SessionKey = sessionKey };
    }

    /// <inheritdoc />
    public async Task SaveAsync(long applicationId, long packageId, string wechatApplicationId, long userId, string openId, string sessionKey, string unionId, long expiresAt,
        CancellationToken cancellationToken)
    {
        ClientRequestTrace.Current?.Step("加密微信支付会话");
        var cipherText = SecretCrypto.Encrypt(sessionKey) ?? string.Empty;
        if (!SecretCrypto.IsEncrypted(cipherText) || cipherText == sessionKey)
        {
            throw new InvalidOperationException("渠道会话加密未配置");
        }

        Task<GameWeChatMiniGameSessionEntity> FindAsync()
        {
            return _database.Queryable<GameWeChatMiniGameSessionEntity>()
                .Where(session => session.ApplicationId == applicationId && session.PackageId == packageId && session.WeChatApplicationId == wechatApplicationId && session.OpenId == openId)
                .FirstAsync(cancellationToken);
        }

        ClientRequestTrace.Current?.Step("查询微信支付会话");
        var existing = await FindAsync();
        if (existing != null)
        {
            if (existing.UserId != userId)
            {
                throw new InvalidOperationException("渠道身份已绑定其他账号");
            }

            existing.SessionKeyCipherText = cipherText;
            existing.UnionId = string.IsNullOrEmpty(unionId) ? null : unionId;
            existing.ExpiresAt = expiresAt;
            existing.UpdateTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            ClientRequestTrace.Current?.Step("更新微信支付会话");
            await _database.Updateable(existing).ExecuteCommandAsync(cancellationToken);
            return;
        }

        try
        {
            ClientRequestTrace.Current?.Step("新增微信支付会话");
            await _database.Insertable(new GameWeChatMiniGameSessionEntity
            {
                ApplicationId = applicationId,
                PackageId = packageId,
                WeChatApplicationId = wechatApplicationId,
                UserId = userId,
                OpenId = openId,
                SessionKeyCipherText = cipherText,
                UnionId = string.IsNullOrEmpty(unionId) ? null : unionId,
                ExpiresAt = expiresAt
            }).ExecuteCommandAsync(cancellationToken);
        }
        catch (Exception ex) when (GamePlayerOrderStorage.IsUniqueViolation(ex))
        {
            ClientRequestTrace.Current?.Step("读取并发写入的微信支付会话");
            var winner = await FindAsync();
            if (winner == null || winner.UserId != userId)
            {
                throw new InvalidOperationException("渠道会话绑定冲突", ex);
            }

            ClientRequestTrace.Current?.Step("合并微信支付会话");
            await _database.Updateable<GameWeChatMiniGameSessionEntity>()
                .SetColumns(row => new GameWeChatMiniGameSessionEntity { SessionKeyCipherText = cipherText, UnionId = unionId, ExpiresAt = expiresAt })
                .Where(row => row.Id == winner.Id && row.UserId == userId && row.ExpiresAt <= expiresAt)
                .ExecuteCommandAsync(cancellationToken);
        }
    }
}