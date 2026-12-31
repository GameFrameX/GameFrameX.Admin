namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;

/// <summary>
/// 支付渠道汇总
/// </summary>
public class GamePlayerOrderChannelBreakdownResponse
{
    public string PayChannel { get; set; } = null!;
    public long? Amount { get; set; }
    public int? Count { get; set; }
}