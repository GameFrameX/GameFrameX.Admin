namespace GameFrameX.Client.Api.GamePlayerOrder.Dto;

/// <summary>玩家标识与订单分包。</summary>
public abstract class GamePlayerOrderIdentityRequest
{
    public string PlayerId { get; set; } = string.Empty;

    /// <summary>
    /// 请求分包，必须大于 0、属于已验签应用。查询还须匹配登录会话分包。
    /// </summary>
    /// <remarks>
    /// Request package; must be greater than zero, belong to the verified-signature application. Queries also require the package bound at login.
    /// </remarks>
    public long PackageId { get; set; }
}
