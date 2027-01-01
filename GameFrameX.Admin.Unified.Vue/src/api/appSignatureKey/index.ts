/* eslint-disable */
/* tslint:disable */
/*
 * ---------------------------------------------------------------
 * ## THIS FILE WAS GENERATED VIA SWAGGER-TYPESCRIPT-API        ##
 * ##                                                           ##
 * ## AUTHOR: acacode                                           ##
 * ## SOURCE: https://github.com/acacode/swagger-typescript-api ##
 * ---------------------------------------------------------------
 */

import {
  AppSignatureKeyAddPostData,
  AppSignatureKeyAddRequest,
  AppSignatureKeyDisablePostData,
  AppSignatureKeyEnablePostData,
  AppSignatureKeyPagePostData,
  AppSignatureKeyRenewPostData,
  AppSignatureKeyRenewRequest,
  AppSignatureKeyRotatePostData,
  AppSignatureKeyRotateRequest,
  PageAppSignatureKeyRequest,
} from "./types";
import {
  BaseIdRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class AppSignatureKey<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags AppSignatureKey
   * @name AppSignatureKeyAddPost
   * @summary 新增签名密钥：服务端随机生成 Kid + HMAC 密钥明文，响应一次性回显。 适合为同一应用并行放置多把 key（多版本客户端各持一把互不影响）；多版本客户端共用主库密钥环。
   * @request POST:/api/AppSignatureKey/Add
   */
  appSignatureKeyAddPost = (
    data: AppSignatureKeyAddRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<AppSignatureKeyAddPostData, any>({
      path: `/api/AppSignatureKey/Add`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags AppSignatureKey
   * @name AppSignatureKeyDisablePost
   * @summary 禁用密钥：立即拒签该 key 的请求（20300003），不影响同应用其余 key（单 key 失效不殃及全应用，R5）。
   * @request POST:/api/AppSignatureKey/Disable
   */
  appSignatureKeyDisablePost = (
    data: BaseIdRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<AppSignatureKeyDisablePostData, any>({
      path: `/api/AppSignatureKey/Disable`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags AppSignatureKey
   * @name AppSignatureKeyEnablePost
   * @summary 启用密钥。
   * @request POST:/api/AppSignatureKey/Enable
   */
  appSignatureKeyEnablePost = (
    data: BaseIdRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<AppSignatureKeyEnablePostData, any>({
      path: `/api/AppSignatureKey/Enable`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags AppSignatureKey
   * @name AppSignatureKeyPagePost
   * @summary 分页查询签名密钥（元数据，密钥固定脱敏 ******，明文永不回显）。
   * @request POST:/api/AppSignatureKey/Page
   */
  appSignatureKeyPagePost = (
    data: PageAppSignatureKeyRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<AppSignatureKeyPagePostData, any>({
      path: `/api/AppSignatureKey/Page`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags AppSignatureKey
   * @name AppSignatureKeyRenewPost
   * @summary 续租：仅更新到期时间（null = 改为永不过期），不产生新密钥、不改动 Kid 与明文。 典型用途：RotateAsync 后客户端切换进度不及预期，延长旧 key 双活窗口。
   * @request POST:/api/AppSignatureKey/Renew
   */
  appSignatureKeyRenewPost = (
    data: AppSignatureKeyRenewRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<AppSignatureKeyRenewPostData, any>({
      path: `/api/AppSignatureKey/Renew`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags AppSignatureKey
   * @name AppSignatureKeyRotatePost
   * @summary 轮换签名密钥（双活语义）：新插一把立即生效的 key，旧 key 不禁用不删除 —— 新旧在旧 key 到期/禁用前同时可验签，客户端可在双活窗口内任意时刻切换，切换零中断。 当前最新生效 key 会被打 RotatedTime 标记（纯元数据，不影响验签）； 可选同时收窄旧 key 到期时间（OldKeyExpireTime）以控制双活窗口长度。
   * @request POST:/api/AppSignatureKey/Rotate
   */
  appSignatureKeyRotatePost = (
    data: AppSignatureKeyRotateRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<AppSignatureKeyRotatePostData, any>({
      path: `/api/AppSignatureKey/Rotate`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
}

export const appSignatureKeyAddPost = (...args: Parameters<InstanceType<typeof AppSignatureKey>['appSignatureKeyAddPost']>) => getAPI(AppSignatureKey).appSignatureKeyAddPost(...args);
export const appSignatureKeyDisablePost = (...args: Parameters<InstanceType<typeof AppSignatureKey>['appSignatureKeyDisablePost']>) => getAPI(AppSignatureKey).appSignatureKeyDisablePost(...args);
export const appSignatureKeyEnablePost = (...args: Parameters<InstanceType<typeof AppSignatureKey>['appSignatureKeyEnablePost']>) => getAPI(AppSignatureKey).appSignatureKeyEnablePost(...args);
export const appSignatureKeyPagePost = (...args: Parameters<InstanceType<typeof AppSignatureKey>['appSignatureKeyPagePost']>) => getAPI(AppSignatureKey).appSignatureKeyPagePost(...args);
export const appSignatureKeyRenewPost = (...args: Parameters<InstanceType<typeof AppSignatureKey>['appSignatureKeyRenewPost']>) => getAPI(AppSignatureKey).appSignatureKeyRenewPost(...args);
export const appSignatureKeyRotatePost = (...args: Parameters<InstanceType<typeof AppSignatureKey>['appSignatureKeyRotatePost']>) => getAPI(AppSignatureKey).appSignatureKeyRotatePost(...args);
