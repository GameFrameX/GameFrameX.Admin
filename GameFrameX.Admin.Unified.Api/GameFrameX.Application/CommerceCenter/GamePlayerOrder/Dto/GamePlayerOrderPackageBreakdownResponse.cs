namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;

/// <summary>按订单来源包统计金额与笔数。</summary>
public sealed class GamePlayerOrderPackageBreakdownResponse
{
    public long SourcePackageId { get; set; }
    public long? Amount { get; set; }
    public int? Count { get; set; }
}
