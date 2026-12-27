namespace GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;

/// <summary>回执分类。只有 <see cref="Settle"/> 允许本地结算；<see cref="Retry"/> 表示结果未知，只能核对不能重投。</summary>
public enum FulfillmentVerdict
{
    /// <summary>字段全等的终局已发放回执。</summary>
    Settle,

    /// <summary>游戏服明确未发放（终局未发或业务失败），允许退避后重投。</summary>
    Rejected,

    /// <summary>结果未知：传输失败、信封不可读或尚无记录。</summary>
    Retry,

    /// <summary>回执与账本行不匹配，禁止结算也禁止重投。</summary>
    Review,
}
