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
  AddDictionaryDataRequest,
  DeleteDictionaryDataRequest,
  DictionaryDataRequest,
  GlobalDictionaryDataAddPostData,
  GlobalDictionaryDataDataListGetData,
  GlobalDictionaryDataDeletePostData,
  GlobalDictionaryDataDetailGetData,
  GlobalDictionaryDataListByCodeGetData,
  GlobalDictionaryDataListGetData,
  GlobalDictionaryDataPagePostData,
  GlobalDictionaryDataSetStatusPostData,
  GlobalDictionaryDataUpdatePostData,
  PageDictionaryDataRequest,
  UpdateDictionaryDataRequest,
} from "./types";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GlobalDictionaryData<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GlobalDictionaryData
   * @name GlobalDictionaryDataAddPost
   * @summary 增加字典值
   * @request POST:/api/GlobalDictionaryData/Add
   */
  globalDictionaryDataAddPost = (
    data: AddDictionaryDataRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalDictionaryDataAddPostData, any>({
      path: `/api/GlobalDictionaryData/Add`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags GlobalDictionaryData
   * @name GlobalDictionaryDataDataListGet
   * @summary 根据查询条件获取字典值集合
   * @request GET:/api/GlobalDictionaryData/DataList
   */
  globalDictionaryDataDataListGet = (
    query: {
      /** 编码 */
      code: string;
      isEnabled?: boolean;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalDictionaryDataDataListGetData, any>({
      path: `/api/GlobalDictionaryData/DataList`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags GlobalDictionaryData
   * @name GlobalDictionaryDataListByCodeGet
   * @summary 根据字典类型编码获取字典值集合
   * @request GET:/api/GlobalDictionaryData/DataList/{code}
   */
  globalDictionaryDataListByCodeGet = (
    code: string,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalDictionaryDataListByCodeGetData, any>({
      path: `/api/GlobalDictionaryData/DataList/${code}`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags GlobalDictionaryData
   * @name GlobalDictionaryDataDeletePost
   * @summary 删除字典值
   * @request POST:/api/GlobalDictionaryData/Delete
   */
  globalDictionaryDataDeletePost = (
    data: DeleteDictionaryDataRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalDictionaryDataDeletePostData, any>({
      path: `/api/GlobalDictionaryData/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags GlobalDictionaryData
   * @name GlobalDictionaryDataDetailGet
   * @summary 获取字典值详情
   * @request GET:/api/GlobalDictionaryData/Detail
   */
  globalDictionaryDataDetailGet = (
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
    this.http.request<GlobalDictionaryDataDetailGetData, any>({
      path: `/api/GlobalDictionaryData/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags GlobalDictionaryData
   * @name GlobalDictionaryDataListGet
   * @summary 获取字典值列表
   * @request GET:/api/GlobalDictionaryData/List
   */
  globalDictionaryDataListGet = (
    query: {
      /**
       * 字典类型Id
       * @format int64
       * @min 1
       * @max 9223372036854776000
       */
      dictionaryTypeId: number;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalDictionaryDataListGetData, any>({
      path: `/api/GlobalDictionaryData/List`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags GlobalDictionaryData
   * @name GlobalDictionaryDataPagePost
   * @summary 获取字典值分页列表
   * @request POST:/api/GlobalDictionaryData/Page
   */
  globalDictionaryDataPagePost = (
    data: PageDictionaryDataRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalDictionaryDataPagePostData, any>({
      path: `/api/GlobalDictionaryData/Page`,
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
   * @tags GlobalDictionaryData
   * @name GlobalDictionaryDataSetStatusPost
   * @summary 修改字典值状态
   * @request POST:/api/GlobalDictionaryData/SetStatus
   */
  globalDictionaryDataSetStatusPost = (
    data: DictionaryDataRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalDictionaryDataSetStatusPostData, any>({
      path: `/api/GlobalDictionaryData/SetStatus`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags GlobalDictionaryData
   * @name GlobalDictionaryDataUpdatePost
   * @summary 更新字典值
   * @request POST:/api/GlobalDictionaryData/Update
   */
  globalDictionaryDataUpdatePost = (
    data: UpdateDictionaryDataRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalDictionaryDataUpdatePostData, any>({
      path: `/api/GlobalDictionaryData/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
}

export const globalDictionaryDataAddPost = (...args: Parameters<InstanceType<typeof GlobalDictionaryData>['globalDictionaryDataAddPost']>) => getAPI(GlobalDictionaryData).globalDictionaryDataAddPost(...args);
export const globalDictionaryDataDataListGet = (...args: Parameters<InstanceType<typeof GlobalDictionaryData>['globalDictionaryDataDataListGet']>) => getAPI(GlobalDictionaryData).globalDictionaryDataDataListGet(...args);
export const globalDictionaryDataListByCodeGet = (...args: Parameters<InstanceType<typeof GlobalDictionaryData>['globalDictionaryDataListByCodeGet']>) => getAPI(GlobalDictionaryData).globalDictionaryDataListByCodeGet(...args);
export const globalDictionaryDataDeletePost = (...args: Parameters<InstanceType<typeof GlobalDictionaryData>['globalDictionaryDataDeletePost']>) => getAPI(GlobalDictionaryData).globalDictionaryDataDeletePost(...args);
export const globalDictionaryDataDetailGet = (...args: Parameters<InstanceType<typeof GlobalDictionaryData>['globalDictionaryDataDetailGet']>) => getAPI(GlobalDictionaryData).globalDictionaryDataDetailGet(...args);
export const globalDictionaryDataListGet = (...args: Parameters<InstanceType<typeof GlobalDictionaryData>['globalDictionaryDataListGet']>) => getAPI(GlobalDictionaryData).globalDictionaryDataListGet(...args);
export const globalDictionaryDataPagePost = (...args: Parameters<InstanceType<typeof GlobalDictionaryData>['globalDictionaryDataPagePost']>) => getAPI(GlobalDictionaryData).globalDictionaryDataPagePost(...args);
export const globalDictionaryDataSetStatusPost = (...args: Parameters<InstanceType<typeof GlobalDictionaryData>['globalDictionaryDataSetStatusPost']>) => getAPI(GlobalDictionaryData).globalDictionaryDataSetStatusPost(...args);
export const globalDictionaryDataUpdatePost = (...args: Parameters<InstanceType<typeof GlobalDictionaryData>['globalDictionaryDataUpdatePost']>) => getAPI(GlobalDictionaryData).globalDictionaryDataUpdatePost(...args);
