namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

/// <summary>
/// 发货账本幂等键规则。全系统新建账本行只在这里拼键，键同时作为发往游戏服的意图键；
/// 历史行保留生成时的键，不改写。
/// </summary>
public static class FulfillmentKeys
{
    /// <summary>采购发放键：按应用与订单公开单号唯一，同一订单的回调重放与后台重投都复用它。</summary>
    public static string Purchase(long applicationId, string publicOrderId)
    {
        return "purchase:" + applicationId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + publicOrderId;
    }

    /// <summary>退款扣除键：一笔订单最多一次退款，按应用与订单公开单号唯一。</summary>
    public static string Refund(long applicationId, string publicOrderId)
    {
        return "refund:" + applicationId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + publicOrderId;
    }

    /// <summary>
    /// 人工补偿键：每次人工补偿都是一个独立意图，不跨次去重；键含操作人与随机段，保证同单多次补偿各自成行并保留操作人审计。
    /// </summary>
    public static string Compensate(long applicationId, string publicOrderId, long operatorId)
    {
        return "compensate:" + applicationId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + publicOrderId + ":"
               + operatorId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + Guid.NewGuid().ToString("N")[..12];
    }
}
