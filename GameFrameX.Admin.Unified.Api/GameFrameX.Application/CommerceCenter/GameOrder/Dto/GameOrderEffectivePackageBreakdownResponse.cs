namespace GameFrameX.Application.CommerceCenter.GameOrder.Dto;

/// <summary>按订单生效包统计金额与笔数。</summary>
public sealed class GameOrderEffectivePackageBreakdownResponse
{
    public long EffectivePackageId { get; set; }
    public long? Amount { get; set; }
    public int? Count { get; set; }
}
