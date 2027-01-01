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
  SystemConstDataGetData,
  SystemConstListGetData,
} from "./types";
import { HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class SystemConst<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags SystemConst
   * @name SystemConstDataGet
   * @summary 根据类名获取常量数据
   * @request GET:/api/SystemConst/Data/{typeName}
   */
  systemConstDataGet = (typeName: string, params: RequestParams = {}) =>
    this.http.request<SystemConstDataGetData, any>({
      path: `/api/SystemConst/Data/${typeName}`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemConst
   * @name SystemConstListGet
   * @summary 获取所有常量列表
   * @request GET:/api/SystemConst/List
   */
  systemConstListGet = (params: RequestParams = {}) =>
    this.http.request<SystemConstListGetData, any>({
      path: `/api/SystemConst/List`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
}

export const systemConstDataGet = (...args: Parameters<InstanceType<typeof SystemConst>['systemConstDataGet']>) => getAPI(SystemConst).systemConstDataGet(...args);
export const systemConstListGet = (...args: Parameters<InstanceType<typeof SystemConst>['systemConstListGet']>) => getAPI(SystemConst).systemConstListGet(...args);
