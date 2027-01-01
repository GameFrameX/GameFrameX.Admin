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
  AddJobDetailRequest,
  AddJobTriggerRequest,
  DeleteJobDetailRequest,
  DeleteJobTriggerRequest,
  JobDetailRequest,
  JobTriggerRequest,
  SystemJobAddJobDetailPostData,
  SystemJobAddJobTriggerPostData,
  SystemJobCancelSleepPostData,
  SystemJobDeleteJobDetailPostData,
  SystemJobDeleteJobTriggerPostData,
  SystemJobJobClusterListGetData,
  SystemJobJobTriggerListGetData,
  SystemJobPageJobDetailPostData,
  SystemJobPauseAllJobPostData,
  SystemJobPauseJobPostData,
  SystemJobPauseTriggerPostData,
  SystemJobPersistAllPostData,
  SystemJobRunJobPostData,
  SystemJobStartAllJobPostData,
  SystemJobStartJobPostData,
  SystemJobStartTriggerPostData,
  SystemJobUpdateJobDetailPostData,
  SystemJobUpdateJobTriggerPostData,
  UpdateJobDetailRequest,
  UpdateJobTriggerRequest,
} from "./types";
import {
  PageJobRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class SystemJob<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags SystemJob
   * @name SystemJobAddJobDetailPost
   * @summary 添加作业
   * @request POST:/api/SystemJob/AddJobDetail
   */
  systemJobAddJobDetailPost = (
    data: AddJobDetailRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemJobAddJobDetailPostData, any>({
      path: `/api/SystemJob/AddJobDetail`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "optional",
    });
  /**
   * No description
   *
   * @tags SystemJob
   * @name SystemJobAddJobTriggerPost
   * @summary 添加触发器
   * @request POST:/api/SystemJob/AddJobTrigger
   */
  systemJobAddJobTriggerPost = (
    data: AddJobTriggerRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemJobAddJobTriggerPostData, any>({
      path: `/api/SystemJob/AddJobTrigger`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "optional",
    });
  /**
   * No description
   *
   * @tags SystemJob
   * @name SystemJobCancelSleepPost
   * @summary 强制唤醒作业调度器
   * @request POST:/api/SystemJob/CancelSleep
   */
  systemJobCancelSleepPost = (params: RequestParams = {}) =>
    this.http.request<SystemJobCancelSleepPostData, any>({
      path: `/api/SystemJob/CancelSleep`,
      method: "POST",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemJob
   * @name SystemJobDeleteJobDetailPost
   * @summary 删除作业
   * @request POST:/api/SystemJob/DeleteJobDetail
   */
  systemJobDeleteJobDetailPost = (
    data: DeleteJobDetailRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemJobDeleteJobDetailPostData, any>({
      path: `/api/SystemJob/DeleteJobDetail`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "optional",
    });
  /**
   * No description
   *
   * @tags SystemJob
   * @name SystemJobDeleteJobTriggerPost
   * @summary 删除触发器
   * @request POST:/api/SystemJob/DeleteJobTrigger
   */
  systemJobDeleteJobTriggerPost = (
    data: DeleteJobTriggerRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemJobDeleteJobTriggerPostData, any>({
      path: `/api/SystemJob/DeleteJobTrigger`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "optional",
    });
  /**
   * No description
   *
   * @tags SystemJob
   * @name SystemJobJobClusterListGet
   * @summary 获取集群列表
   * @request GET:/api/SystemJob/JobClusterList
   */
  systemJobJobClusterListGet = (params: RequestParams = {}) =>
    this.http.request<SystemJobJobClusterListGetData, any>({
      path: `/api/SystemJob/JobClusterList`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemJob
   * @name SystemJobJobTriggerListGet
   * @summary 获取触发器列表
   * @request GET:/api/SystemJob/JobTriggerList
   */
  systemJobJobTriggerListGet = (
    query?: {
      /** 作业Id */
      jobId?: string;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<SystemJobJobTriggerListGetData, any>({
      path: `/api/SystemJob/JobTriggerList`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags SystemJob
   * @name SystemJobPageJobDetailPost
   * @summary 获取作业分页列表
   * @request POST:/api/SystemJob/PageJobDetail
   */
  systemJobPageJobDetailPost = (
    data: PageJobRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemJobPageJobDetailPostData, any>({
      path: `/api/SystemJob/PageJobDetail`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags SystemJob
   * @name SystemJobPauseAllJobPost
   * @summary 暂停所有作业
   * @request POST:/api/SystemJob/PauseAllJob
   */
  systemJobPauseAllJobPost = (params: RequestParams = {}) =>
    this.http.request<SystemJobPauseAllJobPostData, any>({
      path: `/api/SystemJob/PauseAllJob`,
      method: "POST",
      ...params,
      applicationHeader: "optional",
    });
  /**
   * No description
   *
   * @tags SystemJob
   * @name SystemJobPauseJobPost
   * @summary 暂停作业
   * @request POST:/api/SystemJob/PauseJob
   */
  systemJobPauseJobPost = (
    data: JobDetailRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemJobPauseJobPostData, any>({
      path: `/api/SystemJob/PauseJob`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "optional",
    });
  /**
   * No description
   *
   * @tags SystemJob
   * @name SystemJobPauseTriggerPost
   * @summary 暂停触发器
   * @request POST:/api/SystemJob/PauseTrigger
   */
  systemJobPauseTriggerPost = (
    data: JobTriggerRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemJobPauseTriggerPostData, any>({
      path: `/api/SystemJob/PauseTrigger`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "optional",
    });
  /**
   * No description
   *
   * @tags SystemJob
   * @name SystemJobPersistAllPost
   * @summary 强制触发所有作业持久化
   * @request POST:/api/SystemJob/PersistAll
   */
  systemJobPersistAllPost = (params: RequestParams = {}) =>
    this.http.request<SystemJobPersistAllPostData, any>({
      path: `/api/SystemJob/PersistAll`,
      method: "POST",
      ...params,
      applicationHeader: "none",
    });
  /**
   * No description
   *
   * @tags SystemJob
   * @name SystemJobRunJobPost
   * @summary 执行作业
   * @request POST:/api/SystemJob/RunJob
   */
  systemJobRunJobPost = (data: JobDetailRequest, params: RequestParams = {}) =>
    this.http.request<SystemJobRunJobPostData, any>({
      path: `/api/SystemJob/RunJob`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "optional",
    });
  /**
   * No description
   *
   * @tags SystemJob
   * @name SystemJobStartAllJobPost
   * @summary 启动所有作业
   * @request POST:/api/SystemJob/StartAllJob
   */
  systemJobStartAllJobPost = (params: RequestParams = {}) =>
    this.http.request<SystemJobStartAllJobPostData, any>({
      path: `/api/SystemJob/StartAllJob`,
      method: "POST",
      ...params,
      applicationHeader: "optional",
    });
  /**
   * No description
   *
   * @tags SystemJob
   * @name SystemJobStartJobPost
   * @summary 启动作业
   * @request POST:/api/SystemJob/StartJob
   */
  systemJobStartJobPost = (
    data: JobDetailRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemJobStartJobPostData, any>({
      path: `/api/SystemJob/StartJob`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "optional",
    });
  /**
   * No description
   *
   * @tags SystemJob
   * @name SystemJobStartTriggerPost
   * @summary 启动触发器
   * @request POST:/api/SystemJob/StartTrigger
   */
  systemJobStartTriggerPost = (
    data: JobTriggerRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemJobStartTriggerPostData, any>({
      path: `/api/SystemJob/StartTrigger`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "optional",
    });
  /**
   * No description
   *
   * @tags SystemJob
   * @name SystemJobUpdateJobDetailPost
   * @summary 更新作业
   * @request POST:/api/SystemJob/UpdateJobDetail
   */
  systemJobUpdateJobDetailPost = (
    data: UpdateJobDetailRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemJobUpdateJobDetailPostData, any>({
      path: `/api/SystemJob/UpdateJobDetail`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "optional",
    });
  /**
   * No description
   *
   * @tags SystemJob
   * @name SystemJobUpdateJobTriggerPost
   * @summary 更新触发器
   * @request POST:/api/SystemJob/UpdateJobTrigger
   */
  systemJobUpdateJobTriggerPost = (
    data: UpdateJobTriggerRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<SystemJobUpdateJobTriggerPostData, any>({
      path: `/api/SystemJob/UpdateJobTrigger`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "optional",
    });
}

export const systemJobAddJobDetailPost = (...args: Parameters<InstanceType<typeof SystemJob>['systemJobAddJobDetailPost']>) => getAPI(SystemJob).systemJobAddJobDetailPost(...args);
export const systemJobAddJobTriggerPost = (...args: Parameters<InstanceType<typeof SystemJob>['systemJobAddJobTriggerPost']>) => getAPI(SystemJob).systemJobAddJobTriggerPost(...args);
export const systemJobCancelSleepPost = (...args: Parameters<InstanceType<typeof SystemJob>['systemJobCancelSleepPost']>) => getAPI(SystemJob).systemJobCancelSleepPost(...args);
export const systemJobDeleteJobDetailPost = (...args: Parameters<InstanceType<typeof SystemJob>['systemJobDeleteJobDetailPost']>) => getAPI(SystemJob).systemJobDeleteJobDetailPost(...args);
export const systemJobDeleteJobTriggerPost = (...args: Parameters<InstanceType<typeof SystemJob>['systemJobDeleteJobTriggerPost']>) => getAPI(SystemJob).systemJobDeleteJobTriggerPost(...args);
export const systemJobJobClusterListGet = (...args: Parameters<InstanceType<typeof SystemJob>['systemJobJobClusterListGet']>) => getAPI(SystemJob).systemJobJobClusterListGet(...args);
export const systemJobJobTriggerListGet = (...args: Parameters<InstanceType<typeof SystemJob>['systemJobJobTriggerListGet']>) => getAPI(SystemJob).systemJobJobTriggerListGet(...args);
export const systemJobPageJobDetailPost = (...args: Parameters<InstanceType<typeof SystemJob>['systemJobPageJobDetailPost']>) => getAPI(SystemJob).systemJobPageJobDetailPost(...args);
export const systemJobPauseAllJobPost = (...args: Parameters<InstanceType<typeof SystemJob>['systemJobPauseAllJobPost']>) => getAPI(SystemJob).systemJobPauseAllJobPost(...args);
export const systemJobPauseJobPost = (...args: Parameters<InstanceType<typeof SystemJob>['systemJobPauseJobPost']>) => getAPI(SystemJob).systemJobPauseJobPost(...args);
export const systemJobPauseTriggerPost = (...args: Parameters<InstanceType<typeof SystemJob>['systemJobPauseTriggerPost']>) => getAPI(SystemJob).systemJobPauseTriggerPost(...args);
export const systemJobPersistAllPost = (...args: Parameters<InstanceType<typeof SystemJob>['systemJobPersistAllPost']>) => getAPI(SystemJob).systemJobPersistAllPost(...args);
export const systemJobRunJobPost = (...args: Parameters<InstanceType<typeof SystemJob>['systemJobRunJobPost']>) => getAPI(SystemJob).systemJobRunJobPost(...args);
export const systemJobStartAllJobPost = (...args: Parameters<InstanceType<typeof SystemJob>['systemJobStartAllJobPost']>) => getAPI(SystemJob).systemJobStartAllJobPost(...args);
export const systemJobStartJobPost = (...args: Parameters<InstanceType<typeof SystemJob>['systemJobStartJobPost']>) => getAPI(SystemJob).systemJobStartJobPost(...args);
export const systemJobStartTriggerPost = (...args: Parameters<InstanceType<typeof SystemJob>['systemJobStartTriggerPost']>) => getAPI(SystemJob).systemJobStartTriggerPost(...args);
export const systemJobUpdateJobDetailPost = (...args: Parameters<InstanceType<typeof SystemJob>['systemJobUpdateJobDetailPost']>) => getAPI(SystemJob).systemJobUpdateJobDetailPost(...args);
export const systemJobUpdateJobTriggerPost = (...args: Parameters<InstanceType<typeof SystemJob>['systemJobUpdateJobTriggerPost']>) => getAPI(SystemJob).systemJobUpdateJobTriggerPost(...args);
