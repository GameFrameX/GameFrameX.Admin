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
  LogOperationClearPostData,
  LogOperationExportPostData,
  LogOperationPagePostData,
} from "./types";
import {
  LogRequest,
  PageLogRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class LogOperation<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags LogOperation
   * @name LogOperationClearPost
   * @summary 清空当前入口内有来源读取权的日志；未知和其他范围记录保留。
   * @request POST:/api/LogOperation/Clear
   */
  logOperationClearPost = (params: RequestParams = {}) =>
    this.http.request<LogOperationClearPostData, any>({
      path: `/api/LogOperation/Clear`,
      method: "POST",
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags LogOperation
   * @name LogOperationExportPost
   * @summary 导出操作日志
   * @request POST:/api/LogOperation/Export
   */
  logOperationExportPost = (data: LogRequest, params: RequestParams = {}) =>
    this.http.request<LogOperationExportPostData, any>({
      path: `/api/LogOperation/Export`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags LogOperation
   * @name LogOperationPagePost
   * @summary 获取日志分页列表
   * @request POST:/api/LogOperation/Page
   */
  logOperationPagePost = (data: PageLogRequest, params: RequestParams = {}) =>
    this.http.request<LogOperationPagePostData, any>({
      path: `/api/LogOperation/Page`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
}

export const logOperationClearPost = (...args: Parameters<InstanceType<typeof LogOperation>['logOperationClearPost']>) => getAPI(LogOperation).logOperationClearPost(...args);
export const logOperationExportPost = (...args: Parameters<InstanceType<typeof LogOperation>['logOperationExportPost']>) => getAPI(LogOperation).logOperationExportPost(...args);
export const logOperationPagePost = (...args: Parameters<InstanceType<typeof LogOperation>['logOperationPagePost']>) => getAPI(LogOperation).logOperationPagePost(...args);
