namespace GameFrameX.Application.CommerceCenter.GameOrderFulfillment.Dto;

/// <summary>
/// 发货账本高风险动作输入参数：RefundAsync / CompensateAsync / ResendAsync 共用。
/// 兼作 GenericCrudService 的 TAddRequest（AddAsync 端点已由 OnAddingAsync 抛错关闭）。
/// </summary>
public class FulfillmentActionRequest : BaseAddRequest
{
    /// <summary>
    /// 账本主键 Id（动作作用于账本行对应的订单）。
    /// </summary>
    [Required(ErrorMessage = "账本Id不能为空")]
    [Range(1, long.MaxValue, ErrorMessage = "账本Id必须大于0")]
    public long Id { get; set; }

    /// <summary>
    /// 操作原因。RefundAsync 并入账本 FailureReason；CompensateAsync/ResendAsync 失败时落账，成功不落。
    /// </summary>
    public string Reason { get; set; } = null!;

    /// <summary>
    /// ResendAsync 专用：true 表示只核对回执（无论账本行处于什么状态都只按键查询、绝不投递）；缺省 false 为重发语义，
    /// 遇结果不明的账本行返回 OrderErrorCode.FulfillmentOutcomeUnknown 且不改变任何状态。
    /// </summary>
    public bool ReconcileOnly { get; set; }
}
