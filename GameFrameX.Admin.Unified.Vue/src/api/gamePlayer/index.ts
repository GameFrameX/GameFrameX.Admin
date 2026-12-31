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
   * @tags gamePlayer
   * @name GamePlayerAddPost
   * @summary 新增
   * @request POST:/api/gamePlayer/add
   */
  gamePlayerAddPost = (
    data: GamePlayerCreateRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerAddPostData, any>({
      path: `/api/gamePlayer/add`,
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
   * @tags gamePlayer
   * @name GamePlayerDeletePost
   * @summary 删除
   * @request POST:/api/gamePlayer/delete
   */
  gamePlayerDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerDeletePostData, any>({
      path: `/api/gamePlayer/delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags gamePlayer
   * @name GamePlayerDetailGet
   * @summary 获取游戏角色
   * @request GET:/api/gamePlayer/detail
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
      path: `/api/gamePlayer/detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags gamePlayer
   * @name GamePlayerPagePost
   * @summary 分页查询游戏角色（含 PlayerId 回填）
   * @request POST:/api/gamePlayer/page
   */
  gamePlayerPagePost = (
    data: GamePlayerPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerPagePostData, any>({
      path: `/api/gamePlayer/page`,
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
   * @tags gamePlayer
   * @name GamePlayerSelectPost
   * @summary 获取选择器列表
   * @request POST:/api/gamePlayer/select
   */
  gamePlayerSelectPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerSelectPostData, any>({
      path: `/api/gamePlayer/select`,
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
   * @tags gamePlayer
   * @name GamePlayerSelectStringPost
   * @summary 获取选择器列表（字符串 ID）
   * @request POST:/api/gamePlayer/selectString
   */
  gamePlayerSelectStringPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerSelectStringPostData, any>({
      path: `/api/gamePlayer/selectString`,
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
   * @tags gamePlayer
   * @name GamePlayerSyncPost
   * @summary 同步游戏角色
   * @request POST:/api/gamePlayer/sync
   */
  gamePlayerSyncPost = (
    data: GamePlayerUpdateRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerSyncPostData, any>({
      path: `/api/gamePlayer/sync`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags gamePlayer
   * @name GamePlayerUpdatePost
   * @summary 更新游戏角色
   * @request POST:/api/gamePlayer/update
   */
  gamePlayerUpdatePost = (
    data: GamePlayerUpdateRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerUpdatePostData, any>({
      path: `/api/gamePlayer/update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags gamePlayer
   * @name GamePlayerUpdateToSandBoxPost
   * @summary 更新游戏角色为沙盒用户
   * @request POST:/api/gamePlayer/updateToSandBox
   */
  gamePlayerUpdateToSandBoxPost = (
    data: GamePlayerUpdateRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerUpdateToSandBoxPostData, any>({
      path: `/api/gamePlayer/updateToSandBox`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags gamePlayer
   * @name GamePlayerUpdateToUnSandBoxPost
   * @summary 更新游戏角色为非沙盒用户
   * @request POST:/api/gamePlayer/updateToUnSandBox
   */
  gamePlayerUpdateToUnSandBoxPost = (
    data: GamePlayerUpdateRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePlayerUpdateToUnSandBoxPostData, any>({
      path: `/api/gamePlayer/updateToUnSandBox`,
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
