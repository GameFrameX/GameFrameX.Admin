/* eslint-disable */
/* tslint:disable */

import type { ExportColumnRequest, ExportRangeEnum } from "../_shared/data-contracts";

/** @format int32 */
export enum AdvertisementRewardStatusEnum {
  /** 已认领，待发放 */
  Pending = 1,
  /** 发放成功 */
  Success = 2,
  /** 发放失败 */
  Failed = 3,
}

/**
 * 广告奖励发放账本输出参数（后端跟进）。投影暴露实体全字段：
 * Provider/TransactionId/AdvertisementUnit/RoleId/UserId/AreaId/RewardItem/RewardAmount/Status/IdempotencyKey/FailureReason/IsSandbox + 审计列。
 */
export interface GameAdvertisementRewardResponse {
  /** Id */
  id?: string;
  /** 广告平台 Provider（TopOn / GoogleAdMob / UnityAds）。 */
  provider?: string | null;
  /** 平台交易号。TopOn trans_id / AdMob transaction_id / UnityAds oid。 */
  transactionId?: string | null;
  /** 广告位/单元。UnityAds 无则空。 */
  advertisementUnit?: string | null;
  /** 角色 Id。反查自 GameRoleEntity。 */
  roleId?: string | null;
  /** 用户 Id。来自平台 userId 参数。 */
  userId?: string;
  /** 区服 Id。来自角色 AreaId。 */
  areaId?: string;
  /** 奖励项名。 */
  rewardItem?: string | null;
  /** 奖励数量原文（字符串保留，平台可能传小数或字符串）。 */
  rewardAmount?: string | null;
  status?: AdvertisementRewardStatusEnum;
  /** 幂等键。adreward:{NormalizedProvider}:{TransactionId}。 */
  idempotencyKey?: string | null;
  /** 失败原因（仅 Failed 状态写）。 */
  failureReason?: string | null;
  /** 是否沙箱/测试回调。 */
  isSandbox?: boolean;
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

export interface GameAdvertisementRewardResponseSqlSugarPagedList {
  /** @format int32 */
  page?: number;
  /** @format int32 */
  pageSize?: number;
  /** @format int32 */
  total?: number;
  /** @format int32 */
  totalPages?: number;
  items?: GameAdvertisementRewardResponse[] | null;
  hasPrevPage?: boolean;
  hasNextPage?: boolean;
}

/**
 * 广告奖励发放账本分页/导出查询输入参数（后端跟进）。
 *
 * 过滤字段对齐前端检索表单：Provider/Status/RoleId 常用 + TransactionId/AdvertisementUnit/AreaId/时间范围 高级。
 */
export interface PageGameAdvertisementRewardEntityRequest {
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
  /** 广告平台 Provider（等值匹配，标准化值 TopOn / GoogleAdMob / UnityAds）。 */
  provider?: string | null;
  /** 平台交易号（等值匹配）。 */
  transactionId?: string | null;
  /** 角色 Id（等值匹配）。 */
  roleId?: string | null;
  /** 用户 Id。 */
  userId?: string | null;
  /** 广告位/单元（模糊匹配）。 */
  advertisementUnit?: string | null;
  status?: AdvertisementRewardStatusEnum;
  /** 创建时间范围（[0]=起始, [1]=结束）。 */
  createTimeRange?: (number | null)[];
}

/**
 * 通用数据导出请求。实体标识由各业务 Service 的 Admin API 路由隐含
 * （URL = 实体），本 DTO 不携带 tableName 或任意表直查参数，
 * 以规避「任意表 + 自由 SQL」的越权攻击面。
 */
export interface PageGameAdvertisementRewardEntityRequestDataExportRequest {
  /**
   * 广告奖励发放账本分页/导出查询输入参数（后端跟进）。
   *
   * 过滤字段对齐前端检索表单：Provider/Status/RoleId 常用 + TransactionId/AdvertisementUnit/AreaId/时间范围 高级。
   */
  query?: PageGameAdvertisementRewardEntityRequest;
  /** 可见列白名单。仅这些字段会被导出；非白名单或敏感字段一律不输出。 */
  columns?: ExportColumnRequest[] | null;
  /** 导出范围枚举。 */
  range?: ExportRangeEnum;
}

export interface GameAdvertisementRewardDetailGetData {
  /**
   * 响应码，0 表示成功，失败时承载统一数字业务错误码（模块枚举 8 位数值，见 GameFrameX.Core/Enum/Errors 与 error-codes.json 码表）
   * @format int32
   */
  code: number;
  /** 错误或提示信息 */
  message: string;
  /**
   * 广告奖励发放账本输出参数（后端跟进）。投影暴露实体全字段：
   * Provider/TransactionId/AdvertisementUnit/RoleId/UserId/AreaId/RewardItem/RewardAmount/Status/IdempotencyKey/FailureReason/IsSandbox + 审计列。
   */
  data: GameAdvertisementRewardResponse;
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

export type GameAdvertisementRewardExportPostData = any;

export interface GameAdvertisementRewardPagePostData {
  /**
   * 响应码，0 表示成功，失败时承载统一数字业务错误码（模块枚举 8 位数值，见 GameFrameX.Core/Enum/Errors 与 error-codes.json 码表）
   * @format int32
   */
  code: number;
  /** 错误或提示信息 */
  message: string;
  data: GameAdvertisementRewardResponseSqlSugarPagedList;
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
