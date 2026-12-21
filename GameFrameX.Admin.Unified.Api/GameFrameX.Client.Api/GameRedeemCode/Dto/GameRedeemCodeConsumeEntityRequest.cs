namespace GameFrameX.Client.Api.GameRedeemCode.Dto;

/// <summary>
///     兑换码消费输入参数
/// </summary>
public class GameRedeemCodeConsumeEntityRequest
{
    /// <summary>
    ///     区服ID
    /// </summary>
    public long AreaId { get; set; }

    /// <summary>
    ///     兑换码
    /// </summary>
    public string Code { get; set; } = null!;

    /// <summary>
    ///     角色ID
    /// </summary>
    public long RoleId { get; set; }

    /// <summary>
    /// 兑换分包，必须大于 0 且属于已验签应用；随请求体参与签名，缺失或不可信按 PackageIdentityRequired 拒绝
    /// </summary>
    public long PackageId { get; set; }
}