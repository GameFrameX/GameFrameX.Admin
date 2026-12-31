namespace GameFrameX.Core.Enum.Errors;

/// <summary>
/// 游戏交易域订单错误码（段 701，见 <see cref="ErrorSegmentRegistry"/>）。
/// </summary>
[ErrorSegment(701, "Order", "游戏交易域：订单与商城")]
public enum GamePlayerOrderOperationErrorCode
{
    /// <summary>
    /// 商品不存在（旧码 30000001，原 300 段与 Admin SystemUser 段冲突，按 ADR 重排归 701）
    /// </summary>
    [ErrorText("商品不存在", "Product not found")]
    WebShopNotFound = 70100001,

    /// <summary>
    /// 网页商城回调查无预创建订单（out_trade_no 未命中订单，疑似伪造回调或 Buy 预创建失败后网关重试）
    /// </summary>
    [ErrorText("回调订单不存在", "Notify order not found")]
    NotifyOrderNotFound = 70100002,

    /// <summary>
    /// 网页商城回调金额与预创建订单不符（少付/多付均拒绝发货，需人工核对失败单）
    /// </summary>
    [ErrorText("支付金额与订单不符", "Notify amount mismatch")]
    NotifyAmountMismatch = 70100003,

    /// <summary>
    /// 发货结果不明（请求可能已到达游戏服但未查到回执），只能核对回执，不能重新投递。
    /// </summary>
    [ErrorText("发货结果不明，只能核对回执，不能重新投递", "Delivery outcome is unknown; reconcile the receipt instead of resending")]
    FulfillmentOutcomeUnknown = 70100004,

    /// <summary>订单操作失败</summary>
    [ErrorText("订单操作失败", "Order operation failed")]
    OperationFailed = 70100005,

    /// <summary>订单验证超时</summary>
    [ErrorText("订单验证超时", "Order verification timed out")]
    VerificationTimeout = 70100006,

    /// <summary>Google支付通知处理失败</summary>
    [ErrorText("Google支付通知处理失败", "Failed to process Google payment notification")]
    NotificationFailed = 70100007,

    /// <summary>Google Play购买确认失败</summary>
    [ErrorText("Google Play购买确认失败", "Google Play purchase confirmation failed")]
    ConfirmationFailed = 70100008,
}
