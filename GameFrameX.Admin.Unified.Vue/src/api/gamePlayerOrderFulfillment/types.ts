/* eslint-disable */
/* tslint:disable */

import type { ExportColumnRequest, ExportRangeEnum } from "../_shared/data-contracts";

/** @format int32 */
export enum GamePlayerOrderFulfillmentTypeEnum {
  /** 购买发货 */
  Purchase = 1,
  /** 退款扣除 */
  Refund = 2,
  /** 人工补偿 */
  Compensate = 3,
}

/** @format int32 */
export enum GamePlayerOrderFulfillmentStatusEnum {
  /** 发放意图 */
  Pending = 1,
  /** 发放成功 */
  Success = 2,
  /** 已作废 */
  Voided = 4,
  /** 待核对 */
  AwaitingReceipt = 5,
  /** 投递中 */
  InFlight = 7,
  /** 待人工 */
  Review = 8,
}

/** 发货账本高风险动作输入参数：RefundAsync / CompensateAsync / ResendAsync 共用。 */
export interface GamePlayerOrderFulfillmentActionRequest {
  /**
   * 账本主键 Id（动作作用于账本行对应的订单）。
   * @min 1
   * @max 9223372036854776000
   */
  id: string;
  /** 操作原因。RefundAsync 并入账本 FailureReason；CompensateAsync/ResendAsync 失败时落账，成功不落。 */
  reason?: string | null;
  /**
   * ResendAsync 专用：true 表示只核对回执（无论账本行处于什么状态都只按键查询、绝不投递）；缺省 false 为重发语义，
   * 遇结果不明的账本行返回 GamePlayerOrderOperationErrorCode.FulfillmentOutcomeUnknown 且不改变任何状态。
   */
  reconcileOnly?: boolean;
}

/**
 * 玩家订单履约高风险动作输出（信封统一后为三 host 通用）：RefundAsync / CompensateAsync / ResendAsync 成功响应的 data 对象契约。
 * Admin 端点返回本对象交 AdminResultFilter 自动包装 HttpJsonResultData，失败走 BusinessException 统一错误路径。
 */
export interface GamePlayerOrderFulfillmentActionResponse {
  /** 动作作用的订单 Id（取自账本行对应订单）。 */
  orderId?: string;
  type?: GamePlayerOrderFulfillmentTypeEnum;
}

/**
 * 玩家订单履约输出参数。投影字段与实体同名：
 * 发放类型与状态、幂等键、失败原因、投递次数与下次尝试时刻、回执、订单快照（OrderId/PayChannel/ProviderTransactionId/ProductId/PlayerId/AreaId/AccountId/Amount）与审计列。
 */
export interface GamePlayerOrderFulfillmentDetailResponse {
  /** Id */
  id?: string;
  /** 来源订单 Id（GamePlayerOrderEntity.Id）。 */
  orderId?: string;
  /** 支付渠道/Provider（alipay/apple/google/xsolla），来自订单。 */
  payChannel?: string | null;
  /** 第三方支付交易号，来自订单。 */
  providerTransactionId?: string | null;
  /** 商品编号，来自订单 ProductId（业务唯一编号，十进制字符串）。 */
  productId?: string | null;
  /** 角色 Id，来自订单。 */
  playerId?: string | null;
  /** 区服 Id，来自订单。 */
  areaId?: string;
  /** 账号，来自订单。 */
  accountId?: string | null;
  /**
   * 金额（分），来自订单。
   * @format int32
   */
  amount?: number;
  /** 道具明细 JSON（PropertyItemResponse[] 序列化），来自订单 Content 反序列化的 RewardsItem。 */
  itemsJson?: string | null;
  type?: GamePlayerOrderFulfillmentTypeEnum;
  status?: GamePlayerOrderFulfillmentStatusEnum;
  /** 幂等键。 */
  idempotencyKey?: string | null;
  /** 最近一次失败或转人工的原因；成功结算后为空。 */
  failureReason?: string | null;
  /** 账本处置，由服务端统一判定。 */
  disposition?: string | null;
  /**
   * 已投递次数。初次加三次重投仍未发出即转人工。
   * @format int32
   */
  attemptCount?: number;
  /**
   * 首次投递时刻（Unix 秒），未投递为 0。
   * @format int64
   */
  firstAttemptAt?: number;
  /**
   * 下一次允许投递或核对的 Unix 秒；仅发放意图与待核对状态非空。
   * @format int64
   */
  nextRetryAt?: number | null;
  /** 游戏服持久回执编号；只有字段全等的终局回执才填写。 */
  receiptId?: string | null;
  /**
   * 游戏服确认发放或扣除已持久化的时刻（Unix 秒）。
   * @format int64
   */
  committedAt?: number | null;
  /** 操作人。0=系统自动（支付回调或后台循环）；>0=人工操作（Admin 用户 Id）。 */
  operatorId?: string;
  /** 是否启用 */
  isEnabled?: boolean | null;
  /**
   * 创建时间
   * @format int64
   */
  createdTime?: number;
  /** 创建人 */
  createdName?: string | null;
  /**
   * 更新时间
   * @format int64
   */
  updateTime?: number | null;
  /** 更新人 */
  updatedName?: string | null;
  /** 行版本号（乐观锁） */
  rowVersion?: string | null;
}

