/* eslint-disable */
/* tslint:disable */

/** 按目标应用查询可委派角色模板；服务端校验该应用的有效管理员身份。 */
export interface ApplicationGrantableRolesRequest {
  /** 目标应用标识，与应用请求头无关；不存在或未授权的应用统一按不存在处理。 */
  applicationId: string;
}

/** 指定应用内的成员授权请求（授予与撤销共用）。 */
export interface ApplicationMemberChangeRequest {
  /** 目标应用Id。 */
  applicationId: string;
  /** 被授权的后台账号Id。 */
  userId: string;
  /** 应用角色模板 Id 均须为正数，重复项按一个角色处理。必须显式传入集合。授予至少指定一个角色；仅显式空数组表示撤销全部。 */
  roleIds: number[];
}

/** 应用成员分页结果。 */
export interface ApplicationMemberPageResponse {
  /** 当前页成员。 */
  items?: ApplicationMemberResponse[] | null;
  /**
   * 成员总数。
   * @format int32
   */
  total?: number;
  /**
   * 页码，从1开始。
   * @format int32
   */
  page?: number;
  /**
   * 每页记录数。
   * @format int32
   */
  pageSize?: number;
}

/** 应用成员。 */
export interface ApplicationMemberResponse {
  /** 后台账号Id。 */
  userId?: string;
  /** 登录账号。 */
  account?: string | null;
  /** 真实姓名。 */
  realName?: string | null;
  /** 在本应用持有的角色模板。 */
  roles?: ApplicationMemberRoleResponse[] | null;
  /**
   * 最早一次授予时间，秒级时间戳。
   * @format int64
   */
  createdTime?: number;
}

/** 应用成员持有的角色模板。 */
export interface ApplicationMemberRoleResponse {
  /** 角色模板Id。 */
  id?: string;
  /** 角色模板名称。 */
  name?: string | null;
}

/** 应用成员分页查询请求。 */
export interface PageApplicationMemberRequest {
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
  /** 目标应用Id。 */
  applicationId: string;
  /** 按后台账号模糊过滤。 */
  account?: string | null;
}

export type ApplicationMemberGrantPostData = any;

export interface ApplicationMemberGrantableRolesPostData {
  /**
   * 响应码，0 表示成功，失败时承载统一数字业务错误码（模块枚举 8 位数值，见 GameFrameX.Core/Enum/Errors 与 error-codes.json 码表）
   * @format int32
   */
  code: number;
  /** 错误或提示信息 */
  message: string;
  data: ApplicationMemberRoleResponse[];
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

export interface ApplicationMemberPagePostData {
  /**
   * 响应码，0 表示成功，失败时承载统一数字业务错误码（模块枚举 8 位数值，见 GameFrameX.Core/Enum/Errors 与 error-codes.json 码表）
   * @format int32
   */
  code: number;
  /** 错误或提示信息 */
  message: string;
  /** 应用成员分页结果。 */
  data: ApplicationMemberPageResponse;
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

export type ApplicationMemberRevokePostData = any;
