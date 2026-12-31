/* eslint-disable */
/* tslint:disable */

import type { BaseSelectPageResponse, BaseSelectPageStringResponse } from "../_shared/data-contracts";

/** 游戏角色增加输入参数 */
export interface GamePlayerCreateRequest {
  /** 角色Id */
  playerId?: string | null;
  /** 用户ID */
  userId?: string;
  /** 区服Id */
  areaId?: string;
  /** 名称 */
  name?: string | null;
  /** 详细描述 */
  description?: string | null;
  /**
   * 角色当前的等级
   * @format int64
   */
  level?: number | null;
  /**
   * 角色最后一次登录时间
   * @format int64
   */
  lastLoginTime?: number | null;
}

/** 游戏角色分页查询输入参数 */
export interface GamePlayerPageRequest {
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
  /** 用户ID */
  userId?: string | null;
  /** 角色ID */
  playerId?: string | null;
  /** 是否是沙盒账户 */
  isSandbox?: boolean | null;
  /** 名称 */
  name?: string | null;
  /**
   * 角色当前的等级
   * @format int64
   */
  level?: number | null;
  /** 注册时间范围 */
  registerTime?: number[] | null;
  /** 最后登录时间范围 */
  lastLoginTime?: number[] | null;
  /**
   * 累充最小值(分)
   * @format int32
   */
  rechargeMin?: number | null;
  /**
   * 累充最大值(分)
   * @format int32
   */
  rechargeMax?: number | null;
}

/** 游戏角色输出参数 */
export interface GamePlayerPageResponse {
  /** 角色Id */
  playerId?: string | null;
  /** 主键Id */
  id?: string;
  /** 用户ID */
  userId?: string;
  /** 区服Id */
  areaId?: string;
  /** 名称 */
  name?: string | null;
  /** 详细描述 */
  description?: string | null;
  /**
   * 角色当前的等级
   * @format int64
   */
  level?: number | null;
  /** 是否是沙盒账户 */
  isSandbox?: boolean | null;
  /**
   * 角色最后一次登录时间
   * @format int64
   */
  lastLoginTime?: number | null;
  /**
   * 角色注册时间
   * @format int64
   */
  createTime?: number | null;
  /**
   * 在先时长
   * @format int64
   */
  onlineTime?: number;
  /**
   * 当前关卡
   * @format int32
   */
  currentLevelConfigId?: number;
  /**
   * 累充
   * @format int32
   */
  allRecharge?: number;
  /**
   * 创建时间
   * @format int64
   */
  createdTime?: number;
  /** 行版本（乐观锁） */
  rowVersion?: string | null;
}

export interface GamePlayerPageResponseSqlSugarPagedList {
  /** @format int32 */
  page?: number;
  /** @format int32 */
  pageSize?: number;
  /** @format int32 */
  total?: number;
  /** @format int32 */
  totalPages?: number;
  items?: GamePlayerPageResponse[] | null;
  hasPrevPage?: boolean;
  hasNextPage?: boolean;
}

/** 游戏角色更新输入参数 */
export interface GamePlayerUpdateRequest {
  /** 角色Id */
  playerId?: string | null;
  /** 用户ID */
  userId?: string;
  /** 区服Id */
  areaId?: string;
  /** 名称 */
  name?: string | null;
  /** 详细描述 */
  description?: string | null;
  /**
   * 角色当前的等级
   * @format int64
   */
  level?: number | null;
  /**
   * 角色最后一次登录时间
   * @format int64
   */
  lastLoginTime?: number | null;
  /** 主键Id */
  id: string;
  /**
   * 客户端读取记录时的版本号。
   * @min 0
   * @max 9223372036854776000
   */
  rowVersion: string;
}

export interface GamePlayerAddPostData {
  /**
   * 响应码，0 表示成功，失败时承载统一数字业务错误码（模块枚举 8 位数值，见 GameFrameX.Core/Enum/Errors 与 error-codes.json 码表）
   * @format int32
   */
  code: number;
  /** 错误或提示信息 */
  message: string;
  /** 游戏角色输出参数 */
  data: GamePlayerPageResponse;
  /** 链路追踪标识，未启用追踪时为 null */
  trackId: string | null;
  /** 响应类型（success/warning/error） */
  type: string | null;
  /**
   * Unix 时间戳（秒）
   * @format int64
   */
  time: number;
  extras: object | null;
}

export type GamePlayerDeletePostData = any;

export interface GamePlayerDetailGetData {
  /**
   * 响应码，0 表示成功，失败时承载统一数字业务错误码（模块枚举 8 位数值，见 GameFrameX.Core/Enum/Errors 与 error-codes.json 码表）
   * @format int32
   */
  code: number;
  /** 错误或提示信息 */
  message: string;
  /** 游戏角色输出参数 */
  data: GamePlayerPageResponse;
  /** 链路追踪标识，未启用追踪时为 null */
  trackId: string | null;
  /** 响应类型（success/warning/error） */
  type: string | null;
  /**
   * Unix 时间戳（秒）
   * @format int64
   */
  time: number;
  extras: object | null;
}

export interface GamePlayerPagePostData {
  /**
   * 响应码，0 表示成功，失败时承载统一数字业务错误码（模块枚举 8 位数值，见 GameFrameX.Core/Enum/Errors 与 error-codes.json 码表）
   * @format int32
   */
  code: number;
  /** 错误或提示信息 */
  message: string;
  data: GamePlayerPageResponseSqlSugarPagedList;
  /** 链路追踪标识，未启用追踪时为 null */
  trackId: string | null;
  /** 响应类型（success/warning/error） */
  type: string | null;
  /**
   * Unix 时间戳（秒）
   * @format int64
   */
  time: number;
  extras: object | null;
}

export interface GamePlayerSelectPostData {
  /**
   * 响应码，0 表示成功，失败时承载统一数字业务错误码（模块枚举 8 位数值，见 GameFrameX.Core/Enum/Errors 与 error-codes.json 码表）
   * @format int32
   */
  code: number;
  /** 错误或提示信息 */
  message: string;
  data: BaseSelectPageResponse[];
  /** 链路追踪标识，未启用追踪时为 null */
  trackId: string | null;
  /** 响应类型（success/warning/error） */
  type: string | null;
  /**
   * Unix 时间戳（秒）
   * @format int64
   */
  time: number;
  extras: object | null;
}

export interface GamePlayerSelectStringPostData {
  /**
   * 响应码，0 表示成功，失败时承载统一数字业务错误码（模块枚举 8 位数值，见 GameFrameX.Core/Enum/Errors 与 error-codes.json 码表）
   * @format int32
   */
  code: number;
  /** 错误或提示信息 */
  message: string;
  data: BaseSelectPageStringResponse[];
  /** 链路追踪标识，未启用追踪时为 null */
  trackId: string | null;
  /** 响应类型（success/warning/error） */
  type: string | null;
  /**
   * Unix 时间戳（秒）
   * @format int64
   */
  time: number;
  extras: object | null;
}

export type GamePlayerSyncPostData = any;

export type GamePlayerUpdatePostData = any;

export type GamePlayerUpdateToSandBoxPostData = any;

export type GamePlayerUpdateToUnSandBoxPostData = any;
