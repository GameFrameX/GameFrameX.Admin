namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

/// <summary>
/// 订单作用域。建单在事务内复核账号、角色和区服并绑定环境。
/// </summary>
/// <remarks>
/// Order scope. Creation verifies ownership and binds the environment in the write transaction.
/// </remarks>
public sealed record GamePlayerOrderCaller
{
    /// <summary>
    /// 应用主键。
    /// </summary>
    /// <remarks>
    /// Application primary key.
    /// </remarks>
    public long ApplicationId { get; init; }

    /// <summary>会话入口按角色选择的支付环境，事务内复核，防止预检后切换环境。</summary>
    public string? PlayerEnvironmentSnapshot { get; init; }

    /// <summary>由服务端验证的平台身份摘要。</summary>
    public string? WeChatPayerDigest { get; init; }

    /// <summary>经签名应用校验的来源分包。</summary>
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
    /// Player primary key.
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
    /// Player registration time (UTC Unix seconds).
    /// </remarks>
    public long PlayerRegisterTime { get; init; }

    /// <summary>
    /// 绑定服务端环境，得到完整订单作用域。
    /// </summary>
    /// <remarks>
    /// Binds the server environment and returns the complete order scope.
    /// </remarks>
    /// <param name="environment">服务端交易环境 / Server trade environment</param>
    /// <returns>完整订单作用域 / Complete order scope</returns>
    public GamePlayerOrderScope WithEnvironment(string environment)
    {
        return new GamePlayerOrderScope
        {
            ApplicationId = ApplicationId,
            WeChatPayerDigest = WeChatPayerDigest,
            SourcePackageId = SourcePackageId,
            AccountId = UserId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            PlayerId = PlayerId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            AreaId = AreaId,
            Environment = environment
        };
    }
}