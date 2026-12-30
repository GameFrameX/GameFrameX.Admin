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
  OnlineAuditSearchPagePostData,
  PageOnlineAuditSearchRequest,
} from "./types";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class OnlineAuditSearch<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags onlineAuditSearch
   * @name OnlineAuditSearchPagePost
   * @summary 本地按时间倒序、主键升序在数据库续读。远端声明跨页时间降序时，读过归并窗口的末秒即可停止；未声明时读取至耗尽。
   * @request POST:/api/onlineAuditSearch/page
   */
  onlineAuditSearchPagePost = (
    data: PageOnlineAuditSearchRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<OnlineAuditSearchPagePostData, any>({
      path: `/api/onlineAuditSearch/page`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
}

export const onlineAuditSearchPagePost = (...args: Parameters<InstanceType<typeof OnlineAuditSearch>['onlineAuditSearchPagePost']>) => getAPI(OnlineAuditSearch).onlineAuditSearchPagePost(...args);
