namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

/// <summary>
/// 已认证的玩家订单作用域：应用、账号、角色、区服与服务端环境。所有订单读写都必须带上完整作用域。
/// </summary>
/// <remarks>
/// Authenticated player order scope: application, account, role, area and the server environment.
/// Every order read or write must carry the complete scope.
/// </remarks>
public sealed record PurchaseOrderScope
{
    /// <summary>
    /// 应用主键。
    /// </summary>
    /// <remarks>
    /// Application primary key.
    /// </remarks>
    public long ApplicationId { get; init; }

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
    /// Decimal string of the role.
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

/// <summary>
/// 已通过身份与归属校验的调用方：账号与角色、区服、应用一致，尚未绑定环境。
/// </summary>
/// <remarks>
/// Caller that passed identity and ownership checks: account, role, area and application match; environment is not bound yet.
/// </remarks>
public sealed record PurchaseOrderCaller
{
    /// <summary>
    /// 应用主键。
    /// </summary>
    /// <remarks>
    /// Application primary key.
    /// </remarks>
    public long ApplicationId { get; init; }

    /// <summary>签名请求与登录会话共同核验的来源分包。</summary>
    public long SourcePackageId { get; init; }

    /// <summary>
    /// 账号主键。
    /// </summary>
    /// <remarks>
    /// Account primary key.
    /// </remarks>
    public long UserId { get; init; }

    /// <summary>
    /// 角色主键。
    /// </summary>
    /// <remarks>
    /// Role primary key.
    /// </remarks>
    public long PlayerId { get; init; }

    /// <summary>
    /// 区服主键。
    /// </summary>
    /// <remarks>
    /// Area primary key.
    /// </remarks>
    public long AreaId { get; init; }

    /// <summary>
    /// 角色注册时间（UTC Unix 秒）。
    /// </summary>
    /// <remarks>
    /// Role registration time (UTC Unix seconds).
    /// </remarks>
    public long RoleRegisterTime { get; init; }

    /// <summary>
    /// 绑定服务端环境，得到完整订单作用域。
    /// </summary>
    /// <remarks>
    /// Binds the server environment and returns the complete order scope.
    /// </remarks>
    /// <param name="environment">服务端交易环境 / Server trade environment</param>
    /// <returns>完整订单作用域 / Complete order scope</returns>
    public PurchaseOrderScope WithEnvironment(string environment)
    {
        return new PurchaseOrderScope
        {
            ApplicationId = ApplicationId,
            SourcePackageId = SourcePackageId,
            AccountId = UserId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            PlayerId = PlayerId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            AreaId = AreaId,
            Environment = environment,
        };
    }
}
