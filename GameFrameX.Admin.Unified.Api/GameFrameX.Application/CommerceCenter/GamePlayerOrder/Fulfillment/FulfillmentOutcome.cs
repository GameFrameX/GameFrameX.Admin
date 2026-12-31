namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

/// <summary>一次投递推进后的结果。</summary>
public enum FulfillmentOutcome
{
    /// <summary>远端已发放或扣除，本地已入账。</summary>
    Settled,

    /// <summary>无需发放，已作废。</summary>
    Voided,

    /// <summary>请求确认未发出，已安排退避重投。</summary>
    Rejected,

    /// <summary>结果未知，已安排核对。</summary>
    Retry,

    /// <summary>转人工处理。</summary>
    Review,

    /// <summary>正被其他持有者处理，或状态不允许本次推进。</summary>
    Busy,

    /// <summary>尚未到达重试时间。</summary>
    NotDue,
}
