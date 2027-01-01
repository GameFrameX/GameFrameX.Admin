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
  AddDictionaryTypeRequest,
  DeleteDictionaryTypeRequest,
  DictionaryTypeRequest,
  GlobalDictionaryTypeAddPostData,
  GlobalDictionaryTypeAllDictionaryListGetData,
  GlobalDictionaryTypeDataListGetData,
  GlobalDictionaryTypeDeletePostData,
  GlobalDictionaryTypeDetailGetData,
  GlobalDictionaryTypeListGetData,
  GlobalDictionaryTypePagePostData,
  GlobalDictionaryTypeSetStatusPostData,
  GlobalDictionaryTypeUpdatePostData,
  PageDictionaryTypeRequest,
  UpdateDictionaryTypeRequest,
} from "./types";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GlobalDictionaryType<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GlobalDictionaryType
   * @name GlobalDictionaryTypeAddPost
   * @summary 添加字典类型
   * @request POST:/api/GlobalDictionaryType/Add
   */
  globalDictionaryTypeAddPost = (
    data: AddDictionaryTypeRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalDictionaryTypeAddPostData, any>({
      path: `/api/GlobalDictionaryType/Add`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags GlobalDictionaryType
   * @name GlobalDictionaryTypeAllDictionaryListGet
   * @summary 获取所有字典集合
   * @request GET:/api/GlobalDictionaryType/AllDictionaryList
   */
  globalDictionaryTypeAllDictionaryListGet = (params: RequestParams = {}) =>
    this.http.request<GlobalDictionaryTypeAllDictionaryListGetData, any>({
      path: `/api/GlobalDictionaryType/AllDictionaryList`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags GlobalDictionaryType
   * @name GlobalDictionaryTypeDataListGet
   * @summary 获取字典类型-值列表
   * @request GET:/api/GlobalDictionaryType/DataList
   */
  globalDictionaryTypeDataListGet = (
    query: {
      /** 编码 */
      code: string;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalDictionaryTypeDataListGetData, any>({
      path: `/api/GlobalDictionaryType/DataList`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags GlobalDictionaryType
   * @name GlobalDictionaryTypeDeletePost
   * @summary 删除字典类型
   * @request POST:/api/GlobalDictionaryType/Delete
   */
  globalDictionaryTypeDeletePost = (
    data: DeleteDictionaryTypeRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalDictionaryTypeDeletePostData, any>({
      path: `/api/GlobalDictionaryType/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags GlobalDictionaryType
   * @name GlobalDictionaryTypeDetailGet
   * @summary 获取字典类型详情
   * @request GET:/api/GlobalDictionaryType/Detail
   */
  globalDictionaryTypeDetailGet = (
    query: {
      /** 是否启用 */
      isEnabled?: boolean;
      /**
       * @format int64
       * @min 1
       * @max 9223372036854776000
       */
      id: number;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalDictionaryTypeDetailGetData, any>({
      path: `/api/GlobalDictionaryType/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags GlobalDictionaryType
   * @name GlobalDictionaryTypeListGet
   * @summary 获取字典类型列表
   * @request GET:/api/GlobalDictionaryType/List
   */
  globalDictionaryTypeListGet = (params: RequestParams = {}) =>
    this.http.request<GlobalDictionaryTypeListGetData, any>({
      path: `/api/GlobalDictionaryType/List`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags GlobalDictionaryType
   * @name GlobalDictionaryTypePagePost
   * @summary 获取字典类型分页列表
   * @request POST:/api/GlobalDictionaryType/Page
   */
  globalDictionaryTypePagePost = (
    data: PageDictionaryTypeRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalDictionaryTypePagePostData, any>({
      path: `/api/GlobalDictionaryType/Page`,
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
   * @tags GlobalDictionaryType
   * @name GlobalDictionaryTypeSetStatusPost
   * @summary 修改字典类型状态
   * @request POST:/api/GlobalDictionaryType/SetStatus
   */
  globalDictionaryTypeSetStatusPost = (
    data: DictionaryTypeRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalDictionaryTypeSetStatusPostData, any>({
      path: `/api/GlobalDictionaryType/SetStatus`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags GlobalDictionaryType
   * @name GlobalDictionaryTypeUpdatePost
   * @summary 更新字典类型
   * @request POST:/api/GlobalDictionaryType/Update
   */
  globalDictionaryTypeUpdatePost = (
    data: UpdateDictionaryTypeRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalDictionaryTypeUpdatePostData, any>({
      path: `/api/GlobalDictionaryType/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
}

export const globalDictionaryTypeAddPost = (...args: Parameters<InstanceType<typeof GlobalDictionaryType>['globalDictionaryTypeAddPost']>) => getAPI(GlobalDictionaryType).globalDictionaryTypeAddPost(...args);
export const globalDictionaryTypeAllDictionaryListGet = (...args: Parameters<InstanceType<typeof GlobalDictionaryType>['globalDictionaryTypeAllDictionaryListGet']>) => getAPI(GlobalDictionaryType).globalDictionaryTypeAllDictionaryListGet(...args);
export const globalDictionaryTypeDataListGet = (...args: Parameters<InstanceType<typeof GlobalDictionaryType>['globalDictionaryTypeDataListGet']>) => getAPI(GlobalDictionaryType).globalDictionaryTypeDataListGet(...args);
export const globalDictionaryTypeDeletePost = (...args: Parameters<InstanceType<typeof GlobalDictionaryType>['globalDictionaryTypeDeletePost']>) => getAPI(GlobalDictionaryType).globalDictionaryTypeDeletePost(...args);
export const globalDictionaryTypeDetailGet = (...args: Parameters<InstanceType<typeof GlobalDictionaryType>['globalDictionaryTypeDetailGet']>) => getAPI(GlobalDictionaryType).globalDictionaryTypeDetailGet(...args);
export const globalDictionaryTypeListGet = (...args: Parameters<InstanceType<typeof GlobalDictionaryType>['globalDictionaryTypeListGet']>) => getAPI(GlobalDictionaryType).globalDictionaryTypeListGet(...args);
export const globalDictionaryTypePagePost = (...args: Parameters<InstanceType<typeof GlobalDictionaryType>['globalDictionaryTypePagePost']>) => getAPI(GlobalDictionaryType).globalDictionaryTypePagePost(...args);
export const globalDictionaryTypeSetStatusPost = (...args: Parameters<InstanceType<typeof GlobalDictionaryType>['globalDictionaryTypeSetStatusPost']>) => getAPI(GlobalDictionaryType).globalDictionaryTypeSetStatusPost(...args);
export const globalDictionaryTypeUpdatePost = (...args: Parameters<InstanceType<typeof GlobalDictionaryType>['globalDictionaryTypeUpdatePost']>) => getAPI(GlobalDictionaryType).globalDictionaryTypeUpdatePost(...args);
