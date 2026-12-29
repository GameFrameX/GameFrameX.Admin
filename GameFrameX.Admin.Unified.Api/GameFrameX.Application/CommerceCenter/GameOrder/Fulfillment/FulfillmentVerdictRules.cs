using GameFrameX.Application.CommerceCenter.GameOrder.Dto;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;

/// <summary>
/// 回执分类的唯一规则。只有订单号、意图键与道具摘要都与账本行全等的终局已发放回执才允许结算；
/// 只有字段完整、摘要匹配、明确 final 且 granted=false 的回执才允许判定「明确未发放」并解锁一次重发；
/// 其余（查无记录、未终局、摘要不符、业务码失败）一律按未知处理，只核对不重投。
/// </summary>
public static class FulfillmentVerdictRules
{
    /// <summary>
    /// 分类一次游戏服应答。<paramref name="expectedDigest"/> 是账本行道具明细的摘要（意图摘要）。
    /// </summary>
    /// <param name="response">游戏服应答</param>
    /// <param name="ledger">账本行</param>
    /// <param name="order">订单行</param>
    /// <param name="operation">调用类型：发放 / 扣除 / 按键核对</param>
    /// <param name="expectedDigest">意图的道具摘要</param>
    public static FulfillmentVerdict Classify(FulfillmentResponse response, GameOrderFulfillmentEntity ledger, GameOrderEntity order,
        FulfillmentOperation operation, string? expectedDigest)
    {
        if (!response.TransportSucceeded || (operation == FulfillmentOperation.Query && response.BusinessCode != FulfillmentEnvelope.SuccessCode))
        {
            return FulfillmentVerdict.Retry;
        }

        var receipt = response.Receipt;
        if (receipt == null)
        {
            // 发放 / 扣除：游戏服在本次请求上明确拒绝（业务失败码）才算明确未发放；信封不可读、空回执都算未知。
            // 按键核对：应答里的业务码不证明是否发放（可能是查询失败），一律按未知处理，绝不解锁重发。
            if (operation == FulfillmentOperation.Query)
            {
                return FulfillmentVerdict.Retry;
            }

            return response.BusinessCode is { } businessCode && businessCode != FulfillmentEnvelope.SuccessCode
                ? FulfillmentVerdict.Rejected
                : FulfillmentVerdict.Retry;
        }

        if (!string.Equals(receipt.IdempotencyKey, ledger.IdempotencyKey, StringComparison.Ordinal)
            || !string.Equals(receipt.OrderId, order.OrderId, StringComparison.Ordinal))
        {
            return operation == FulfillmentOperation.Query ? FulfillmentVerdict.Retry : FulfillmentVerdict.Review;
        }

        if (!receipt.Final)
        {
            // 未终局的回执只是「还没落定」，按未知处理，不结算也不解锁重发。
            return FulfillmentVerdict.Retry;
        }

        // 摘要必须与意图全等：摘要不符的回执不能证明这份记录属于本次意图，既不结算也不解锁重发。
        if (string.IsNullOrWhiteSpace(receipt.GrantDigest) || !string.Equals(receipt.GrantDigest, expectedDigest ?? string.Empty, StringComparison.Ordinal))
        {
            return operation == FulfillmentOperation.Query ? FulfillmentVerdict.Retry : FulfillmentVerdict.Review;
        }

        if (receipt.Granted)
        {
            return receipt.CommittedAt > 0 && !string.IsNullOrEmpty(receipt.ReceiptId) ? FulfillmentVerdict.Settle : operation == FulfillmentOperation.Query ? FulfillmentVerdict.Retry : FulfillmentVerdict.Review;
        }

        // 字段完整、摘要匹配、明确 final 且未发放：游戏服权威答复「未发放」，允许一次重发。
        return FulfillmentVerdict.Rejected;
    }
}
