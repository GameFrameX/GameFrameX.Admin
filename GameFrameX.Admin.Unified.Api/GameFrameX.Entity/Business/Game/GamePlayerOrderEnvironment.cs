namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// 玩家直连订单的交易环境取值。环境由服务端策略决定，客户端不可声明。
/// </summary>
/// <remarks>
/// Trade environment values of player-direct purchase orders. The environment is decided by server policy and cannot be declared by clients.
/// </remarks>
public static class GamePlayerOrderEnvironment
{
    /// <summary>
    /// 正式环境。
    /// </summary>
    /// <remarks>
    /// Release environment.
    /// </remarks>
    public const string Release = "release";

    /// <summary>
    /// 隔离的沙箱环境，只允许明确隔离的测试支付。
    /// </summary>
    /// <remarks>
    /// Isolated sandbox environment that only allows explicitly isolated test payments.
    /// </remarks>
    public const string Sandbox = "sandbox";

    /// <summary>
    /// 判断取值是否为已定义的环境。
    /// </summary>
    /// <remarks>
    /// Determines whether a value is a defined environment.
    /// </remarks>
    /// <param name="value">待检查的环境字符串 / Environment string to check</param>
    /// <returns>是已定义环境返回 <c>true</c>；否则返回 <c>false</c> / <c>true</c> if the value is a defined environment; otherwise <c>false</c></returns>
    public static bool IsDefined(string? value)
    {
        return value == Release || value == Sandbox;
    }
}
