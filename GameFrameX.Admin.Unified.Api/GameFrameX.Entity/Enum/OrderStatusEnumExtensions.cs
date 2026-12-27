namespace GameFrameX.Entity.Enum;

/// <summary>
/// 订单状态判断。
/// </summary>
/// <remarks>
/// Order status predicates.
/// </remarks>
public static class OrderStatusEnumExtensions
{
    /// <summary>
    /// 是否已确认付款：从未发货起算，已作废除外。未付款与已作废均视为未付。
    /// </summary>
    /// <remarks>
    /// Whether payment is confirmed: counted from NotShipped, excluding Voided. Unpaid and Voided are both treated as unpaid.
    /// </remarks>
    /// <param name="status">订单状态 / Order status</param>
    /// <returns>已确认付款返回 <c>true</c> / <c>true</c> when payment is confirmed</returns>
    public static bool IsPaid(this OrderStatusEnum status)
    {
        return status >= OrderStatusEnum.NotShipped && status != OrderStatusEnum.Voided;
    }
}
