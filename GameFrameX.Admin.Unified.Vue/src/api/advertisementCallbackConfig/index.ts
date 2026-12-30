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
  AddAdvertisementCallbackConfigRequest,
  AdvertisementCallbackConfigAddPostData,
  AdvertisementCallbackConfigDeletePostData,
  AdvertisementCallbackConfigDetailGetData,
  AdvertisementCallbackConfigPagePostData,
  AdvertisementCallbackConfigProvidersGetData,
  AdvertisementCallbackConfigSchemaGetData,
  AdvertisementCallbackConfigUpdatePostData,
  PageAdvertisementCallbackConfigRequest,
  UpdateAdvertisementCallbackConfigRequest,
} from "./types";
import {
  BaseDeleteRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class AdvertisementCallbackConfig<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags advertisementCallbackConfig
   * @name AdvertisementCallbackConfigAddPost
   * @summary 新增
   * @request POST:/api/advertisementCallbackConfig/add
   */
  advertisementCallbackConfigAddPost = (
    data: AddAdvertisementCallbackConfigRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<AdvertisementCallbackConfigAddPostData, any>({
      path: `/api/advertisementCallbackConfig/add`,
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
   * @tags advertisementCallbackConfig
   * @name AdvertisementCallbackConfigDeletePost
   * @summary 删除
   * @request POST:/api/advertisementCallbackConfig/delete
   */
  advertisementCallbackConfigDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<AdvertisementCallbackConfigDeletePostData, any>({
      path: `/api/advertisementCallbackConfig/delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags advertisementCallbackConfig
   * @name AdvertisementCallbackConfigDetailGet
   * @summary 详情
   * @request GET:/api/advertisementCallbackConfig/detail
   */
  advertisementCallbackConfigDetailGet = (
    query: {
      /**
       * @format int64
       * @min 1
       * @max 9223372036854776000
       */
      id: number;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<AdvertisementCallbackConfigDetailGetData, any>({
      path: `/api/advertisementCallbackConfig/detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags advertisementCallbackConfig
   * @name AdvertisementCallbackConfigPagePost
   * @summary 分页查询
   * @request POST:/api/advertisementCallbackConfig/page
   */
  advertisementCallbackConfigPagePost = (
    data: PageAdvertisementCallbackConfigRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<AdvertisementCallbackConfigPagePostData, any>({
      path: `/api/advertisementCallbackConfig/page`,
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
   * @tags advertisementCallbackConfig
   * @name AdvertisementCallbackConfigProvidersGet
   * @summary 取得广告 Provider 清单；平台身份不能代替当前应用的清单动作授权。
   * @request GET:/api/advertisementCallbackConfig/providers
   */
  advertisementCallbackConfigProvidersGet = (params: RequestParams = {}) =>
    this.http.request<AdvertisementCallbackConfigProvidersGetData, any>({
      path: `/api/advertisementCallbackConfig/providers`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags advertisementCallbackConfig
   * @name AdvertisementCallbackConfigSchemaGet
   * @summary 取得当前应用已授权广告配置动作的字段描述，返回元数据前实时验证该独立入口权限。
   * @request GET:/api/advertisementCallbackConfig/schema
   */
  advertisementCallbackConfigSchemaGet = (
    query?: {
      provider?: string;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<AdvertisementCallbackConfigSchemaGetData, any>({
      path: `/api/advertisementCallbackConfig/schema`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags advertisementCallbackConfig
   * @name AdvertisementCallbackConfigUpdatePost
   * @summary 更新
   * @request POST:/api/advertisementCallbackConfig/update
   */
  advertisementCallbackConfigUpdatePost = (
    data: UpdateAdvertisementCallbackConfigRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<AdvertisementCallbackConfigUpdatePostData, any>({
      path: `/api/advertisementCallbackConfig/update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const advertisementCallbackConfigAddPost = (...args: Parameters<InstanceType<typeof AdvertisementCallbackConfig>['advertisementCallbackConfigAddPost']>) => getAPI(AdvertisementCallbackConfig).advertisementCallbackConfigAddPost(...args);
export const advertisementCallbackConfigDeletePost = (...args: Parameters<InstanceType<typeof AdvertisementCallbackConfig>['advertisementCallbackConfigDeletePost']>) => getAPI(AdvertisementCallbackConfig).advertisementCallbackConfigDeletePost(...args);
export const advertisementCallbackConfigDetailGet = (...args: Parameters<InstanceType<typeof AdvertisementCallbackConfig>['advertisementCallbackConfigDetailGet']>) => getAPI(AdvertisementCallbackConfig).advertisementCallbackConfigDetailGet(...args);
export const advertisementCallbackConfigPagePost = (...args: Parameters<InstanceType<typeof AdvertisementCallbackConfig>['advertisementCallbackConfigPagePost']>) => getAPI(AdvertisementCallbackConfig).advertisementCallbackConfigPagePost(...args);
export const advertisementCallbackConfigProvidersGet = (...args: Parameters<InstanceType<typeof AdvertisementCallbackConfig>['advertisementCallbackConfigProvidersGet']>) => getAPI(AdvertisementCallbackConfig).advertisementCallbackConfigProvidersGet(...args);
export const advertisementCallbackConfigSchemaGet = (...args: Parameters<InstanceType<typeof AdvertisementCallbackConfig>['advertisementCallbackConfigSchemaGet']>) => getAPI(AdvertisementCallbackConfig).advertisementCallbackConfigSchemaGet(...args);
export const advertisementCallbackConfigUpdatePost = (...args: Parameters<InstanceType<typeof AdvertisementCallbackConfig>['advertisementCallbackConfigUpdatePost']>) => getAPI(AdvertisementCallbackConfig).advertisementCallbackConfigUpdatePost(...args);
