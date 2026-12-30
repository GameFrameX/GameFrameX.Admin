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
  GlobalSystemJobJobTriggerListGetData,
  GlobalSystemJobPagePostData,
} from "./types";
import {
  PageJobRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GlobalSystemJob<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags globalSystemJob
   * @name GlobalSystemJobJobTriggerListGet
   * @summary 平台触发器必须有同范围父任务，孤儿及未知归属记录不可读。
   * @request GET:/api/globalSystemJob/jobTriggerList
   */
  globalSystemJobJobTriggerListGet = (
    query?: {
      /** 作业Id */
      jobId?: string;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalSystemJobJobTriggerListGetData, any>({
      path: `/api/globalSystemJob/jobTriggerList`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags globalSystemJob
   * @name GlobalSystemJobPagePost
   * @summary 平台任务的检索和总数均在明确归属内计算。
   * @request POST:/api/globalSystemJob/page
   */
  globalSystemJobPagePost = (
    data: PageJobRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GlobalSystemJobPagePostData, any>({
      path: `/api/globalSystemJob/page`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "none",
    });
}

export const globalSystemJobJobTriggerListGet = (...args: Parameters<InstanceType<typeof GlobalSystemJob>['globalSystemJobJobTriggerListGet']>) => getAPI(GlobalSystemJob).globalSystemJobJobTriggerListGet(...args);
export const globalSystemJobPagePost = (...args: Parameters<InstanceType<typeof GlobalSystemJob>['globalSystemJobPagePost']>) => getAPI(GlobalSystemJob).globalSystemJobPagePost(...args);
