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
  LogVisitClearPostData,
  LogVisitPagePostData,
} from "./types";
import {
  PageLogRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class LogVisit<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags LogVisit
   * @name LogVisitClearPost
   * @summary 清空当前入口内有来源读取权的日志；未知和其他范围记录保留。
   * @request POST:/api/LogVisit/Clear
   */
  logVisitClearPost = (params: RequestParams = {}) =>
    this.http.request<LogVisitClearPostData, any>({
      path: `/api/LogVisit/Clear`,
      method: "POST",
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags LogVisit
   * @name LogVisitPagePost
   * @summary 获取日志分页列表
   * @request POST:/api/LogVisit/Page
   */
  logVisitPagePost = (data: PageLogRequest, params: RequestParams = {}) =>
    this.http.request<LogVisitPagePostData, any>({
      path: `/api/LogVisit/Page`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
}

export const logVisitClearPost = (...args: Parameters<InstanceType<typeof LogVisit>['logVisitClearPost']>) => getAPI(LogVisit).logVisitClearPost(...args);
export const logVisitPagePost = (...args: Parameters<InstanceType<typeof LogVisit>['logVisitPagePost']>) => getAPI(LogVisit).logVisitPagePost(...args);
