using System.Text.Json.Serialization;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrderFulfillment.Dto;

/// <summary>
/// 玩家订单履约分页查询输入参数。过滤字段严格锁定见 change BuildPageQuery 表。
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public class GamePlayerOrderFulfillmentPageRequest : BaseAreaPageRequest
{
    /// <summary>
    /// 来源订单 Id（账本 OrderId 为 long，非订单表的字符串 OrderId）。
    /// </summary>
    public long? OrderId { get; set; }

    /// <summary>
    /// 角色 Id。
    /// </summary>
    public string? PlayerId { get; set; }

    /// <summary>
    /// 支付渠道/Provider（模糊匹配）。
    /// </summary>
    public string PayChannel { get; set; } = null!;

    /// <summary>
    /// 第三方支付交易号（等值匹配）。
    /// </summary>
    public string ProviderTransactionId { get; set; } = null!;

    /// <summary>
    /// 发放类型（Purchase/RefundAsync/CompensateAsync）。
    /// </summary>
    public GamePlayerOrderFulfillmentTypeEnum? Type { get; set; }

    /// <summary>
    /// 发放状态（账本 GamePlayerOrderFulfillmentStatusEnum，非 GamePlayerOrderStatusEnum）。
    /// </summary>
    public GamePlayerOrderFulfillmentStatusEnum? Status { get; set; }

    /// <summary>
    /// 商品编号（等值匹配）。
    /// </summary>
    public string? ProductId { get; set; }

    /// <summary>
    /// 账号。
    /// </summary>
    public string AccountId { get; set; } = null!;

    /// <summary>
    /// 操作人（&gt;0 人工 / =0 系统自动）。
    /// </summary>
    public long? OperatorId { get; set; }

    /// <summary>
    /// 创建时间范围（[0]=起始, [1]=结束）。
    /// </summary>
    public List<long?> CreateTimeRange { get; set; } = null!;
}
