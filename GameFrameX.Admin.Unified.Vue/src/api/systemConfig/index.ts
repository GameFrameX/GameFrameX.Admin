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
  AddConfigRequest,
  DeleteConfigRequest,
  PageConfigRequest,
  SystemConfigAddPostData,
  SystemConfigBatchDeletePostData,
  SystemConfigBatchDeletePostPayload,
  SystemConfigDeletePostData,
  SystemConfigDetailGetData,
  SystemConfigGroupListGetData,
  SystemConfigListGetData,
  SystemConfigPagePostData,
  SystemConfigUpdatePostData,
  UpdateConfigRequest,
} from "./types";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class SystemConfig<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags SystemConfig
   * @name SystemConfigAddPost
   * @summary 增加参数配置
   * @request POST:/api/SystemConfig/Add
   */
  systemConfigAddPost = (data: AddConfigRequest, params: RequestParams = {}) =>
    this.http.request<SystemConfigAddPostData, any>({
      path: `/api/SystemConfig/Add`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemConfig
   * @name SystemConfigBatchDeletePost
   * @summary 批量删除参数配置
   * @request POST:/api/SystemConfig/BatchDelete
   */
  systemConfigBatchDeletePost = (
    data: SystemConfigBatchDeletePostPayload,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemConfigBatchDeletePostData, any>({
      path: `/api/SystemConfig/BatchDelete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemConfig
   * @name SystemConfigDeletePost
   * @summary 删除参数配置
   * @request POST:/api/SystemConfig/Delete
   */
  systemConfigDeletePost = (
    data: DeleteConfigRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemConfigDeletePostData, any>({
      path: `/api/SystemConfig/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemConfig
   * @name SystemConfigDetailGet
   * @summary 获取参数配置详情
   * @request GET:/api/SystemConfig/Detail
   */
  systemConfigDetailGet = (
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
    this.http.request<SystemConfigDetailGetData, any>({
      path: `/api/SystemConfig/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemConfig
   * @name SystemConfigGroupListGet
   * @summary 获取分组列表
   * @request GET:/api/SystemConfig/GroupList
   */
  systemConfigGroupListGet = (params: RequestParams = {}) =>
    this.http.request<SystemConfigGroupListGetData, any>({
      path: `/api/SystemConfig/GroupList`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemConfig
   * @name SystemConfigListGet
   * @summary 获取参数配置列表
   * @request GET:/api/SystemConfig/List
   */
  systemConfigListGet = (params: RequestParams = {}) =>
    this.http.request<SystemConfigListGetData, any>({
      path: `/api/SystemConfig/List`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemConfig
   * @name SystemConfigPagePost
   * @summary 获取参数配置分页列表
   * @request POST:/api/SystemConfig/Page
   */
  systemConfigPagePost = (
    data: PageConfigRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemConfigPagePostData, any>({
      path: `/api/SystemConfig/Page`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemConfig
   * @name SystemConfigUpdatePost
   * @summary 更新参数配置
   * @request POST:/api/SystemConfig/Update
   */
  systemConfigUpdatePost = (
    data: UpdateConfigRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemConfigUpdatePostData, any>({
      path: `/api/SystemConfig/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
}

export const systemConfigAddPost = (...args: Parameters<InstanceType<typeof SystemConfig>['systemConfigAddPost']>) => getAPI(SystemConfig).systemConfigAddPost(...args);
export const systemConfigBatchDeletePost = (...args: Parameters<InstanceType<typeof SystemConfig>['systemConfigBatchDeletePost']>) => getAPI(SystemConfig).systemConfigBatchDeletePost(...args);
export const systemConfigDeletePost = (...args: Parameters<InstanceType<typeof SystemConfig>['systemConfigDeletePost']>) => getAPI(SystemConfig).systemConfigDeletePost(...args);
export const systemConfigDetailGet = (...args: Parameters<InstanceType<typeof SystemConfig>['systemConfigDetailGet']>) => getAPI(SystemConfig).systemConfigDetailGet(...args);
export const systemConfigGroupListGet = (...args: Parameters<InstanceType<typeof SystemConfig>['systemConfigGroupListGet']>) => getAPI(SystemConfig).systemConfigGroupListGet(...args);
export const systemConfigListGet = (...args: Parameters<InstanceType<typeof SystemConfig>['systemConfigListGet']>) => getAPI(SystemConfig).systemConfigListGet(...args);
export const systemConfigPagePost = (...args: Parameters<InstanceType<typeof SystemConfig>['systemConfigPagePost']>) => getAPI(SystemConfig).systemConfigPagePost(...args);
export const systemConfigUpdatePost = (...args: Parameters<InstanceType<typeof SystemConfig>['systemConfigUpdatePost']>) => getAPI(SystemConfig).systemConfigUpdatePost(...args);
