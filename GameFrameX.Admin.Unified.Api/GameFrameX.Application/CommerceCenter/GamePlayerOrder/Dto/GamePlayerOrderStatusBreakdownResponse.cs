using GameFrameX.Entity.Enum;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;

/// <summary>
/// 订单状态汇总
/// </summary>
public class GamePlayerOrderStatusBreakdownResponse
{
    public GamePlayerOrderStatusEnum Status { get; set; }
    public long? Amount { get; set; }
    public int? Count { get; set; }
}