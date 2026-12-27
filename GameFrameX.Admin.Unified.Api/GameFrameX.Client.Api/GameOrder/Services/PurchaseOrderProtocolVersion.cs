namespace GameFrameX.Client.Api.GameOrder.Services;

/// <summary>
/// 玩家直连订单契约的协议版本常量。协议版本与目录版本互相独立。
/// </summary>
/// <remarks>
/// Protocol version constants of the player-direct purchase order contract. The protocol version and the catalog version are independent.
/// </remarks>
public static class PurchaseOrderProtocolVersion
{
    /// <summary>
    /// 当前契约版本；请求体与宿主协议头分别校验。
    /// </summary>
    /// <remarks>
    /// Current contract version; the request body and the host protocol header are validated separately.
    /// </remarks>
    public const string Current = "1";

    /// <summary>
    /// 当前契约版本写入订单行 ProtocolVersion 列的数值。直连订单建单时落库，旧渠道订单为 0。
    /// </summary>
    public static readonly int CurrentRowVersion = int.Parse(Current, System.Globalization.CultureInfo.InvariantCulture);
}
