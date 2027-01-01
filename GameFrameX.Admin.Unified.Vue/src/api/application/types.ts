/* eslint-disable */
/* tslint:disable */

/** 创建应用请求。 */
export interface AddApplicationRequest {
  /**
   * 应用名称。
   * @minLength 1
   */
  name: string;
  /**
   * 应用编码，全系统唯一。
   * @minLength 1
   */
  code: string;
  /** 备注。 */
  remark?: string | null;
  /** 新建应用的Id，由服务端回填，不接受入参。 */
  id?: string;
}

/** 更新当前应用共享的登录授权。 */
export interface ApplicationLoginSettingsUpdateRequest {
  weChatLoginSources: string[];
  previousWeChatLoginSources: string[];
  applicationId: string;
  loginProviders: string[];
  previousLoginProviders: string[];
}

/** 应用信息。 */
export interface ApplicationResponse {
  /** 应用Id。 */
  id?: string;
  /** 应用名称。 */
  name?: string | null;
  /** 应用编码。 */
  code?: string | null;
  /** 乐观锁版本。 */
  rowVersion?: string;
  /**
   * 创建时间，秒级时间戳。
   * @format int64
   */
  createdTime?: number;
  /** 是否启用。 */
  isEnabled?: boolean;
  /** 备注。 */
  remark?: string | null;
}

/** 本人已授权应用列表。 */
export interface MyApplicationListResponse {
  /** 服务端提供的登录方式。 */
  availableLoginProviders?: string[] | null;
  /** 已授权应用。零授权为空集合。 */
  items?: MyApplicationResponse[] | null;
  /**
   * 已授权应用总数。零授权为零。
   * @format int32
   */
  total?: number;
}

/** 本人已授权的应用。 */
export interface MyApplicationResponse {
  /** 本应用授权共享的微信凭据来源分包。 */
  weChatLoginSources?: string[] | null;
  /** 应用允许的登录方式。 */
  loginProviders?: string[] | null;
  /** 应用Id。 */
  id?: string;
  /** 应用名称。 */
  name?: string | null;
  /** 应用编码。 */
  code?: string | null;
  /** 是否为默认应用：本人已授权应用中创建最早的一个。 */
  isDefault?: boolean;
}

export interface ApplicationAddPostData {
  /**
   * 响应码，0 表示成功，失败时承载统一数字业务错误码（模块枚举 8 位数值，见 GameFrameX.Core/Enum/Errors 与 error-codes.json 码表）
   * @format int32
   */
  code: number;
  /** 错误或提示信息 */
  message: string;
  /** 应用信息。 */
  data: ApplicationResponse;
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

export interface ApplicationMyListPostData {
  /**
   * 响应码，0 表示成功，失败时承载统一数字业务错误码（模块枚举 8 位数值，见 GameFrameX.Core/Enum/Errors 与 error-codes.json 码表）
   * @format int32
   */
  code: number;
  /** 错误或提示信息 */
  message: string;
  /** 本人已授权应用列表。 */
  data: MyApplicationListResponse;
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

export type ApplicationUpdateLoginSettingsPostData = any;
