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
  AddGameRedeemCodeChannelEntityRequest,
  GameRedeemCodeChannelAddPostData,
  GameRedeemCodeChannelDeletePostData,
  GameRedeemCodeChannelDetailGetData,
  GameRedeemCodeChannelPagePostData,
  GameRedeemCodeChannelSelectPostData,
  GameRedeemCodeChannelSelectStringPostData,
  GameRedeemCodeChannelUpdatePostData,
  PageGameRedeemCodeChannelEntityRequest,
  UpdateGameRedeemCodeChannelEntityRequest,
} from "./types";
import {
  BaseDeleteRequest,
  BaseSelectPageRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameRedeemCodeChannel<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameRedeemCodeChannel
   * @name GameRedeemCodeChannelAddPost
   * @summary 新增
   * @request POST:/api/GameRedeemCodeChannel/Add
   */
  gameRedeemCodeChannelAddPost = (
    data: AddGameRedeemCodeChannelEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameRedeemCodeChannelAddPostData, any>({
      path: `/api/GameRedeemCodeChannel/Add`,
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
   * @tags GameRedeemCodeChannel
   * @name GameRedeemCodeChannelDeletePost
   * @summary 删除
   * @request POST:/api/GameRedeemCodeChannel/Delete
   */
  gameRedeemCodeChannelDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameRedeemCodeChannelDeletePostData, any>({
      path: `/api/GameRedeemCodeChannel/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameRedeemCodeChannel
   * @name GameRedeemCodeChannelDetailGet
   * @summary 详情
   * @request GET:/api/GameRedeemCodeChannel/Detail
   */
  gameRedeemCodeChannelDetailGet = (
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
    this.http.request<GameRedeemCodeChannelDetailGetData, any>({
      path: `/api/GameRedeemCodeChannel/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameRedeemCodeChannel
   * @name GameRedeemCodeChannelPagePost
   * @summary 分页查询
   * @request POST:/api/GameRedeemCodeChannel/Page
   */
  gameRedeemCodeChannelPagePost = (
    data: PageGameRedeemCodeChannelEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameRedeemCodeChannelPagePostData, any>({
      path: `/api/GameRedeemCodeChannel/Page`,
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
   * @tags GameRedeemCodeChannel
   * @name GameRedeemCodeChannelSelectPost
   * @summary 获取选择器列表
   * @request POST:/api/GameRedeemCodeChannel/Select
   */
  gameRedeemCodeChannelSelectPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameRedeemCodeChannelSelectPostData, any>({
      path: `/api/GameRedeemCodeChannel/Select`,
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
   * @tags GameRedeemCodeChannel
   * @name GameRedeemCodeChannelSelectStringPost
   * @summary 获取选择器列表（字符串 ID）
   * @request POST:/api/GameRedeemCodeChannel/SelectString
   */
  gameRedeemCodeChannelSelectStringPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameRedeemCodeChannelSelectStringPostData, any>({
      path: `/api/GameRedeemCodeChannel/SelectString`,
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
   * @tags GameRedeemCodeChannel
   * @name GameRedeemCodeChannelUpdatePost
   * @summary 更新
   * @request POST:/api/GameRedeemCodeChannel/Update
   */
  gameRedeemCodeChannelUpdatePost = (
    data: UpdateGameRedeemCodeChannelEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameRedeemCodeChannelUpdatePostData, any>({
      path: `/api/GameRedeemCodeChannel/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gameRedeemCodeChannelAddPost = (...args: Parameters<InstanceType<typeof GameRedeemCodeChannel>['gameRedeemCodeChannelAddPost']>) => getAPI(GameRedeemCodeChannel).gameRedeemCodeChannelAddPost(...args);
export const gameRedeemCodeChannelDeletePost = (...args: Parameters<InstanceType<typeof GameRedeemCodeChannel>['gameRedeemCodeChannelDeletePost']>) => getAPI(GameRedeemCodeChannel).gameRedeemCodeChannelDeletePost(...args);
export const gameRedeemCodeChannelDetailGet = (...args: Parameters<InstanceType<typeof GameRedeemCodeChannel>['gameRedeemCodeChannelDetailGet']>) => getAPI(GameRedeemCodeChannel).gameRedeemCodeChannelDetailGet(...args);
export const gameRedeemCodeChannelPagePost = (...args: Parameters<InstanceType<typeof GameRedeemCodeChannel>['gameRedeemCodeChannelPagePost']>) => getAPI(GameRedeemCodeChannel).gameRedeemCodeChannelPagePost(...args);
export const gameRedeemCodeChannelSelectPost = (...args: Parameters<InstanceType<typeof GameRedeemCodeChannel>['gameRedeemCodeChannelSelectPost']>) => getAPI(GameRedeemCodeChannel).gameRedeemCodeChannelSelectPost(...args);
export const gameRedeemCodeChannelSelectStringPost = (...args: Parameters<InstanceType<typeof GameRedeemCodeChannel>['gameRedeemCodeChannelSelectStringPost']>) => getAPI(GameRedeemCodeChannel).gameRedeemCodeChannelSelectStringPost(...args);
export const gameRedeemCodeChannelUpdatePost = (...args: Parameters<InstanceType<typeof GameRedeemCodeChannel>['gameRedeemCodeChannelUpdatePost']>) => getAPI(GameRedeemCodeChannel).gameRedeemCodeChannelUpdatePost(...args);
