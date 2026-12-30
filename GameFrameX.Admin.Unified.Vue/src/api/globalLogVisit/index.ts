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
  GlobalLogVisitClearPostData,
  GlobalLogVisitPagePostData,
} from "./types";
import {
  PageLogRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GlobalLogVisit<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags globalLogVisit
   * @name GlobalLogVisitClearPost
   * @summary 清空当前入口内有来源读取权的日志；未知和其他范围记录保留。
   * @request POST:/api/globalLogVisit/clear
   */
  globalLogVisitClearPost = (params: RequestParams = {}) =>
    this.http.request<GlobalLogVisitClearPostData, any>({
      path: `/api/globalLogVisit/clear`,
      method: "POST",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags globalLogVisit
   * @name GlobalLogVisitPagePost
   * @summary 获取日志分页列表
   * @request POST:/api/globalLogVisit/page
   */
  globalLogVisitPagePost = (data: PageLogRequest, params: RequestParams = {}) =>
    this.http.request<GlobalLogVisitPagePostData, any>({
      path: `/api/globalLogVisit/page`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
}

export const globalLogVisitClearPost = (...args: Parameters<InstanceType<typeof GlobalLogVisit>['globalLogVisitClearPost']>) => getAPI(GlobalLogVisit).globalLogVisitClearPost(...args);
export const globalLogVisitPagePost = (...args: Parameters<InstanceType<typeof GlobalLogVisit>['globalLogVisitPagePost']>) => getAPI(GlobalLogVisit).globalLogVisitPagePost(...args);
