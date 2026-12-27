using GameFrameX.Application.CommerceCenter.GameOrder.Dto;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;

/// <summary>
/// 回执分类的唯一规则。只有订单号与意图键都与账本行全等的终局已发放回执才允许结算；
/// 查无记录或未终局一律按未知处理。
/// </summary>
public static class FulfillmentVerdictRules
{
    public static FulfillmentVerdict Classify(FulfillmentResponse response, GameOrderFulfillmentEntity ledger, GameOrderEntity order)
    {
        if (!response.TransportSucceeded)
        {
            return FulfillmentVerdict.Retry;
        }

        var receipt = response.Receipt;
        if (receipt == null)
        {
            // 游戏服业务失败只在未发放时返回，视为明确拒绝；信封可读但既无业务失败码也无回执的情况按未知处理。
            return response.BusinessCode is { } businessCode && businessCode != FulfillmentEnvelope.SuccessCode
                ? FulfillmentVerdict.Rejected
                : FulfillmentVerdict.Retry;
        }

        if (!string.Equals(receipt.IdempotencyKey, ledger.IdempotencyKey, StringComparison.Ordinal)
            || !string.Equals(receipt.OrderId, order.OrderId, StringComparison.Ordinal))
        {
            return FulfillmentVerdict.Review;
        }

        if (!receipt.Final)
        {
            return FulfillmentVerdict.Retry;
        }

        if (receipt.Granted)
        {
            return receipt.CommittedAt > 0 && !string.IsNullOrEmpty(receipt.ReceiptId) ? FulfillmentVerdict.Settle : FulfillmentVerdict.Review;
        }

        return FulfillmentVerdict.Rejected;
    }
}
