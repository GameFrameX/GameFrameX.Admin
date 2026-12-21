namespace GameFrameX.Client.Api.GameUserPay.Dto;

/// <summary>
/// 支付订单查询请求（支付域 Query；OrderId / ProductId 二选一：按单号查单条 / 按用户+商品查最新一条）
/// </summary>
public class GameUserPayQueryRequest
{
    /// <summary>
    /// 玩家 id
    /// </summary>
    public long UserId { get; set; }

    /// <summary>
    /// 支付分包，必须大于 0、属于已验签应用且等于当前会话登录时绑定的分包；随请求体参与签名，缺失或不一致按 PackageIdentityRequired 拒绝
    /// </summary>
    public long PackageId { get; set; }

    /// <summary>
    /// 对外订单号（按单号形态）
    /// </summary>
    public string? OrderId { get; set; }

    /// <summary>
    /// 渠道商品 ID（按商品形态：该 UserId + ProductId 最新一条）
    /// </summary>
    public string? ProductId { get; set; }
}
