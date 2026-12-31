namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

/// <summary>
/// 已认证的玩家订单作用域：应用、账号、角色、区服与服务端环境。所有订单读写都必须带上完整作用域。
/// </summary>
/// <remarks>
/// Authenticated player order scope: application, account, player, area and the server environment.
/// Every order read or write must carry the complete scope.
/// </remarks>
public sealed record GamePlayerOrderScope
{
    /// <summary>
    /// 应用主键。
    /// </summary>
    /// <remarks>
    /// Application primary key.
    /// </remarks>
    public long ApplicationId { get; init; }

    /// <summary>仅来自微信玩家登录身份。原应用签名入口不设置此字段。</summary>
    public string? WeChatPayerDigest { get; init; }

    /// <summary>签名请求与登录会话共同核验的来源分包。</summary>
    public long SourcePackageId { get; init; }

    /// <summary>
    /// 账号的十进制字符串。
    /// </summary>
    /// <remarks>
    /// Decimal string of the account.
    /// </remarks>
    public string AccountId { get; init; } = string.Empty;

    /// <summary>
    /// 角色的十进制字符串。
    /// </summary>
    /// <remarks>
    /// Decimal string of the player.
    /// </remarks>
    public string PlayerId { get; init; } = string.Empty;

    /// <summary>
    /// 区服主键。
    /// </summary>
    /// <remarks>
    /// Area primary key.
    /// </remarks>
    public long AreaId { get; init; }

    /// <summary>
    /// 服务端交易环境。
    /// </summary>
    /// <remarks>
    /// Server trade environment.
    /// </remarks>
    public string Environment { get; init; } = string.Empty;
}
