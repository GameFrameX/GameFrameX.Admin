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
  GamePlayerAddPostData,
  GamePlayerCreateRequest,
  GamePlayerDeletePostData,
  GamePlayerDetailGetData,
  GamePlayerPagePostData,
  GamePlayerPageRequest,
  GamePlayerSelectPostData,
  GamePlayerSelectStringPostData,
  GamePlayerSyncPostData,
  GamePlayerUpdatePostData,
  GamePlayerUpdateRequest,
  GamePlayerUpdateToSandBoxPostData,
  GamePlayerUpdateToUnSandBoxPostData,
} from "./types";
import {
  BaseDeleteRequest,
  BaseSelectPageRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GamePlayer<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GamePlayer
   * @name GamePlayerAddPost
   * @summary 新增
   * @request POST:/api/GamePlayer/Add
   */
  gamePlayerAddPost = (
    data: GamePlayerCreateRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerAddPostData, any>({
      path: `/api/GamePlayer/Add`,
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
   * @tags GamePlayer
   * @name GamePlayerDeletePost
   * @summary 删除
   * @request POST:/api/GamePlayer/Delete
   */
  gamePlayerDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerDeletePostData, any>({
      path: `/api/GamePlayer/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GamePlayer
   * @name GamePlayerDetailGet
   * @summary 获取游戏角色
   * @request GET:/api/GamePlayer/Detail
   */
  gamePlayerDetailGet = (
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
    this.http.request<GamePlayerDetailGetData, any>({
      path: `/api/GamePlayer/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GamePlayer
   * @name GamePlayerPagePost
   * @summary 分页查询游戏角色（含 PlayerId 回填）
   * @request POST:/api/GamePlayer/Page
   */
  gamePlayerPagePost = (
    data: GamePlayerPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerPagePostData, any>({
      path: `/api/GamePlayer/Page`,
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
   * @tags GamePlayer
   * @name GamePlayerSelectPost
   * @summary 获取选择器列表
   * @request POST:/api/GamePlayer/Select
   */
  gamePlayerSelectPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerSelectPostData, any>({
      path: `/api/GamePlayer/Select`,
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
   * @tags GamePlayer
   * @name GamePlayerSelectStringPost
   * @summary 获取选择器列表（字符串 ID）
   * @request POST:/api/GamePlayer/SelectString
   */
  gamePlayerSelectStringPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerSelectStringPostData, any>({
      path: `/api/GamePlayer/SelectString`,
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
   * @tags GamePlayer
   * @name GamePlayerSyncPost
   * @summary 同步游戏角色
   * @request POST:/api/GamePlayer/Sync
   */
  gamePlayerSyncPost = (
    data: GamePlayerUpdateRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerSyncPostData, any>({
      path: `/api/GamePlayer/Sync`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GamePlayer
   * @name GamePlayerUpdatePost
   * @summary 更新游戏角色
   * @request POST:/api/GamePlayer/Update
   */
  gamePlayerUpdatePost = (
    data: GamePlayerUpdateRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerUpdatePostData, any>({
      path: `/api/GamePlayer/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GamePlayer
   * @name GamePlayerUpdateToSandBoxPost
   * @summary 更新游戏角色为沙盒用户
   * @request POST:/api/GamePlayer/UpdateToSandBox
   */
  gamePlayerUpdateToSandBoxPost = (
    data: GamePlayerUpdateRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerUpdateToSandBoxPostData, any>({
      path: `/api/GamePlayer/UpdateToSandBox`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GamePlayer
   * @name GamePlayerUpdateToUnSandBoxPost
   * @summary 更新游戏角色为非沙盒用户
   * @request POST:/api/GamePlayer/UpdateToUnSandBox
   */
  gamePlayerUpdateToUnSandBoxPost = (
    data: GamePlayerUpdateRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerUpdateToUnSandBoxPostData, any>({
      path: `/api/GamePlayer/UpdateToUnSandBox`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gamePlayerAddPost = (...args: Parameters<InstanceType<typeof GamePlayer>['gamePlayerAddPost']>) => getAPI(GamePlayer).gamePlayerAddPost(...args);
export const gamePlayerDeletePost = (...args: Parameters<InstanceType<typeof GamePlayer>['gamePlayerDeletePost']>) => getAPI(GamePlayer).gamePlayerDeletePost(...args);
export const gamePlayerDetailGet = (...args: Parameters<InstanceType<typeof GamePlayer>['gamePlayerDetailGet']>) => getAPI(GamePlayer).gamePlayerDetailGet(...args);
export const gamePlayerPagePost = (...args: Parameters<InstanceType<typeof GamePlayer>['gamePlayerPagePost']>) => getAPI(GamePlayer).gamePlayerPagePost(...args);
export const gamePlayerSelectPost = (...args: Parameters<InstanceType<typeof GamePlayer>['gamePlayerSelectPost']>) => getAPI(GamePlayer).gamePlayerSelectPost(...args);
export const gamePlayerSelectStringPost = (...args: Parameters<InstanceType<typeof GamePlayer>['gamePlayerSelectStringPost']>) => getAPI(GamePlayer).gamePlayerSelectStringPost(...args);
export const gamePlayerSyncPost = (...args: Parameters<InstanceType<typeof GamePlayer>['gamePlayerSyncPost']>) => getAPI(GamePlayer).gamePlayerSyncPost(...args);
export const gamePlayerUpdatePost = (...args: Parameters<InstanceType<typeof GamePlayer>['gamePlayerUpdatePost']>) => getAPI(GamePlayer).gamePlayerUpdatePost(...args);
export const gamePlayerUpdateToSandBoxPost = (...args: Parameters<InstanceType<typeof GamePlayer>['gamePlayerUpdateToSandBoxPost']>) => getAPI(GamePlayer).gamePlayerUpdateToSandBoxPost(...args);
export const gamePlayerUpdateToUnSandBoxPost = (...args: Parameters<InstanceType<typeof GamePlayer>['gamePlayerUpdateToUnSandBoxPost']>) => getAPI(GamePlayer).gamePlayerUpdateToUnSandBoxPost(...args);
