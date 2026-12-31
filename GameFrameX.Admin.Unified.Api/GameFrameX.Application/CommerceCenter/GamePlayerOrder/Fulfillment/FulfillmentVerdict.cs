namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

/// <summary>回执分类。只有 <see cref="Settle"/> 允许本地结算；<see cref="Retry"/> 表示结果未知，只能核对不能重投。</summary>
public enum FulfillmentVerdict
{
    /// <summary>字段全等的终局已发放回执。</summary>
    Settle,

    /// <summary>本地确认未发送，可以退避重试。</summary>
    Rejected,

    /// <summary>对端要求核查，可能已写入权益，禁止再次投递。</summary>
    Negative,

    /// <summary>结果未知：传输失败、信封不可读或尚无记录。</summary>
    Retry,

    /// <summary>回执与账本行不匹配，禁止结算也禁止重投。</summary>
    Review,
}
