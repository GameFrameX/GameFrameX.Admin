namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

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
}
