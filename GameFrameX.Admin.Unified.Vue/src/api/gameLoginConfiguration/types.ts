/* eslint-disable */
/* tslint:disable */

export interface GameLoginConfigurationDeleteRequest {
  applicationId?: string;
  packageId?: string;
  channel?: string | null;
  provider?: string | null;
  revision?: string | null;
}

export interface GameLoginConfigurationFieldResponse {
  key?: string | null;
  label?: string | null;
  sensitive?: boolean;
}

export interface GameLoginConfigurationItemResponse {
  packageId?: string;
  channel?: string | null;
  provider?: string | null;
  enabled?: boolean;
  sourcePackageId?: string | null;
  fields?: Record<string, string> | null;
}

export interface GameLoginConfigurationListResponse {
  loginProviders?: string[] | null;
  weChatLoginSources?: string[] | null;
  providers?: GameLoginConfigurationProviderResponse[] | null;
  packages?: GameLoginConfigurationPackageResponse[] | null;
  items?: GameLoginConfigurationItemResponse[] | null;
}

export interface GameLoginConfigurationPackageResponse {
  id?: string;
  name?: string | null;
  channel?: string | null;
  revision?: string | null;
  hasPaymentCredentials?: boolean;
}

/** 更新当前应用共享的登录授权。 */
export interface GameLoginConfigurationPolicyUpdateRequest {
  weChatLoginSources: string[];
  previousWeChatLoginSources: string[];
  applicationId: string;
  loginProviders: string[];
  previousLoginProviders: string[];
}

export interface GameLoginConfigurationProviderResponse {
  name?: string | null;
  fields?: GameLoginConfigurationFieldResponse[] | null;
  supportsSharedCredentials?: boolean;
}

export interface GameLoginConfigurationSaveRequest {
  applicationId?: string;
  packageId?: string;
  channel?: string | null;
  provider?: string | null;
  revision?: string | null;
  enabled?: boolean;
  sourcePackageId?: string | null;
  fields?: Record<string, string> | null;
}

export type GameLoginConfigurationAddPostData = any;

export type GameLoginConfigurationDeletePostData = any;

export interface GameLoginConfigurationListPostData {
  /**
   * 响应码，0 表示成功，失败时承载统一数字业务错误码（模块枚举 8 位数值，见 GameFrameX.Core/Enum/Errors 与 error-codes.json 码表）
   * @format int32
   */
  code: number;
  /** 错误或提示信息 */
  message: string;
  data: GameLoginConfigurationListResponse;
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

export type GameLoginConfigurationUpdatePostData = any;

export type GameLoginConfigurationUpdatePolicyPostData = any;
