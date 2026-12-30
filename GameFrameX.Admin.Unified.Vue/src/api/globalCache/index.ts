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
  GlobalCacheDeleteByPreKeyPostData,
  GlobalCacheDeletePostData,
  GlobalCacheKeyListGetData,
  GlobalCacheKeysByPrefixKeyGetData,
  GlobalCacheValueGetData,
} from "./types";
import { HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GlobalCache<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags globalCache
   * @name GlobalCacheDeletePost
   * @summary 删除仅限平台命名空间，不允许空前缀扩大范围。
   * @request POST:/api/globalCache/delete
   */
  globalCacheDeletePost = (
    query?: {
      key?: string;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalCacheDeletePostData, any>({
      path: `/api/globalCache/delete`,
      method: "POST",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags globalCache
   * @name GlobalCacheDeleteByPreKeyPost
   * @summary 按前缀清理时先限定平台范围。
   * @request POST:/api/globalCache/deleteByPreKey
   */
  globalCacheDeleteByPreKeyPost = (
    query?: {
      prefixKey?: string;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalCacheDeleteByPreKeyPostData, any>({
      path: `/api/globalCache/deleteByPreKey`,
      method: "POST",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags globalCache
   * @name GlobalCacheKeyListGet
   * @summary 键名检索不包括应用、会话或未分类缓存。
   * @request GET:/api/globalCache/keyList
   */
  globalCacheKeyListGet = (params: RequestParams = {}) =>
    this.http.request<GlobalCacheKeyListGetData, any>({
      path: `/api/globalCache/keyList`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags globalCache
   * @name GlobalCacheKeysByPrefixKeyGet
   * @summary 指定前缀必须保留完整平台命名空间。
   * @request GET:/api/globalCache/keysByPrefixKey/{prefixKey}
   */
  globalCacheKeysByPrefixKeyGet = (
    prefixKey: string,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalCacheKeysByPrefixKeyGetData, any>({
      path: `/api/globalCache/keysByPrefixKey/${prefixKey}`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags globalCache
   * @name GlobalCacheValueGet
   * @summary 平台权限不能下载应用缓存的值。
   * @request GET:/api/globalCache/value/{key}
   */
  globalCacheValueGet = (key: string, params: RequestParams = {}) =>
    this.http.request<GlobalCacheValueGetData, any>({
      path: `/api/globalCache/value/${key}`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
}

export const globalCacheDeletePost = (...args: Parameters<InstanceType<typeof GlobalCache>['globalCacheDeletePost']>) => getAPI(GlobalCache).globalCacheDeletePost(...args);
export const globalCacheDeleteByPreKeyPost = (...args: Parameters<InstanceType<typeof GlobalCache>['globalCacheDeleteByPreKeyPost']>) => getAPI(GlobalCache).globalCacheDeleteByPreKeyPost(...args);
export const globalCacheKeyListGet = (...args: Parameters<InstanceType<typeof GlobalCache>['globalCacheKeyListGet']>) => getAPI(GlobalCache).globalCacheKeyListGet(...args);
export const globalCacheKeysByPrefixKeyGet = (...args: Parameters<InstanceType<typeof GlobalCache>['globalCacheKeysByPrefixKeyGet']>) => getAPI(GlobalCache).globalCacheKeysByPrefixKeyGet(...args);
export const globalCacheValueGet = (...args: Parameters<InstanceType<typeof GlobalCache>['globalCacheValueGet']>) => getAPI(GlobalCache).globalCacheValueGet(...args);
