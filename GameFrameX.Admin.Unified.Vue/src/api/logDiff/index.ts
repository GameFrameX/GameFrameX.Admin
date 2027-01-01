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
  LogDiffClearPostData,
  LogDiffPagePostData,
} from "./types";
import {
  PageLogRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class LogDiff<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags LogDiff
   * @name LogDiffClearPost
   * @summary 清空当前入口内有来源读取权的日志；未知和其他范围记录保留。
   * @request POST:/api/LogDiff/Clear
   */
  logDiffClearPost = (params: RequestParams = {}) =>
    this.http.request<LogDiffClearPostData, any>({
      path: `/api/LogDiff/Clear`,
      method: "POST",
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags LogDiff
   * @name LogDiffPagePost
   * @summary 获取日志分页列表
   * @request POST:/api/LogDiff/Page
   */
  logDiffPagePost = (data: PageLogRequest, params: RequestParams = {}) =>
    this.http.request<LogDiffPagePostData, any>({
      path: `/api/LogDiff/Page`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
}

export const logDiffClearPost = (...args: Parameters<InstanceType<typeof LogDiff>['logDiffClearPost']>) => getAPI(LogDiff).logDiffClearPost(...args);
export const logDiffPagePost = (...args: Parameters<InstanceType<typeof LogDiff>['logDiffPagePost']>) => getAPI(LogDiff).logDiffPagePost(...args);