export interface GamePlayerOrderFulfillmentDetailResponseSqlSugarPagedList {
  /** @format int32 */
  page?: number;
  /** @format int32 */
  pageSize?: number;
  /** @format int32 */
  total?: number;
  /** @format int32 */
  totalPages?: number;
  items?: GamePlayerOrderFulfillmentDetailResponse[] | null;
  hasPrevPage?: boolean;
  hasNextPage?: boolean;
}

/** 玩家订单履约分页查询输入参数。过滤字段严格锁定见 change BuildPageQuery 表。 */
export interface GamePlayerOrderFulfillmentPageRequest {
  searchKey?: string | null;
  /**
   * @format int32
   * @min 1
   * @max 2147483647
   */
  page?: number;
  /**
   * @format int32
   * @min 1
   * @max 100
   */
  pageSize?: number;
  orderBy?: string | null;
  isDescending?: boolean;
  areaId?: string | null;
  /** 来源订单 Id（账本 OrderId 为 long，非订单表的字符串 OrderId）。 */
  orderId?: string | null;
  /** 角色 Id。 */
  playerId?: string | null;
  /** 支付渠道/Provider（模糊匹配）。 */
  payChannel?: string | null;
  /** 第三方支付交易号（等值匹配）。 */
  providerTransactionId?: string | null;
  type?: GamePlayerOrderFulfillmentTypeEnum;
  status?: GamePlayerOrderFulfillmentStatusEnum;
  /** 商品编号（等值匹配）。 */
  productId?: string | null;
  /** 账号。 */
  accountId?: string | null;
  /** 操作人（>0 人工 / =0 系统自动）。 */
  operatorId?: string | null;
  /** 创建时间范围（[0]=起始, [1]=结束）。 */
  createTimeRange?: (number | null)[];
}

/**
 * 通用数据导出请求。实体标识由各业务 Service 的 Admin API 路由隐含
 * （URL = 实体），本 DTO 不携带 tableName 或任意表直查参数，
 * 以规避「任意表 + 自由 SQL」的越权攻击面。
 */
export interface GamePlayerOrderFulfillmentPageRequestDataExportRequest {
  /** 玩家订单履约分页查询输入参数。过滤字段严格锁定见 change BuildPageQuery 表。 */
  query?: GamePlayerOrderFulfillmentPageRequest;
  /** 可见列白名单。仅这些字段会被导出；非白名单或敏感字段一律不输出。 */
  columns?: ExportColumnRequest[] | null;
  /** 导出范围枚举。 */
  range?: ExportRangeEnum;
}

export interface GamePlayerOrderFulfillmentCompensatePostData {
  /**
   * 响应码，0 表示成功，失败时承载统一数字业务错误码（模块枚举 8 位数值，见 GameFrameX.Core/Enum/Errors 与 error-codes.json 码表）
   * @format int32
   */
  code: number;
  /** 错误或提示信息 */
  message: string;
  /**
   * 玩家订单履约高风险动作输出（信封统一后为三 host 通用）：RefundAsync / CompensateAsync / ResendAsync 成功响应的 data 对象契约。
   * Admin 端点返回本对象交 AdminResultFilter 自动包装 HttpJsonResultData，失败走 BusinessException 统一错误路径。
   */
  data: GamePlayerOrderFulfillmentActionResponse;
  /** 链路追踪标识，未启用追踪时为 null */
  trackId: string | null;
  /** 已退役字段：统一错误码体系（C265）下恒为 null，数字业务错误码承载在 code 字段 */
  errorCode: string | null;
  /** 响应类型（success/warning/error） */
  type: string | null;
  /**
   * Unix 时间戳（秒）
   * @format int64
   */
  time: number;
  extras: object | null;
}

