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
  AddGameAppRemoteConfigKeyRequest,
  GameAppRemoteConfigKeyAddPostData,
  GameAppRemoteConfigKeyDeletePostData,
  GameAppRemoteConfigKeyDetailGetData,
  GameAppRemoteConfigKeyPagePostData,
  GameAppRemoteConfigKeyUpdatePostData,
  PageGameAppRemoteConfigKeyRequest,
  UpdateGameAppRemoteConfigKeyRequest,
} from "./types";
import {
  BaseDeleteRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameAppRemoteConfigKey<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameAppRemoteConfigKey
   * @name GameAppRemoteConfigKeyAddPost
   * @summary 新增
   * @request POST:/api/GameAppRemoteConfigKey/Add
   */
  gameAppRemoteConfigKeyAddPost = (
    data: AddGameAppRemoteConfigKeyRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppRemoteConfigKeyAddPostData, any>({
      path: `/api/GameAppRemoteConfigKey/Add`,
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
   * @tags GameAppRemoteConfigKey
   * @name GameAppRemoteConfigKeyDeletePost
   * @summary 删除
   * @request POST:/api/GameAppRemoteConfigKey/Delete
   */
  gameAppRemoteConfigKeyDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppRemoteConfigKeyDeletePostData, any>({
      path: `/api/GameAppRemoteConfigKey/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameAppRemoteConfigKey
   * @name GameAppRemoteConfigKeyDetailGet
   * @summary 详情
   * @request GET:/api/GameAppRemoteConfigKey/Detail
   */
  gameAppRemoteConfigKeyDetailGet = (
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
    this.http.request<GameAppRemoteConfigKeyDetailGetData, any>({
      path: `/api/GameAppRemoteConfigKey/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameAppRemoteConfigKey
   * @name GameAppRemoteConfigKeyPagePost
   * @summary 分页查询
   * @request POST:/api/GameAppRemoteConfigKey/Page
   */
  gameAppRemoteConfigKeyPagePost = (
    data: PageGameAppRemoteConfigKeyRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppRemoteConfigKeyPagePostData, any>({
      path: `/api/GameAppRemoteConfigKey/Page`,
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
   * @tags GameAppRemoteConfigKey
   * @name GameAppRemoteConfigKeyUpdatePost
   * @summary 更新
   * @request POST:/api/GameAppRemoteConfigKey/Update
   */
  gameAppRemoteConfigKeyUpdatePost = (
    data: UpdateGameAppRemoteConfigKeyRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppRemoteConfigKeyUpdatePostData, any>({
      path: `/api/GameAppRemoteConfigKey/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gameAppRemoteConfigKeyAddPost = (...args: Parameters<InstanceType<typeof GameAppRemoteConfigKey>['gameAppRemoteConfigKeyAddPost']>) => getAPI(GameAppRemoteConfigKey).gameAppRemoteConfigKeyAddPost(...args);
export const gameAppRemoteConfigKeyDeletePost = (...args: Parameters<InstanceType<typeof GameAppRemoteConfigKey>['gameAppRemoteConfigKeyDeletePost']>) => getAPI(GameAppRemoteConfigKey).gameAppRemoteConfigKeyDeletePost(...args);
export const gameAppRemoteConfigKeyDetailGet = (...args: Parameters<InstanceType<typeof GameAppRemoteConfigKey>['gameAppRemoteConfigKeyDetailGet']>) => getAPI(GameAppRemoteConfigKey).gameAppRemoteConfigKeyDetailGet(...args);
export const gameAppRemoteConfigKeyPagePost = (...args: Parameters<InstanceType<typeof GameAppRemoteConfigKey>['gameAppRemoteConfigKeyPagePost']>) => getAPI(GameAppRemoteConfigKey).gameAppRemoteConfigKeyPagePost(...args);
export const gameAppRemoteConfigKeyUpdatePost = (...args: Parameters<InstanceType<typeof GameAppRemoteConfigKey>['gameAppRemoteConfigKeyUpdatePost']>) => getAPI(GameAppRemoteConfigKey).gameAppRemoteConfigKeyUpdatePost(...args);
