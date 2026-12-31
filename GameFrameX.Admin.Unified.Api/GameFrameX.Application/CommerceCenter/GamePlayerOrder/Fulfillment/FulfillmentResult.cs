namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

/// <summary>投递结果与面向操作者的说明。</summary>
public sealed record FulfillmentResult(FulfillmentOutcome Outcome, string Message)
{
    /// <summary>本地事实已落定（入账或作废），调用方可以按成功应答。</summary>
    public bool IsSettled => Outcome is FulfillmentOutcome.Settled or FulfillmentOutcome.Voided;
}
