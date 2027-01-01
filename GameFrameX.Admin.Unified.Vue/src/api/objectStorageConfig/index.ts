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
  AddObjectStorageConfigRequest,
  ObjectStorageConfigAddPostData,
  ObjectStorageConfigDeletePostData,
  ObjectStorageConfigDetailGetData,
  ObjectStorageConfigPagePostData,
  ObjectStorageConfigProvidersGetData,
  ObjectStorageConfigSchemaGetData,
  ObjectStorageConfigTestConnectionGetData,
  ObjectStorageConfigUpdatePostData,
  PageObjectStorageConfigRequest,
  UpdateObjectStorageConfigRequest,
} from "./types";
import {
  BaseDeleteRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class ObjectStorageConfig<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags ObjectStorageConfig
   * @name ObjectStorageConfigAddPost
   * @summary 新增配置。校验 Provider 已注册、规范化 ConfigJson；若启用则在事务内停用其它配置。
   * @request POST:/api/ObjectStorageConfig/Add
   */
  objectStorageConfigAddPost = (
    data: AddObjectStorageConfigRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<ObjectStorageConfigAddPostData, any>({
      path: `/api/ObjectStorageConfig/Add`,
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
   * @tags ObjectStorageConfig
   * @name ObjectStorageConfigDeletePost
   * @summary 删除
   * @request POST:/api/ObjectStorageConfig/Delete
   */
  objectStorageConfigDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<ObjectStorageConfigDeletePostData, any>({
      path: `/api/ObjectStorageConfig/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags ObjectStorageConfig
   * @name ObjectStorageConfigDetailGet
   * @summary 详情
   * @request GET:/api/ObjectStorageConfig/Detail
   */
  objectStorageConfigDetailGet = (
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
    this.http.request<ObjectStorageConfigDetailGetData, any>({
      path: `/api/ObjectStorageConfig/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags ObjectStorageConfig
   * @name ObjectStorageConfigPagePost
   * @summary 分页查询
   * @request POST:/api/ObjectStorageConfig/Page
   */
  objectStorageConfigPagePost = (
    data: PageObjectStorageConfigRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<ObjectStorageConfigPagePostData, any>({
      path: `/api/ObjectStorageConfig/Page`,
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
   * @tags ObjectStorageConfig
   * @name ObjectStorageConfigProvidersGet
   * @summary 获取所有支持的存储提供商清单。
   * @request GET:/api/ObjectStorageConfig/Providers
   */
  objectStorageConfigProvidersGet = (params: RequestParams = {}) =>
    this.http.request<ObjectStorageConfigProvidersGetData, any>({
      path: `/api/ObjectStorageConfig/Providers`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags ObjectStorageConfig
   * @name ObjectStorageConfigSchemaGet
   * @summary 获取指定提供商的配置字段 Schema。
   * @request GET:/api/ObjectStorageConfig/Schema
   */
  objectStorageConfigSchemaGet = (
    query?: {
      provider?: string;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<ObjectStorageConfigSchemaGetData, any>({
      path: `/api/ObjectStorageConfig/Schema`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags ObjectStorageConfig
   * @name ObjectStorageConfigTestConnectionGet
   * @summary 使用已保存配置测试连通性（不回显凭证）。
   * @request GET:/api/ObjectStorageConfig/TestConnection
   */
  objectStorageConfigTestConnectionGet = (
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
    this.http.request<ObjectStorageConfigTestConnectionGetData, any>({
      path: `/api/ObjectStorageConfig/TestConnection`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags ObjectStorageConfig
   * @name ObjectStorageConfigUpdatePost
   * @summary 更新配置。Provider 必须与既有记录一致；ConfigJson 规范化（****** 沿用旧值）；启用时事务停用其它。
   * @request POST:/api/ObjectStorageConfig/Update
   */
  objectStorageConfigUpdatePost = (
    data: UpdateObjectStorageConfigRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<ObjectStorageConfigUpdatePostData, any>({
      path: `/api/ObjectStorageConfig/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
}

export const objectStorageConfigAddPost = (...args: Parameters<InstanceType<typeof ObjectStorageConfig>['objectStorageConfigAddPost']>) => getAPI(ObjectStorageConfig).objectStorageConfigAddPost(...args);
export const objectStorageConfigDeletePost = (...args: Parameters<InstanceType<typeof ObjectStorageConfig>['objectStorageConfigDeletePost']>) => getAPI(ObjectStorageConfig).objectStorageConfigDeletePost(...args);
export const objectStorageConfigDetailGet = (...args: Parameters<InstanceType<typeof ObjectStorageConfig>['objectStorageConfigDetailGet']>) => getAPI(ObjectStorageConfig).objectStorageConfigDetailGet(...args);
export const objectStorageConfigPagePost = (...args: Parameters<InstanceType<typeof ObjectStorageConfig>['objectStorageConfigPagePost']>) => getAPI(ObjectStorageConfig).objectStorageConfigPagePost(...args);
export const objectStorageConfigProvidersGet = (...args: Parameters<InstanceType<typeof ObjectStorageConfig>['objectStorageConfigProvidersGet']>) => getAPI(ObjectStorageConfig).objectStorageConfigProvidersGet(...args);
export const objectStorageConfigSchemaGet = (...args: Parameters<InstanceType<typeof ObjectStorageConfig>['objectStorageConfigSchemaGet']>) => getAPI(ObjectStorageConfig).objectStorageConfigSchemaGet(...args);
export const objectStorageConfigTestConnectionGet = (...args: Parameters<InstanceType<typeof ObjectStorageConfig>['objectStorageConfigTestConnectionGet']>) => getAPI(ObjectStorageConfig).objectStorageConfigTestConnectionGet(...args);
export const objectStorageConfigUpdatePost = (...args: Parameters<InstanceType<typeof ObjectStorageConfig>['objectStorageConfigUpdatePost']>) => getAPI(ObjectStorageConfig).objectStorageConfigUpdatePost(...args);
