using GameFrameX.Core.Service.Business;
using GameFrameX.Entity.Business.Game;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePurchaseOrder.WeChatMiniGame;

/// <summary>
/// 微信小游戏会话的读写。session_key 只以密文落库，读取时解密；不写日志、不返回客户端。
/// </summary>
public interface IWeChatMiniGameSessionStore
{
    /// <summary>
    /// 读取该账号在指定应用与环境下最近一次有效的会话。
    /// </summary>
    /// <param name="applicationId">应用主键 / Application primary key</param>
    /// <param name="environment">交易环境 / Trade environment</param>
    /// <param name="userId">玩家账号主键 / Player account primary key</param>
    /// <param name="cancellationToken">取消令牌 / Cancellation token</param>
    /// <returns>会话；不存在或已过期返回 null / Session, or null when absent or expired</returns>
    Task<WeChatMiniGameSession?> FindLatestAsync(long applicationId, string environment, long userId, CancellationToken cancellationToken);

    /// <summary>
    /// 保存（或更新）会话。
    /// </summary>
    /// <param name="applicationId">应用主键 / Application primary key</param>
    /// <param name="environment">交易环境 / Trade environment</param>
    /// <param name="userId">玩家账号主键 / Player account primary key</param>
    /// <param name="openId">微信 openid / WeChat openid</param>
    /// <param name="sessionKey">明文 session_key（落库前加密）/ Plain session key, encrypted before storage</param>
    /// <param name="unionId">unionid / unionid</param>
    /// <param name="expiresAt">过期时刻 / Expiry time</param>
    /// <param name="cancellationToken">取消令牌 / Cancellation token</param>
    Task SaveAsync(long applicationId, string environment, long userId, string openId, string sessionKey, string unionId, long expiresAt,
        CancellationToken cancellationToken);
}
