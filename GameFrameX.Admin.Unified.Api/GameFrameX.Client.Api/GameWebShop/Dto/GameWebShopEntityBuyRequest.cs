namespace GameFrameX.Client.Api.GameWebShop.Dto;

/// <summary>
/// 购买一个商品
/// </summary>
public sealed class GameWebShopEntityBuyRequest
{
    /// <summary>
    /// 商品id
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// 区服id
    /// </summary>
    public long AreaId { get; set; }

    /// <summary>
    /// 角色id
    /// </summary>
    public long RoleId { get; set; }

    /// <summary>
    /// 下单分包，必须大于 0、属于已验签应用且等于当前会话登录时绑定的分包；随请求体参与签名，缺失或不一致按 PackageIdentityRequired 拒绝
    /// </summary>
    public long PackageId { get; set; }

    /// <summary>
    /// 支付方式
    /// </summary>
    public string Type { get; set; } = null!;
}