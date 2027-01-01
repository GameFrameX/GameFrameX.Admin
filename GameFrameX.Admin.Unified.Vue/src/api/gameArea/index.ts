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
  AddGameAreaEntityRequest,
  GameAreaAddPostData,
  GameAreaDeletePostData,
  GameAreaDetailGetData,
  GameAreaDisableDeletePostData,
  GameAreaOpenPostData,
  GameAreaPagePostData,
  GameAreaRestartPostData,
  GameAreaSelectPostData,
  GameAreaSelectStringPostData,
  GameAreaStopPostData,
  GameAreaUpdatePostData,
  PageGameAreaEntityRequest,
  UpdateGameAreaEntityRequest,
} from "./types";
import {
  BaseDeleteRequest,
  BaseIdRequest,
  BaseSelectPageRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameArea<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameArea
   * @name GameAreaAddPost
   * @summary 新增
   * @request POST:/api/GameArea/Add
   */
  gameAreaAddPost = (
    data: AddGameAreaEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAreaAddPostData, any>({
      path: `/api/GameArea/Add`,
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
   * @tags GameArea
   * @name GameAreaDeletePost
   * @summary 删除
   * @request POST:/api/GameArea/Delete
   */
  gameAreaDeletePost = (data: BaseDeleteRequest, params: RequestParams = {}) =>
    this.http.request<GameAreaDeletePostData, any>({
      path: `/api/GameArea/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameArea
   * @name GameAreaDetailGet
   * @summary 详情：绕过全局过滤器读取（禁用区服 IsEnabled=false 会被 ISafeEnabledFilter 隐藏，详情页必须可见）。
   * @request GET:/api/GameArea/Detail
   */
  gameAreaDetailGet = (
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
    this.http.request<GameAreaDetailGetData, any>({
      path: `/api/GameArea/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameArea
   * @name GameAreaDisableDeletePost
   * @summary 删除游戏区服
   * @request POST:/api/GameArea/DisableDelete
   */
  gameAreaDisableDeletePost = (
    data: BaseIdRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAreaDisableDeletePostData, any>({
      path: `/api/GameArea/DisableDelete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameArea
   * @name GameAreaOpenPost
   * @summary 游戏区服开服
   * @request POST:/api/GameArea/Open
   */
  gameAreaOpenPost = (data: BaseIdRequest, params: RequestParams = {}) =>
    this.http.request<GameAreaOpenPostData, any>({
      path: `/api/GameArea/Open`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameArea
   * @name GameAreaPagePost
   * @summary 分页查询
   * @request POST:/api/GameArea/Page
   */
  gameAreaPagePost = (
    data: PageGameAreaEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAreaPagePostData, any>({
      path: `/api/GameArea/Page`,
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
   * @tags GameArea
   * @name GameAreaRestartPost
   * @summary 重启游戏区服
   * @request POST:/api/GameArea/Restart
   */
  gameAreaRestartPost = (data: BaseIdRequest, params: RequestParams = {}) =>
    this.http.request<GameAreaRestartPostData, any>({
      path: `/api/GameArea/Restart`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameArea
   * @name GameAreaSelectPost
   * @summary 获取选择器列表
   * @request POST:/api/GameArea/Select
   */
  gameAreaSelectPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAreaSelectPostData, any>({
      path: `/api/GameArea/Select`,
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
   * @tags GameArea
   * @name GameAreaSelectStringPost
   * @summary 获取选择器列表（字符串 ID）
   * @request POST:/api/GameArea/SelectString
   */
  gameAreaSelectStringPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAreaSelectStringPostData, any>({
      path: `/api/GameArea/SelectString`,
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
   * @tags GameArea
   * @name GameAreaStopPost
   * @summary 停止游戏区服
   * @request POST:/api/GameArea/Stop
   */
  gameAreaStopPost = (data: BaseIdRequest, params: RequestParams = {}) =>
    this.http.request<GameAreaStopPostData, any>({
      path: `/api/GameArea/Stop`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameArea
   * @name GameAreaUpdatePost
   * @summary 更新
   * @request POST:/api/GameArea/Update
   */
  gameAreaUpdatePost = (
    data: UpdateGameAreaEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAreaUpdatePostData, any>({
      path: `/api/GameArea/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gameAreaAddPost = (...args: Parameters<InstanceType<typeof GameArea>['gameAreaAddPost']>) => getAPI(GameArea).gameAreaAddPost(...args);
export const gameAreaDeletePost = (...args: Parameters<InstanceType<typeof GameArea>['gameAreaDeletePost']>) => getAPI(GameArea).gameAreaDeletePost(...args);
export const gameAreaDetailGet = (...args: Parameters<InstanceType<typeof GameArea>['gameAreaDetailGet']>) => getAPI(GameArea).gameAreaDetailGet(...args);
export const gameAreaDisableDeletePost = (...args: Parameters<InstanceType<typeof GameArea>['gameAreaDisableDeletePost']>) => getAPI(GameArea).gameAreaDisableDeletePost(...args);
export const gameAreaOpenPost = (...args: Parameters<InstanceType<typeof GameArea>['gameAreaOpenPost']>) => getAPI(GameArea).gameAreaOpenPost(...args);
export const gameAreaPagePost = (...args: Parameters<InstanceType<typeof GameArea>['gameAreaPagePost']>) => getAPI(GameArea).gameAreaPagePost(...args);
export const gameAreaRestartPost = (...args: Parameters<InstanceType<typeof GameArea>['gameAreaRestartPost']>) => getAPI(GameArea).gameAreaRestartPost(...args);
export const gameAreaSelectPost = (...args: Parameters<InstanceType<typeof GameArea>['gameAreaSelectPost']>) => getAPI(GameArea).gameAreaSelectPost(...args);
export const gameAreaSelectStringPost = (...args: Parameters<InstanceType<typeof GameArea>['gameAreaSelectStringPost']>) => getAPI(GameArea).gameAreaSelectStringPost(...args);
export const gameAreaStopPost = (...args: Parameters<InstanceType<typeof GameArea>['gameAreaStopPost']>) => getAPI(GameArea).gameAreaStopPost(...args);
export const gameAreaUpdatePost = (...args: Parameters<InstanceType<typeof GameArea>['gameAreaUpdatePost']>) => getAPI(GameArea).gameAreaUpdatePost(...args);
