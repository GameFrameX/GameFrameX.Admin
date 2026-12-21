namespace GameFrameX.Application.CommerceCenter.GameOrder.Dto;

/// <summary>
/// 订单统计输出
/// </summary>
public class GameOrderSummaryResponse
{
    /// <summary>
    /// 匹配订单总金额(分)
    /// </summary>
    public long TotalAmount { get; set; }

    /// <summary>
    /// 匹配订单总数
    /// </summary>
    public int TotalCount { get; set; }

    /// <summary>
    /// 已付款订单总金额(分)
    /// </summary>
    public long PaidAmount { get; set; }

    /// <summary>
    /// 已付款订单总数
    /// </summary>
    public int PaidCount { get; set; }

    /// <summary>
    /// 按支付渠道金额汇总
    /// </summary>
    public List<GameOrderChannelBreakdownResponse> PayChannelBreakdown { get; set; } = new();

    /// <summary>按订单建单时来源分包统计，不随母包变更重分类。</summary>
    public List<GameOrderPackageBreakdownResponse> PackageBreakdown { get; set; } = new();

    /// <summary>按建单时实际提供配置的生效包汇总。</summary>
    public List<GameOrderEffectivePackageBreakdownResponse> EffectivePackageBreakdown { get; set; } = new();

    /// <summary>
    /// 按订单状态金额汇总
    /// </summary>
    public List<GameOrderStatusBreakdownResponse> StatusBreakdown { get; set; } = new();
}

/// <summary>按订单来源包统计金额与笔数。</summary>
public sealed class GameOrderPackageBreakdownResponse
{
    public long SourcePackageId { get; set; }
    public long? Amount { get; set; }
    public int? Count { get; set; }
}

/// <summary>按订单生效包统计金额与笔数。</summary>
public sealed class GameOrderEffectivePackageBreakdownResponse
{
    public long EffectivePackageId { get; set; }
    public long? Amount { get; set; }
    public int? Count { get; set; }
}
