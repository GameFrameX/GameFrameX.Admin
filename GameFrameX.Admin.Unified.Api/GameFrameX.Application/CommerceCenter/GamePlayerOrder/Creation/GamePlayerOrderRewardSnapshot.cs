using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

/// <summary>
/// 订单奖励持久化快照
/// </summary>
public sealed class GamePlayerOrderRewardSnapshot
{
    /// <summary>
    /// 角色ID
    /// </summary>
    public long PlayerId { get; set; }

    /// <summary>
    /// 商品编号：业务唯一编号（十进制字符串），与目录 productId 一致
    /// </summary>
    public string ProductId { get; set; } = string.Empty;

    /// <summary>
    /// 商品价格Id
    /// </summary>
    public long PriceId { get; set; }

    /// <summary>
    /// 真实价格
    /// </summary>
    public uint Amount { get; set; }

    /// <summary>
    /// 是否需要支付
    /// </summary>
    public bool IsNeedPay { get; set; }

    /// <summary>
    /// 获得的道具列表
    /// </summary>
    public List<PropertyItemResponse> RewardsItem { get; set; } = new();

    /// <summary>
    /// 发放类型：<c>typed</c> 表示类型化发放（道具由 GrantSpec 规格在游戏服目录中定位，RewardsItem 允许为空）；其他值为通用背包发放。
    /// </summary>
    public string GrantKind { get; set; } = string.Empty;

    /// <summary>
    /// 最大购买次数
    /// </summary>
    public int MaxBuyCount { get; set; }

    /// <summary>
    /// 关卡的后缀
    /// </summary>
    public string AdventureSuffix { get; set; } = string.Empty;
}