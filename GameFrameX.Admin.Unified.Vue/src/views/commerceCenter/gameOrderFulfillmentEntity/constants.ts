// 发货账本前端枚举常量（对齐后端 FulfillmentTypeEnum / FulfillmentStatusEnum）
// label 通过 i18nKey 在组件内动态解析（t()），避免模块加载时固化 locale。

/** 发放类型（FulfillmentTypeEnum） */
export const FULFILLMENT_TYPE_VALUES = {
  Purchase: 1,
  Refund: 2,
  Compensate: 3,
} as const

/** 发放状态（FulfillmentStatusEnum）：数值沿用后端取值，3 与 6 是已删除的历史状态 */
export const FULFILLMENT_STATUS_VALUES = {
  Pending: 1,
  Success: 2,
  Voided: 4,
  AwaitingReceipt: 5,
  InFlight: 7,
  Review: 8,
} as const

/** 发放类型下拉选项（i18nKey 对应 message.gameBusiness.orderFulfillment.*） */
export const FULFILLMENT_TYPE_OPTIONS = [
  { value: FULFILLMENT_TYPE_VALUES.Purchase, i18nKey: 'typePurchase' },
  { value: FULFILLMENT_TYPE_VALUES.Refund, i18nKey: 'typeRefund' },
  { value: FULFILLMENT_TYPE_VALUES.Compensate, i18nKey: 'typeCompensate' },
]

/** 发放状态下拉选项（i18nKey 对应 message.gameBusiness.orderFulfillment.*） */
export const FULFILLMENT_STATUS_OPTIONS = [
  { value: FULFILLMENT_STATUS_VALUES.Pending, i18nKey: 'statusPending' },
  { value: FULFILLMENT_STATUS_VALUES.InFlight, i18nKey: 'statusInFlight' },
  { value: FULFILLMENT_STATUS_VALUES.AwaitingReceipt, i18nKey: 'statusAwaitingReceipt' },
  { value: FULFILLMENT_STATUS_VALUES.Success, i18nKey: 'statusSuccess' },
  { value: FULFILLMENT_STATUS_VALUES.Review, i18nKey: 'statusReview' },
  { value: FULFILLMENT_STATUS_VALUES.Voided, i18nKey: 'statusVoided' },
]

/**
 * 不允许人工补发的待人工原因：退款冻结由退款流程处理，订单缺失由订单侧处理（决策 2026-12-27「人工补发」）。
 * 其余任何待人工的采购行都可复位原意图；投递器写入的耗尽原因是 rejected: <游戏服说明>，另有 overdue / target-invalid 等。
 */
export const RESEND_BLOCKED_REASONS = ['refund-freeze', 'order-missing'] as const
