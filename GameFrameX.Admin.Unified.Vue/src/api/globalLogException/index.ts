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
  GlobalLogExceptionClearPostData,
  GlobalLogExceptionExportPostData,
  GlobalLogExceptionPagePostData,
} from "./types";
import {
  LogRequest,
  PageLogRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GlobalLogException<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags globalLogException
   * @name GlobalLogExceptionClearPost
   * @summary 清空当前入口内有来源读取权的日志；未知和其他范围记录保留。
   * @request POST:/api/globalLogException/clear
   */
  globalLogExceptionClearPost = (params: RequestParams = {}) =>
    this.http.request<GlobalLogExceptionClearPostData, any>({
      path: `/api/globalLogException/clear`,
      method: "POST",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags globalLogException
   * @name GlobalLogExceptionExportPost
   * @summary 导出异常日志
   * @request POST:/api/globalLogException/export
   */
  globalLogExceptionExportPost = (
    data: LogRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalLogExceptionExportPostData, any>({
      path: `/api/globalLogException/export`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags globalLogException
   * @name GlobalLogExceptionPagePost
   * @summary 获取日志分页列表
   * @request POST:/api/globalLogException/page
   */
  globalLogExceptionPagePost = (
    data: PageLogRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalLogExceptionPagePostData, any>({
      path: `/api/globalLogException/page`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
}

export const globalLogExceptionClearPost = (...args: Parameters<InstanceType<typeof GlobalLogException>['globalLogExceptionClearPost']>) => getAPI(GlobalLogException).globalLogExceptionClearPost(...args);
export const globalLogExceptionExportPost = (...args: Parameters<InstanceType<typeof GlobalLogException>['globalLogExceptionExportPost']>) => getAPI(GlobalLogException).globalLogExceptionExportPost(...args);
export const globalLogExceptionPagePost = (...args: Parameters<InstanceType<typeof GlobalLogException>['globalLogExceptionPagePost']>) => getAPI(GlobalLogException).globalLogExceptionPagePost(...args);
