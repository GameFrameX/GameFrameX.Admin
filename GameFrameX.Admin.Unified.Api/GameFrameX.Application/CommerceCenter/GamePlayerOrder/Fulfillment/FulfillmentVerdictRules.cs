using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

/// <summary>
/// 回执分类的唯一规则。只有订单号、意图键与道具摘要都与账本行全等的终局已发放回执才允许结算；
/// 只有本端能证明请求未发出时才允许重试。终局否定也可能已经写入权益；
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
    public static FulfillmentVerdict Classify(FulfillmentResponse response, GamePlayerOrderFulfillmentEntity ledger, GamePlayerOrderEntity order,
        FulfillmentOperation operation, string? expectedDigest)
    {
        if (operation != FulfillmentOperation.Query && response.NotSent)
        {
            return FulfillmentVerdict.Rejected;
        }
        if (!response.TransportSucceeded || response.BusinessCode != FulfillmentEnvelope.SuccessCode || response.Receipt == null)
        {
            return FulfillmentVerdict.Retry;
        }

        var receipt = response.Receipt;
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

        // 缺少编号或提交时间时不承认终局，否定回执无论时间和编号都不授权重投。
        if (receipt.CommittedAt <= 0 || string.IsNullOrWhiteSpace(receipt.ReceiptId))
        {
            return operation == FulfillmentOperation.Query ? FulfillmentVerdict.Retry : FulfillmentVerdict.Review;
        }

        return receipt.Granted ? FulfillmentVerdict.Settle : FulfillmentVerdict.Negative;
    }
}
