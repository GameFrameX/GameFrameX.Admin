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
  AddGameDockerTagEntityRequest,
  GameDockerTagAddPostData,
  GameDockerTagDeletePostData,
  GameDockerTagDetailGetData,
  GameDockerTagPagePostData,
  GameDockerTagSelectPostData,
  GameDockerTagSelectStringPostData,
  GameDockerTagUpdatePostData,
  PageGameDockerTagEntityRequest,
  UpdateGameDockerTagEntityRequest,
} from "./types";
import {
  BaseDeleteRequest,
  BaseSelectPageRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameDockerTag<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameDockerTag
   * @name GameDockerTagAddPost
   * @summary 新增
   * @request POST:/api/GameDockerTag/Add
   */
  gameDockerTagAddPost = (
    data: AddGameDockerTagEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameDockerTagAddPostData, any>({
      path: `/api/GameDockerTag/Add`,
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
   * @tags GameDockerTag
   * @name GameDockerTagDeletePost
   * @summary 删除
   * @request POST:/api/GameDockerTag/Delete
   */
  gameDockerTagDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameDockerTagDeletePostData, any>({
      path: `/api/GameDockerTag/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameDockerTag
   * @name GameDockerTagDetailGet
   * @summary 详情
   * @request GET:/api/GameDockerTag/Detail
   */
  gameDockerTagDetailGet = (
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
    this.http.request<GameDockerTagDetailGetData, any>({
      path: `/api/GameDockerTag/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameDockerTag
   * @name GameDockerTagPagePost
   * @summary 分页查询
   * @request POST:/api/GameDockerTag/Page
   */
  gameDockerTagPagePost = (
    data: PageGameDockerTagEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameDockerTagPagePostData, any>({
      path: `/api/GameDockerTag/Page`,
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
   * @tags GameDockerTag
   * @name GameDockerTagSelectPost
   * @summary 获取选择器列表
   * @request POST:/api/GameDockerTag/Select
   */
  gameDockerTagSelectPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameDockerTagSelectPostData, any>({
      path: `/api/GameDockerTag/Select`,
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
   * @tags GameDockerTag
   * @name GameDockerTagSelectStringPost
   * @summary 获取选择器列表（字符串 ID）
   * @request POST:/api/GameDockerTag/SelectString
   */
  gameDockerTagSelectStringPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameDockerTagSelectStringPostData, any>({
      path: `/api/GameDockerTag/SelectString`,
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
   * @tags GameDockerTag
   * @name GameDockerTagUpdatePost
   * @summary 更新
   * @request POST:/api/GameDockerTag/Update
   */
  gameDockerTagUpdatePost = (
    data: UpdateGameDockerTagEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameDockerTagUpdatePostData, any>({
      path: `/api/GameDockerTag/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gameDockerTagAddPost = (...args: Parameters<InstanceType<typeof GameDockerTag>['gameDockerTagAddPost']>) => getAPI(GameDockerTag).gameDockerTagAddPost(...args);
export const gameDockerTagDeletePost = (...args: Parameters<InstanceType<typeof GameDockerTag>['gameDockerTagDeletePost']>) => getAPI(GameDockerTag).gameDockerTagDeletePost(...args);
export const gameDockerTagDetailGet = (...args: Parameters<InstanceType<typeof GameDockerTag>['gameDockerTagDetailGet']>) => getAPI(GameDockerTag).gameDockerTagDetailGet(...args);
export const gameDockerTagPagePost = (...args: Parameters<InstanceType<typeof GameDockerTag>['gameDockerTagPagePost']>) => getAPI(GameDockerTag).gameDockerTagPagePost(...args);
export const gameDockerTagSelectPost = (...args: Parameters<InstanceType<typeof GameDockerTag>['gameDockerTagSelectPost']>) => getAPI(GameDockerTag).gameDockerTagSelectPost(...args);
export const gameDockerTagSelectStringPost = (...args: Parameters<InstanceType<typeof GameDockerTag>['gameDockerTagSelectStringPost']>) => getAPI(GameDockerTag).gameDockerTagSelectStringPost(...args);
export const gameDockerTagUpdatePost = (...args: Parameters<InstanceType<typeof GameDockerTag>['gameDockerTagUpdatePost']>) => getAPI(GameDockerTag).gameDockerTagUpdatePost(...args);
