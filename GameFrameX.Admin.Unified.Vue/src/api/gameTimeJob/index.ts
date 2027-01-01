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
  AddGameTimeJobEntityRequest,
  GameTimeJobAddPostData,
  GameTimeJobDeletePostData,
  GameTimeJobDetailGetData,
  GameTimeJobPagePostData,
  GameTimeJobSelectPostData,
  GameTimeJobSelectStringPostData,
  GameTimeJobUpdatePostData,
  PageGameTimeJobEntityRequest,
  UpdateGameTimeJobEntityRequest,
} from "./types";
import {
  BaseDeleteRequest,
  BaseSelectPageRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameTimeJob<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameTimeJob
   * @name GameTimeJobAddPost
   * @summary 手动任务显式写入已授权应用与发起账号，关联邮件必须同应用。
   * @request POST:/api/GameTimeJob/Add
   */
  gameTimeJobAddPost = (
    data: AddGameTimeJobEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameTimeJobAddPostData, any>({
      path: `/api/GameTimeJob/Add`,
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
   * @tags GameTimeJob
   * @name GameTimeJobDeletePost
   * @summary 删除前核对持久化归属，跨应用不会影响调度行。
   * @request POST:/api/GameTimeJob/Delete
   */
  gameTimeJobDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameTimeJobDeletePostData, any>({
      path: `/api/GameTimeJob/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameTimeJob
   * @name GameTimeJobDetailGet
   * @summary 详情
   * @request GET:/api/GameTimeJob/Detail
   */
  gameTimeJobDetailGet = (
    query: {
      /**
       * @format int64
       * @min 1
       * @max 9223372036854776000
       */
      id: number;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<GameTimeJobDetailGetData, any>({
      path: `/api/GameTimeJob/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameTimeJob
   * @name GameTimeJobPagePost
   * @summary 分页查询
   * @request POST:/api/GameTimeJob/Page
   */
  gameTimeJobPagePost = (
    data: PageGameTimeJobEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameTimeJobPagePostData, any>({
      path: `/api/GameTimeJob/Page`,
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
   * @tags GameTimeJob
   * @name GameTimeJobSelectPost
   * @summary 获取选择器列表
   * @request POST:/api/GameTimeJob/Select
   */
  gameTimeJobSelectPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameTimeJobSelectPostData, any>({
      path: `/api/GameTimeJob/Select`,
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
   * @tags GameTimeJob
   * @name GameTimeJobSelectStringPost
   * @summary 获取选择器列表（字符串 ID）
   * @request POST:/api/GameTimeJob/SelectString
   */
  gameTimeJobSelectStringPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameTimeJobSelectStringPostData, any>({
      path: `/api/GameTimeJob/SelectString`,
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
   * @tags GameTimeJob
   * @name GameTimeJobUpdatePost
   * @summary 修改仅限已授权应用；指令行按乐观锁更新，递增版本以更新后的最新行为准随新指令一起提交。
   * @request POST:/api/GameTimeJob/Update
   */
  gameTimeJobUpdatePost = (
    data: UpdateGameTimeJobEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameTimeJobUpdatePostData, any>({
      path: `/api/GameTimeJob/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gameTimeJobAddPost = (...args: Parameters<InstanceType<typeof GameTimeJob>['gameTimeJobAddPost']>) => getAPI(GameTimeJob).gameTimeJobAddPost(...args);
export const gameTimeJobDeletePost = (...args: Parameters<InstanceType<typeof GameTimeJob>['gameTimeJobDeletePost']>) => getAPI(GameTimeJob).gameTimeJobDeletePost(...args);
export const gameTimeJobDetailGet = (...args: Parameters<InstanceType<typeof GameTimeJob>['gameTimeJobDetailGet']>) => getAPI(GameTimeJob).gameTimeJobDetailGet(...args);
export const gameTimeJobPagePost = (...args: Parameters<InstanceType<typeof GameTimeJob>['gameTimeJobPagePost']>) => getAPI(GameTimeJob).gameTimeJobPagePost(...args);
export const gameTimeJobSelectPost = (...args: Parameters<InstanceType<typeof GameTimeJob>['gameTimeJobSelectPost']>) => getAPI(GameTimeJob).gameTimeJobSelectPost(...args);
export const gameTimeJobSelectStringPost = (...args: Parameters<InstanceType<typeof GameTimeJob>['gameTimeJobSelectStringPost']>) => getAPI(GameTimeJob).gameTimeJobSelectStringPost(...args);
export const gameTimeJobUpdatePost = (...args: Parameters<InstanceType<typeof GameTimeJob>['gameTimeJobUpdatePost']>) => getAPI(GameTimeJob).gameTimeJobUpdatePost(...args);
