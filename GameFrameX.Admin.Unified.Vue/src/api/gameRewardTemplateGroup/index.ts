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
  AddGameRewardTemplateGroupEntityRequest,
  GameRewardTemplateGroupAddPostData,
  GameRewardTemplateGroupDeletePostData,
  GameRewardTemplateGroupDetailGetData,
  GameRewardTemplateGroupPagePostData,
  GameRewardTemplateGroupSelectPostData,
  GameRewardTemplateGroupSelectStringPostData,
  GameRewardTemplateGroupUpdatePostData,
  PageGameRewardTemplateGroupEntityRequest,
  UpdateGameRewardTemplateGroupEntityRequest,
} from "./types";
import {
  BaseDeleteRequest,
  BaseSelectPageRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameRewardTemplateGroup<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameRewardTemplateGroup
   * @name GameRewardTemplateGroupAddPost
   * @summary 新增
   * @request POST:/api/GameRewardTemplateGroup/Add
   */
  gameRewardTemplateGroupAddPost = (
    data: AddGameRewardTemplateGroupEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameRewardTemplateGroupAddPostData, any>({
      path: `/api/GameRewardTemplateGroup/Add`,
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
   * @tags GameRewardTemplateGroup
   * @name GameRewardTemplateGroupDeletePost
   * @summary 删除
   * @request POST:/api/GameRewardTemplateGroup/Delete
   */
  gameRewardTemplateGroupDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameRewardTemplateGroupDeletePostData, any>({
      path: `/api/GameRewardTemplateGroup/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameRewardTemplateGroup
   * @name GameRewardTemplateGroupDetailGet
   * @summary 详情
   * @request GET:/api/GameRewardTemplateGroup/Detail
   */
  gameRewardTemplateGroupDetailGet = (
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
    this.http.request<GameRewardTemplateGroupDetailGetData, any>({
      path: `/api/GameRewardTemplateGroup/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameRewardTemplateGroup
   * @name GameRewardTemplateGroupPagePost
   * @summary 分页查询
   * @request POST:/api/GameRewardTemplateGroup/Page
   */
  gameRewardTemplateGroupPagePost = (
    data: PageGameRewardTemplateGroupEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameRewardTemplateGroupPagePostData, any>({
      path: `/api/GameRewardTemplateGroup/Page`,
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
   * @tags GameRewardTemplateGroup
   * @name GameRewardTemplateGroupSelectPost
   * @request POST:/api/GameRewardTemplateGroup/Select
   */
  gameRewardTemplateGroupSelectPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameRewardTemplateGroupSelectPostData, any>({
      path: `/api/GameRewardTemplateGroup/Select`,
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
   * @tags GameRewardTemplateGroup
   * @name GameRewardTemplateGroupSelectStringPost
   * @summary 获取选择器列表（字符串 ID）
   * @request POST:/api/GameRewardTemplateGroup/SelectString
   */
  gameRewardTemplateGroupSelectStringPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameRewardTemplateGroupSelectStringPostData, any>({
      path: `/api/GameRewardTemplateGroup/SelectString`,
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
   * @tags GameRewardTemplateGroup
   * @name GameRewardTemplateGroupUpdatePost
   * @summary 更新
   * @request POST:/api/GameRewardTemplateGroup/Update
   */
  gameRewardTemplateGroupUpdatePost = (
    data: UpdateGameRewardTemplateGroupEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameRewardTemplateGroupUpdatePostData, any>({
      path: `/api/GameRewardTemplateGroup/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gameRewardTemplateGroupAddPost = (...args: Parameters<InstanceType<typeof GameRewardTemplateGroup>['gameRewardTemplateGroupAddPost']>) => getAPI(GameRewardTemplateGroup).gameRewardTemplateGroupAddPost(...args);
export const gameRewardTemplateGroupDeletePost = (...args: Parameters<InstanceType<typeof GameRewardTemplateGroup>['gameRewardTemplateGroupDeletePost']>) => getAPI(GameRewardTemplateGroup).gameRewardTemplateGroupDeletePost(...args);
export const gameRewardTemplateGroupDetailGet = (...args: Parameters<InstanceType<typeof GameRewardTemplateGroup>['gameRewardTemplateGroupDetailGet']>) => getAPI(GameRewardTemplateGroup).gameRewardTemplateGroupDetailGet(...args);
export const gameRewardTemplateGroupPagePost = (...args: Parameters<InstanceType<typeof GameRewardTemplateGroup>['gameRewardTemplateGroupPagePost']>) => getAPI(GameRewardTemplateGroup).gameRewardTemplateGroupPagePost(...args);
export const gameRewardTemplateGroupSelectPost = (...args: Parameters<InstanceType<typeof GameRewardTemplateGroup>['gameRewardTemplateGroupSelectPost']>) => getAPI(GameRewardTemplateGroup).gameRewardTemplateGroupSelectPost(...args);
export const gameRewardTemplateGroupSelectStringPost = (...args: Parameters<InstanceType<typeof GameRewardTemplateGroup>['gameRewardTemplateGroupSelectStringPost']>) => getAPI(GameRewardTemplateGroup).gameRewardTemplateGroupSelectStringPost(...args);
export const gameRewardTemplateGroupUpdatePost = (...args: Parameters<InstanceType<typeof GameRewardTemplateGroup>['gameRewardTemplateGroupUpdatePost']>) => getAPI(GameRewardTemplateGroup).gameRewardTemplateGroupUpdatePost(...args);
