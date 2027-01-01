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
  SystemCacheDeleteByPreKeyPostData,
  SystemCacheDeletePostData,
  SystemCacheKeyListGetData,
  SystemCacheKeysByPrefixKeyGetData,
  SystemCacheValueGetData,
} from "./types";
import { HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class SystemCache<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags SystemCache
   * @name SystemCacheDeletePost
   * @summary 管理端只允许显式应用及来源模块命名空间，不暴露会话、授权和未知历史缓存。
   * @request POST:/api/SystemCache/Delete
   */
  systemCacheDeletePost = (
    query?: {
      key?: string;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<SystemCacheDeletePostData, any>({
      path: `/api/SystemCache/Delete`,
      method: "POST",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags SystemCache
   * @name SystemCacheDeleteByPreKeyPost
   * @summary 前缀清理仅删除当前应用仍有来源读权的缓存，不能越过应用边界。
   * @request POST:/api/SystemCache/DeleteByPreKey
   */
  systemCacheDeleteByPreKeyPost = (
    query?: {
      prefixKey?: string;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<SystemCacheDeleteByPreKeyPostData, any>({
      path: `/api/SystemCache/DeleteByPreKey`,
      method: "POST",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags SystemCache
   * @name SystemCacheKeyListGet
   * @summary 获取缓存键名集合
   * @request GET:/api/SystemCache/KeyList
   */
  systemCacheKeyListGet = (params: RequestParams = {}) =>
    this.http.request<SystemCacheKeyListGetData, any>({
      path: `/api/SystemCache/KeyList`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags SystemCache
   * @name SystemCacheKeysByPrefixKeyGet
   * @summary 根据键名前缀获取键名集合
   * @request GET:/api/SystemCache/KeysByPrefixKey/{prefixKey}
   */
  systemCacheKeysByPrefixKeyGet = (
    prefixKey: string,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemCacheKeysByPrefixKeyGetData, any>({
      path: `/api/SystemCache/KeysByPrefixKey/${prefixKey}`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags SystemCache
   * @name SystemCacheValueGet
   * @summary 获取缓存值
   * @request GET:/api/SystemCache/Value/{key}
   */
  systemCacheValueGet = (key: string, params: RequestParams = {}) =>
    this.http.request<SystemCacheValueGetData, any>({
      path: `/api/SystemCache/Value/${key}`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "required",
    });
}

export const systemCacheDeletePost = (...args: Parameters<InstanceType<typeof SystemCache>['systemCacheDeletePost']>) => getAPI(SystemCache).systemCacheDeletePost(...args);
export const systemCacheDeleteByPreKeyPost = (...args: Parameters<InstanceType<typeof SystemCache>['systemCacheDeleteByPreKeyPost']>) => getAPI(SystemCache).systemCacheDeleteByPreKeyPost(...args);
export const systemCacheKeyListGet = (...args: Parameters<InstanceType<typeof SystemCache>['systemCacheKeyListGet']>) => getAPI(SystemCache).systemCacheKeyListGet(...args);
export const systemCacheKeysByPrefixKeyGet = (...args: Parameters<InstanceType<typeof SystemCache>['systemCacheKeysByPrefixKeyGet']>) => getAPI(SystemCache).systemCacheKeysByPrefixKeyGet(...args);
export const systemCacheValueGet = (...args: Parameters<InstanceType<typeof SystemCache>['systemCacheValueGet']>) => getAPI(SystemCache).systemCacheValueGet(...args);
