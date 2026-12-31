namespace GameFrameX.Entity.Enum;

/// <summary>
/// 权益发放状态。发货账本（GamePlayerOrderFulfillmentEntity）的单笔意图从占位到终局的生命周期状态。
/// 与订单 GamePlayerOrderStatusEnum 独立：账本记录「权益实际发放结果」，订单记录「订单交易状态」。
/// </summary>
/// <remarks>
/// 数值 1 / 2 / 4 / 5 沿用历史取值，新增状态只追加新值，不得复用已删除的 3 和 6。
/// </remarks>
[Description("权益发放状态")]
[AdminEnum]
public enum GamePlayerOrderFulfillmentStatusEnum
{
    /// <summary>
    /// 发放意图已持久化，到期可投递。被游戏服明确拒绝后按退避回到此态等待重投。
    /// </summary>
    [Description("发放意图")] Pending = 1,

    /// <summary>
    /// 实际发放成功（发货/退款扣除/人工补偿成功），订单、累充与账本已在同一事务入账。
    /// </summary>
    [Description("发放成功")] Success = 2,

    /// <summary>
    /// 作废：订单未实际发货即退款/作废，无实际权益发放或扣除。
    /// </summary>
    [Description("已作废")] Voided = 4,

    /// <summary>发货回执不明，等待按意图键向游戏服核对；只核对不重投。</summary>
    [Description("待核对")] AwaitingReceipt = 5,

    /// <summary>通知已投递，等待游戏服应答；租约到期仍未落定则转为待核对。</summary>
    [Description("投递中")] InFlight = 7,

    /// <summary>需人工处理：重试耗尽、支付未证实、找不到投递目标、退款冻结、超时或终局未发放。</summary>
    [Description("待人工")] Review = 8,
}
