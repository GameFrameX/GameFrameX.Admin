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
  DbColumnRequest,
  DbTableRequest,
  DeleteDbColumnRequest,
  DeleteDbTableRequest,
  SystemDatabaseAddColumnPostData,
  SystemDatabaseAddTablePostData,
  SystemDatabaseColumnListGetData,
  SystemDatabaseDbTypeListGetData,
  SystemDatabaseDeleteColumnPostData,
  SystemDatabaseDeleteTablePostData,
  SystemDatabaseListGetData,
  SystemDatabaseTableListGetData,
  SystemDatabaseUpdateColumnPostData,
  SystemDatabaseUpdateTablePostData,
  UpdateDbColumnRequest,
  UpdateDbTableRequest,
} from "./types";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class SystemDatabase<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags SystemDatabase
   * @name SystemDatabaseAddColumnPost
   * @summary 增加列
   * @request POST:/api/SystemDatabase/AddColumn
   */
  systemDatabaseAddColumnPost = (
    data: DbColumnRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemDatabaseAddColumnPostData, any>({
      path: `/api/SystemDatabase/AddColumn`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemDatabase
   * @name SystemDatabaseAddTablePost
   * @summary 增加表
   * @request POST:/api/SystemDatabase/AddTable
   */
  systemDatabaseAddTablePost = (
    data: DbTableRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemDatabaseAddTablePostData, any>({
      path: `/api/SystemDatabase/AddTable`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemDatabase
   * @name SystemDatabaseColumnListGet
   * @summary 获取字段列表
   * @request GET:/api/SystemDatabase/ColumnList
   */
  systemDatabaseColumnListGet = (
    query?: {
      /** 表名 */
      tableName?: string;
      /** ConfigId，未传时默认主库 */
      configId?: string;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<SystemDatabaseColumnListGetData, any>({
      path: `/api/SystemDatabase/ColumnList`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemDatabase
   * @name SystemDatabaseDbTypeListGet
   * @summary 获取数据库数据类型列表
   * @request GET:/api/SystemDatabase/DbTypeList/{configId}
   */
  systemDatabaseDbTypeListGet = (
    configId: string,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemDatabaseDbTypeListGetData, any>({
      path: `/api/SystemDatabase/DbTypeList/${configId}`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemDatabase
   * @name SystemDatabaseDeleteColumnPost
   * @summary 删除列
   * @request POST:/api/SystemDatabase/DeleteColumn
   */
  systemDatabaseDeleteColumnPost = (
    data: DeleteDbColumnRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemDatabaseDeleteColumnPostData, any>({
      path: `/api/SystemDatabase/DeleteColumn`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemDatabase
   * @name SystemDatabaseDeleteTablePost
   * @summary 删除表
   * @request POST:/api/SystemDatabase/DeleteTable
   */
  systemDatabaseDeleteTablePost = (
    data: DeleteDbTableRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemDatabaseDeleteTablePostData, any>({
      path: `/api/SystemDatabase/DeleteTable`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemDatabase
   * @name SystemDatabaseListGet
   * @summary 获取库列表
   * @request GET:/api/SystemDatabase/List
   */
  systemDatabaseListGet = (params: RequestParams = {}) =>
    this.http.request<SystemDatabaseListGetData, any>({
      path: `/api/SystemDatabase/List`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemDatabase
   * @name SystemDatabaseTableListGet
   * @summary 获取表列表
   * @request GET:/api/SystemDatabase/TableList/{configId}
   */
  systemDatabaseTableListGet = (configId: string, params: RequestParams = {}) =>
    this.http.request<SystemDatabaseTableListGetData, any>({
      path: `/api/SystemDatabase/TableList/${configId}`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemDatabase
   * @name SystemDatabaseUpdateColumnPost
   * @summary 编辑列
   * @request POST:/api/SystemDatabase/UpdateColumn
   */
  systemDatabaseUpdateColumnPost = (
    data: UpdateDbColumnRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemDatabaseUpdateColumnPostData, any>({
      path: `/api/SystemDatabase/UpdateColumn`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemDatabase
   * @name SystemDatabaseUpdateTablePost
   * @summary 编辑表
   * @request POST:/api/SystemDatabase/UpdateTable
   */
  systemDatabaseUpdateTablePost = (
    data: UpdateDbTableRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemDatabaseUpdateTablePostData, any>({
      path: `/api/SystemDatabase/UpdateTable`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
}

export const systemDatabaseAddColumnPost = (...args: Parameters<InstanceType<typeof SystemDatabase>['systemDatabaseAddColumnPost']>) => getAPI(SystemDatabase).systemDatabaseAddColumnPost(...args);
export const systemDatabaseAddTablePost = (...args: Parameters<InstanceType<typeof SystemDatabase>['systemDatabaseAddTablePost']>) => getAPI(SystemDatabase).systemDatabaseAddTablePost(...args);
export const systemDatabaseColumnListGet = (...args: Parameters<InstanceType<typeof SystemDatabase>['systemDatabaseColumnListGet']>) => getAPI(SystemDatabase).systemDatabaseColumnListGet(...args);
export const systemDatabaseDbTypeListGet = (...args: Parameters<InstanceType<typeof SystemDatabase>['systemDatabaseDbTypeListGet']>) => getAPI(SystemDatabase).systemDatabaseDbTypeListGet(...args);
export const systemDatabaseDeleteColumnPost = (...args: Parameters<InstanceType<typeof SystemDatabase>['systemDatabaseDeleteColumnPost']>) => getAPI(SystemDatabase).systemDatabaseDeleteColumnPost(...args);
export const systemDatabaseDeleteTablePost = (...args: Parameters<InstanceType<typeof SystemDatabase>['systemDatabaseDeleteTablePost']>) => getAPI(SystemDatabase).systemDatabaseDeleteTablePost(...args);
export const systemDatabaseListGet = (...args: Parameters<InstanceType<typeof SystemDatabase>['systemDatabaseListGet']>) => getAPI(SystemDatabase).systemDatabaseListGet(...args);
export const systemDatabaseTableListGet = (...args: Parameters<InstanceType<typeof SystemDatabase>['systemDatabaseTableListGet']>) => getAPI(SystemDatabase).systemDatabaseTableListGet(...args);
export const systemDatabaseUpdateColumnPost = (...args: Parameters<InstanceType<typeof SystemDatabase>['systemDatabaseUpdateColumnPost']>) => getAPI(SystemDatabase).systemDatabaseUpdateColumnPost(...args);
export const systemDatabaseUpdateTablePost = (...args: Parameters<InstanceType<typeof SystemDatabase>['systemDatabaseUpdateTablePost']>) => getAPI(SystemDatabase).systemDatabaseUpdateTablePost(...args);
