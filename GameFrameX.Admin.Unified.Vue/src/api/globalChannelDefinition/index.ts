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
  GlobalChannelDefinitionAddPostData,
  GlobalChannelDefinitionDeletePostData,
  GlobalChannelDefinitionDetailGetData,
  GlobalChannelDefinitionPagePostData,
  GlobalChannelDefinitionSelectPostData,
  GlobalChannelDefinitionSelectStringPostData,
  GlobalChannelDefinitionUpdatePostData,
} from "./types";
import {
  AddChannelDefinitionRequest,
  BaseDeleteRequest,
  BaseSelectPageRequest,
  PageChannelDefinitionRequest,
  UpdateChannelDefinitionRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GlobalChannelDefinition<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GlobalChannelDefinition
   * @name GlobalChannelDefinitionAddPost
   * @summary 新增
   * @request POST:/api/GlobalChannelDefinition/Add
   */
  globalChannelDefinitionAddPost = (
    data: AddChannelDefinitionRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalChannelDefinitionAddPostData, any>({
      path: `/api/GlobalChannelDefinition/Add`,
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
   * @tags GlobalChannelDefinition
   * @name GlobalChannelDefinitionDeletePost
   * @summary 删除渠道
   * @request POST:/api/GlobalChannelDefinition/Delete
   */
  globalChannelDefinitionDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalChannelDefinitionDeletePostData, any>({
      path: `/api/GlobalChannelDefinition/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags GlobalChannelDefinition
   * @name GlobalChannelDefinitionDetailGet
   * @summary 详情
   * @request GET:/api/GlobalChannelDefinition/Detail
   */
  globalChannelDefinitionDetailGet = (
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
    this.http.request<GlobalChannelDefinitionDetailGetData, any>({
      path: `/api/GlobalChannelDefinition/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags GlobalChannelDefinition
   * @name GlobalChannelDefinitionPagePost
   * @summary 分页查询
   * @request POST:/api/GlobalChannelDefinition/Page
   */
  globalChannelDefinitionPagePost = (
    data: PageChannelDefinitionRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalChannelDefinitionPagePostData, any>({
      path: `/api/GlobalChannelDefinition/Page`,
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
   * @tags GlobalChannelDefinition
   * @name GlobalChannelDefinitionSelectPost
   * @summary 获取选择器列表
   * @request POST:/api/GlobalChannelDefinition/Select
   */
  globalChannelDefinitionSelectPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalChannelDefinitionSelectPostData, any>({
      path: `/api/GlobalChannelDefinition/Select`,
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
   * @tags GlobalChannelDefinition
   * @name GlobalChannelDefinitionSelectStringPost
   * @summary 获取选择器列表（字符串 ID）
   * @request POST:/api/GlobalChannelDefinition/SelectString
   */
  globalChannelDefinitionSelectStringPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalChannelDefinitionSelectStringPostData, any>({
      path: `/api/GlobalChannelDefinition/SelectString`,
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
   * @tags GlobalChannelDefinition
   * @name GlobalChannelDefinitionUpdatePost
   * @summary 更新
   * @request POST:/api/GlobalChannelDefinition/Update
   */
  globalChannelDefinitionUpdatePost = (
    data: UpdateChannelDefinitionRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalChannelDefinitionUpdatePostData, any>({
      path: `/api/GlobalChannelDefinition/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
}

export const globalChannelDefinitionAddPost = (...args: Parameters<InstanceType<typeof GlobalChannelDefinition>['globalChannelDefinitionAddPost']>) => getAPI(GlobalChannelDefinition).globalChannelDefinitionAddPost(...args);
export const globalChannelDefinitionDeletePost = (...args: Parameters<InstanceType<typeof GlobalChannelDefinition>['globalChannelDefinitionDeletePost']>) => getAPI(GlobalChannelDefinition).globalChannelDefinitionDeletePost(...args);
export const globalChannelDefinitionDetailGet = (...args: Parameters<InstanceType<typeof GlobalChannelDefinition>['globalChannelDefinitionDetailGet']>) => getAPI(GlobalChannelDefinition).globalChannelDefinitionDetailGet(...args);
export const globalChannelDefinitionPagePost = (...args: Parameters<InstanceType<typeof GlobalChannelDefinition>['globalChannelDefinitionPagePost']>) => getAPI(GlobalChannelDefinition).globalChannelDefinitionPagePost(...args);
export const globalChannelDefinitionSelectPost = (...args: Parameters<InstanceType<typeof GlobalChannelDefinition>['globalChannelDefinitionSelectPost']>) => getAPI(GlobalChannelDefinition).globalChannelDefinitionSelectPost(...args);
export const globalChannelDefinitionSelectStringPost = (...args: Parameters<InstanceType<typeof GlobalChannelDefinition>['globalChannelDefinitionSelectStringPost']>) => getAPI(GlobalChannelDefinition).globalChannelDefinitionSelectStringPost(...args);
export const globalChannelDefinitionUpdatePost = (...args: Parameters<InstanceType<typeof GlobalChannelDefinition>['globalChannelDefinitionUpdatePost']>) => getAPI(GlobalChannelDefinition).globalChannelDefinitionUpdatePost(...args);
