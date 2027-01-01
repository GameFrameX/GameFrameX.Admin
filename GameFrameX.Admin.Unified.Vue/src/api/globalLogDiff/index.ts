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
  GlobalLogDiffClearPostData,
  GlobalLogDiffPagePostData,
} from "./types";
import {
  PageLogRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GlobalLogDiff<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GlobalLogDiff
   * @name GlobalLogDiffClearPost
   * @summary 清空当前入口内有来源读取权的日志；未知和其他范围记录保留。
   * @request POST:/api/GlobalLogDiff/Clear
   */
  globalLogDiffClearPost = (params: RequestParams = {}) =>
    this.http.request<GlobalLogDiffClearPostData, any>({
      path: `/api/GlobalLogDiff/Clear`,
      method: "POST",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags GlobalLogDiff
   * @name GlobalLogDiffPagePost
   * @summary 获取日志分页列表
   * @request POST:/api/GlobalLogDiff/Page
   */
  globalLogDiffPagePost = (data: PageLogRequest, params: RequestParams = {}) =>
    this.http.request<GlobalLogDiffPagePostData, any>({
      path: `/api/GlobalLogDiff/Page`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
}

export const globalLogDiffClearPost = (...args: Parameters<InstanceType<typeof GlobalLogDiff>['globalLogDiffClearPost']>) => getAPI(GlobalLogDiff).globalLogDiffClearPost(...args);
export const globalLogDiffPagePost = (...args: Parameters<InstanceType<typeof GlobalLogDiff>['globalLogDiffPagePost']>) => getAPI(GlobalLogDiff).globalLogDiffPagePost(...args);
