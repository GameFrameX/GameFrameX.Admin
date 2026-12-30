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
 * 账本行失败原因的封闭清单（镜像后端 FulfillmentReasons；唯一事实来源在后端，按钮可用性据此推导）。
 * 每个原因码按「请求是否可能已到达游戏服」归类：可重投 / 只核对 / 不可操作。
 * 在真实游戏服的按键幂等与回执查询落地前，结果不明的行禁止再投，否则会双发（2026-12-28 返修）。
 */
export const FULFILLMENT_REASONS = {
  /** 可重投：请求从未发往游戏服（投递前置门失败），或确认未发出（耗尽转人工）。 */
  redeliverable: [
    'payment-unverified',
    'target-invalid',
    'grant-spec-invalid',
    'grant-spec-unverified',
    'order-not-paid',
    'refund-state-changed',
    'invalid-product-id',
    'not-sent-exhausted',
  ],
  /** 只核对：请求可能已到达游戏服，结果不明。 */
  reconcileOnly: ['retry-exhausted', 'rejected', 'overdue', 'outcome-unknown', 'receipt-mismatch'],
  /** 不可操作：由退款流程或订单侧处理。 */
  blocked: ['refund-freeze', 'order-missing'],
  /** 非待人工状态携带的原因：退避中的未发送请求、待核对的回执未确认、作废原因。 */
  transient: ['not-sent', 'receipt-unconfirmed', 'order-already-shipped'],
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
