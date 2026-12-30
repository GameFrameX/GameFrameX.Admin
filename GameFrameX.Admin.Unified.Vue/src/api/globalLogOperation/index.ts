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
  GlobalLogOperationClearPostData,
  GlobalLogOperationExportPostData,
  GlobalLogOperationPagePostData,
} from "./types";
import {
  LogRequest,
  PageLogRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GlobalLogOperation<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags globalLogOperation
   * @name GlobalLogOperationClearPost
   * @summary 清空当前入口内有来源读取权的日志；未知和其他范围记录保留。
   * @request POST:/api/globalLogOperation/clear
   */
  globalLogOperationClearPost = (params: RequestParams = {}) =>
    this.http.request<GlobalLogOperationClearPostData, any>({
      path: `/api/globalLogOperation/clear`,
      method: "POST",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags globalLogOperation
   * @name GlobalLogOperationExportPost
   * @summary 导出操作日志
   * @request POST:/api/globalLogOperation/export
   */
  globalLogOperationExportPost = (
    data: LogRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalLogOperationExportPostData, any>({
      path: `/api/globalLogOperation/export`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags globalLogOperation
   * @name GlobalLogOperationPagePost
   * @summary 获取日志分页列表
   * @request POST:/api/globalLogOperation/page
   */
  globalLogOperationPagePost = (
    data: PageLogRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalLogOperationPagePostData, any>({
      path: `/api/globalLogOperation/page`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
}

export const globalLogOperationClearPost = (...args: Parameters<InstanceType<typeof GlobalLogOperation>['globalLogOperationClearPost']>) => getAPI(GlobalLogOperation).globalLogOperationClearPost(...args);
export const globalLogOperationExportPost = (...args: Parameters<InstanceType<typeof GlobalLogOperation>['globalLogOperationExportPost']>) => getAPI(GlobalLogOperation).globalLogOperationExportPost(...args);
export const globalLogOperationPagePost = (...args: Parameters<InstanceType<typeof GlobalLogOperation>['globalLogOperationPagePost']>) => getAPI(GlobalLogOperation).globalLogOperationPagePost(...args);
