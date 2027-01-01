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
  AddGameAppServerConfigRequest,
  GameAppServerConfigAddPostData,
  GameAppServerConfigDeletePostData,
  GameAppServerConfigDetailGetData,
  GameAppServerConfigPagePostData,
  GameAppServerConfigUpdatePostData,
  PageGameAppServerConfigRequest,
  UpdateGameAppServerConfigRequest,
} from "./types";
import {
  BaseDeleteRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameAppServerConfig<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameAppServerConfig
   * @name GameAppServerConfigAddPost
   * @summary 新增
   * @request POST:/api/GameAppServerConfig/Add
   */
  gameAppServerConfigAddPost = (
    data: AddGameAppServerConfigRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppServerConfigAddPostData, any>({
      path: `/api/GameAppServerConfig/Add`,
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
   * @tags GameAppServerConfig
   * @name GameAppServerConfigDeletePost
   * @summary 删除
   * @request POST:/api/GameAppServerConfig/Delete
   */
  gameAppServerConfigDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppServerConfigDeletePostData, any>({
      path: `/api/GameAppServerConfig/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameAppServerConfig
   * @name GameAppServerConfigDetailGet
   * @summary 详情
   * @request GET:/api/GameAppServerConfig/Detail
   */
  gameAppServerConfigDetailGet = (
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
    this.http.request<GameAppServerConfigDetailGetData, any>({
      path: `/api/GameAppServerConfig/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameAppServerConfig
   * @name GameAppServerConfigPagePost
   * @summary 分页查询
   * @request POST:/api/GameAppServerConfig/Page
   */
  gameAppServerConfigPagePost = (
    data: PageGameAppServerConfigRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppServerConfigPagePostData, any>({
      path: `/api/GameAppServerConfig/Page`,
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
   * @tags GameAppServerConfig
   * @name GameAppServerConfigUpdatePost
   * @summary 更新
   * @request POST:/api/GameAppServerConfig/Update
   */
  gameAppServerConfigUpdatePost = (
    data: UpdateGameAppServerConfigRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppServerConfigUpdatePostData, any>({
      path: `/api/GameAppServerConfig/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gameAppServerConfigAddPost = (...args: Parameters<InstanceType<typeof GameAppServerConfig>['gameAppServerConfigAddPost']>) => getAPI(GameAppServerConfig).gameAppServerConfigAddPost(...args);
export const gameAppServerConfigDeletePost = (...args: Parameters<InstanceType<typeof GameAppServerConfig>['gameAppServerConfigDeletePost']>) => getAPI(GameAppServerConfig).gameAppServerConfigDeletePost(...args);
export const gameAppServerConfigDetailGet = (...args: Parameters<InstanceType<typeof GameAppServerConfig>['gameAppServerConfigDetailGet']>) => getAPI(GameAppServerConfig).gameAppServerConfigDetailGet(...args);
export const gameAppServerConfigPagePost = (...args: Parameters<InstanceType<typeof GameAppServerConfig>['gameAppServerConfigPagePost']>) => getAPI(GameAppServerConfig).gameAppServerConfigPagePost(...args);
export const gameAppServerConfigUpdatePost = (...args: Parameters<InstanceType<typeof GameAppServerConfig>['gameAppServerConfigUpdatePost']>) => getAPI(GameAppServerConfig).gameAppServerConfigUpdatePost(...args);
