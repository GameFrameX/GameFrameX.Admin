// 发货账本前端枚举常量（对齐后端 GamePlayerOrderFulfillmentTypeEnum / GamePlayerOrderFulfillmentStatusEnum）
// label 通过 i18nKey 在组件内动态解析（t()），避免模块加载时固化 locale。

/** 发放类型（GamePlayerOrderFulfillmentTypeEnum） */
export const FULFILLMENT_TYPE_VALUES = {
  Purchase: 1,
  Refund: 2,
  Compensate: 3,
} as const

/** 发放状态（GamePlayerOrderFulfillmentStatusEnum）：数值沿用后端取值，3 与 6 是已删除的历史状态 */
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

/** 仅在旧版响应缺少 disposition 时排除不可操作的原因，禁止按原因码推断重发资格。 */
export const FULFILLMENT_REASONS = {
  blocked: ['refund-freeze', 'order-missing', 'currency-missing'],
} as const

/** 原因码到 i18n 键（message.gameBusiness.orderFulfillment.reasons.*）的映射；未登记的原因码原样显示。 */
export const FULFILLMENT_REASON_I18N_KEYS: Record<string, string> = {
  'payment-unverified': 'paymentUnverified',
  'target-invalid': 'targetInvalid',
  'grant-spec-invalid': 'grantSpecInvalid',
  'grant-spec-unverified': 'grantSpecUnverified',
  'order-not-paid': 'orderNotPaid',
  'refund-state-changed': 'refundStateChanged',
  'invalid-product-id': 'invalidProductId',
  'not-sent': 'notSent',
  'not-sent-exhausted': 'notSentExhausted',
  rejected: 'rejected',
  'retry-exhausted': 'retryExhausted',
  'receipt-unconfirmed': 'receiptUnconfirmed',
  overdue: 'overdue',
  'outcome-unknown': 'outcomeUnknown',
  'receipt-mismatch': 'receiptMismatch',
  'refund-freeze': 'refundFreeze',
  'order-missing': 'orderMissing',
  'order-already-shipped': 'orderAlreadyShipped',
}
