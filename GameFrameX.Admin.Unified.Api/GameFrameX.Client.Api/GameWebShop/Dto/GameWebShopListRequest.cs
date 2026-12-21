namespace GameFrameX.Client.Api.GameWebShop.Dto;

/// <summary>
/// 网页商城商品列表请求
/// </summary>
public sealed class GameWebShopListRequest
{
    /// <summary>
    /// 商城分包，必须大于 0 且属于已验签应用；随请求体参与签名，缺失或不可信按 PackageIdentityRequired 拒绝
    /// </summary>
    public long PackageId { get; set; }
}
