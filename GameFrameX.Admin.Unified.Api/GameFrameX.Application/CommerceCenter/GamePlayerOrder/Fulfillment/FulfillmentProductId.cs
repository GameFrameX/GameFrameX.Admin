using System.Globalization;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

/// <summary>
/// 商品编号到游戏服线协议的唯一转换入口。订单商品编号是业务唯一编号（十进制字符串）；走数字协议的游戏服发货
/// （req_player_send_item）与退款（req_player_refund_order）要求报文 ProductId 为正 long，必须从订单编号无损转换：
/// 只接受规范十进制（无前导零、正号、空白，值大于 0 且不溢出），不满足一律视为不可投递，绝不发 0、不截断。
/// 通用 string 商品编号与其他渠道、无服业务的原有支持不受影响：只有会走数字协议的意图才经过这里。
/// </summary>
public static class FulfillmentProductId
{
    /// <summary>
    /// 把订单商品编号无损转换为游戏服线协议的正 long。成功当且仅当编号是规范十进制：非空、仅数字、值大于 0、
    /// 不溢出 long，且按 InvariantCulture 回写与原串完全相同（排除前导零、正号、空白）。失败时 <paramref name="value"/> 为 0。
    /// </summary>
    public static bool TryToWireProductId(string? productId, out long value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(productId)
            || !long.TryParse(productId, NumberStyles.None, CultureInfo.InvariantCulture, out value)
            || value <= 0
            || !string.Equals(value.ToString(CultureInfo.InvariantCulture), productId, StringComparison.Ordinal))
        {
            value = 0;
            return false;
        }

        return true;
    }
}