export interface GamePlayerOrderFulfillmentDetailGetData {
  /**
   * 响应码，0 表示成功，失败时承载统一数字业务错误码（模块枚举 8 位数值，见 GameFrameX.Core/Enum/Errors 与 error-codes.json 码表）
   * @format int32
   */
  code: number;
  /** 错误或提示信息 */
  message: string;
  /**
   * 玩家订单履约输出参数。投影字段与实体同名：
   * 发放类型与状态、幂等键、失败原因、投递次数与下次尝试时刻、回执、订单快照（OrderId/PayChannel/ProviderTransactionId/ProductId/PlayerId/AreaId/AccountId/Amount）与审计列。
   */
  data: GamePlayerOrderFulfillmentDetailResponse;
  /** 链路追踪标识，未启用追踪时为 null */
  trackId: string | null;
  /** 已退役字段：统一错误码体系（C265）下恒为 null，数字业务错误码承载在 code 字段 */
  errorCode: string | null;
  /** 响应类型（success/warning/error） */
  type: string | null;
  /**
   * Unix 时间戳（秒）
   * @format int64
   */
  time: number;
  extras: object | null;
}

export type GamePlayerOrderFulfillmentExportPostData = any;

export interface GamePlayerOrderFulfillmentPagePostData {
  /**
   * 响应码，0 表示成功，失败时承载统一数字业务错误码（模块枚举 8 位数值，见 GameFrameX.Core/Enum/Errors 与 error-codes.json 码表）
   * @format int32
   */
  code: number;
  /** 错误或提示信息 */
  message: string;
  data: GamePlayerOrderFulfillmentDetailResponseSqlSugarPagedList;
  /** 链路追踪标识，未启用追踪时为 null */
  trackId: string | null;
  /** 已退役字段：统一错误码体系（C265）下恒为 null，数字业务错误码承载在 code 字段 */
  errorCode: string | null;
  /** 响应类型（success/warning/error） */
  type: string | null;
  /**
   * Unix 时间戳（秒）
   * @format int64
   */
  time: number;
  extras: object | null;
}

export interface GamePlayerOrderFulfillmentRefundPostData {
  /**
   * 响应码，0 表示成功，失败时承载统一数字业务错误码（模块枚举 8 位数值，见 GameFrameX.Core/Enum/Errors 与 error-codes.json 码表）
   * @format int32
   */
  code: number;
  /** 错误或提示信息 */
  message: string;
  /**
   * 玩家订单履约高风险动作输出（信封统一后为三 host 通用）：RefundAsync / CompensateAsync / ResendAsync 成功响应的 data 对象契约。
   * Admin 端点返回本对象交 AdminResultFilter 自动包装 HttpJsonResultData，失败走 BusinessException 统一错误路径。
   */
  data: GamePlayerOrderFulfillmentActionResponse;
  /** 链路追踪标识，未启用追踪时为 null */
  trackId: string | null;
  /** 已退役字段：统一错误码体系（C265）下恒为 null，数字业务错误码承载在 code 字段 */
  errorCode: string | null;
  /** 响应类型（success/warning/error） */
  type: string | null;
  /**
   * Unix 时间戳（秒）
   * @format int64
   */
  time: number;
  extras: object | null;
}

export interface GamePlayerOrderFulfillmentResendPostData {
  /**
   * 响应码，0 表示成功，失败时承载统一数字业务错误码（模块枚举 8 位数值，见 GameFrameX.Core/Enum/Errors 与 error-codes.json 码表）
   * @format int32
   */
  code: number;
  /** 错误或提示信息 */
  message: string;
  /**
   * 玩家订单履约高风险动作输出（信封统一后为三 host 通用）：RefundAsync / CompensateAsync / ResendAsync 成功响应的 data 对象契约。
   * Admin 端点返回本对象交 AdminResultFilter 自动包装 HttpJsonResultData，失败走 BusinessException 统一错误路径。
   */
  data: GamePlayerOrderFulfillmentActionResponse;
  /** 链路追踪标识，未启用追踪时为 null */
  trackId: string | null;
  /** 已退役字段：统一错误码体系（C265）下恒为 null，数字业务错误码承载在 code 字段 */
  errorCode: string | null;
  /** 响应类型（success/warning/error） */
  type: string | null;
  /**
   * Unix 时间戳（秒）
   * @format int64
   */
  time: number;
  extras: object | null;
}
