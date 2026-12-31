using GameFrameX.Entity.Base;

namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// 玩家在 Admin 侧的微信小游戏会话凭据：verified openid 与 session_key 的绑定。
/// session_key 以服务端密钥加密落库，只用于计算虚拟支付的用户登录态签名；不返回客户端、不写日志。
/// </summary>
[SugarTable(null, "玩家直连订单微信小游戏会话")]
[SugarIndex("ux_game_wechat_mini_game_session", nameof(ApplicationId), OrderByType.Asc, nameof(PackageId), OrderByType.Asc, nameof(WechatApplicationId), OrderByType.Asc, nameof(OpenId), OrderByType.Asc, true)]
[SugarIndex("idx_game_wechat_mini_game_session_user", nameof(ApplicationId), OrderByType.Asc, nameof(UserId), OrderByType.Asc)]
public sealed class GameWeChatMiniGameSessionEntity : EntityBasic
{
    /// <summary>
    /// 应用主键。
    /// </summary>
    [SugarColumn(ColumnDescription = "应用Id", DefaultValue = "0")]
    public long ApplicationId { get; set; }

    /// <summary>
    /// 登录时核验的来源包。
    /// </summary>
    [SugarColumn(DefaultValue = "0")]
    public long PackageId { get; set; }

    /// <summary>提供登录凭据的微信应用。</summary>
    [SugarColumn(ColumnName = "app_id", ColumnDescription = "微信应用", Length = EntityStringLength.Length256)] // c406-keep（C424 D10 已有会话表 app_id 物理列名，历史协议键）
    public string WechatApplicationId { get; set; } = null!;

    /// <summary>
    /// 玩家账号主键。
    /// </summary>
    [SugarColumn(ColumnDescription = "玩家Id", DefaultValue = "0")]
    public long UserId { get; set; }

    /// <summary>
    /// 微信 openid（经 code2Session 验证得来）。
    /// </summary>
    [SugarColumn(ColumnDescription = "openid", Length = EntityStringLength.Length256)]
    public string OpenId { get; set; } = null!;

    /// <summary>
    /// 加密后的 session_key（SecretCrypto 密文）。
    /// </summary>
    [SugarColumn(ColumnDescription = "会话密钥密文", Length = EntityStringLength.Length1024)]
    public string SessionKeyCipherText { get; set; } = null!;

    /// <summary>
    /// unionid（微信可能不返回）。
    /// </summary>
    [SugarColumn(ColumnDescription = "unionid", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? UnionId { get; set; }

    /// <summary>
    /// 会话过期时刻（UTC Unix 秒）；微信不告知确切时长，按官方说明取保守值。
    /// </summary>
    [SugarColumn(ColumnDescription = "过期时刻", DefaultValue = "0")]
    public long ExpiresAt { get; set; }
}
