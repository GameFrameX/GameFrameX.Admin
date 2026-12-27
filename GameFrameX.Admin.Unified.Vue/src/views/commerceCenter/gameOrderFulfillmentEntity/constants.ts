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

/** 重试耗尽转人工时账本行的失败原因码；只有这种待人工行允许人工补发复位原意图 */
export const RETRY_EXHAUSTED = 'retry-exhausted'
