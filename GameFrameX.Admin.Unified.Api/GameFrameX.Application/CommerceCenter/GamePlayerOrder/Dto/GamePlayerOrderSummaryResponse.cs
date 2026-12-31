namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;

/// <summary>
/// 订单统计输出
/// </summary>
public class GamePlayerOrderSummaryResponse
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
    public List<GamePlayerOrderChannelBreakdownResponse> PayChannelBreakdown { get; set; } = new();

    /// <summary>按订单建单时来源分包统计，不随母包变更重分类。</summary>
    public List<GamePlayerOrderPackageBreakdownResponse> PackageBreakdown { get; set; } = new();

    /// <summary>按建单时实际提供配置的生效包汇总。</summary>
    public List<GamePlayerOrderEffectivePackageBreakdownResponse> EffectivePackageBreakdown { get; set; } = new();

    /// <summary>
    /// 按订单状态金额汇总
    /// </summary>
    public List<GamePlayerOrderStatusBreakdownResponse> StatusBreakdown { get; set; } = new();
}
