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
  AddGameAreaClassifyEntityRequest,
  GameAreaClassifyAddPostData,
  GameAreaClassifyDeletePostData,
  GameAreaClassifyDetailGetData,
  GameAreaClassifyPagePostData,
  GameAreaClassifySelectPostData,
  GameAreaClassifySelectStringPostData,
  GameAreaClassifyUpdatePostData,
  PageGameAreaClassifyEntityRequest,
  UpdateGameAreaClassifyEntityRequest,
} from "./types";
import {
  BaseDeleteRequest,
  BaseSelectPageRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameAreaClassify<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameAreaClassify
   * @name GameAreaClassifyAddPost
   * @summary 新增
   * @request POST:/api/GameAreaClassify/Add
   */
  gameAreaClassifyAddPost = (
    data: AddGameAreaClassifyEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAreaClassifyAddPostData, any>({
      path: `/api/GameAreaClassify/Add`,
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
   * @tags GameAreaClassify
   * @name GameAreaClassifyDeletePost
   * @summary 删除
   * @request POST:/api/GameAreaClassify/Delete
   */
  gameAreaClassifyDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAreaClassifyDeletePostData, any>({
      path: `/api/GameAreaClassify/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameAreaClassify
   * @name GameAreaClassifyDetailGet
   * @summary 详情
   * @request GET:/api/GameAreaClassify/Detail
   */
  gameAreaClassifyDetailGet = (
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
    this.http.request<GameAreaClassifyDetailGetData, any>({
      path: `/api/GameAreaClassify/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameAreaClassify
   * @name GameAreaClassifyPagePost
   * @summary 分页查询
   * @request POST:/api/GameAreaClassify/Page
   */
  gameAreaClassifyPagePost = (
    data: PageGameAreaClassifyEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAreaClassifyPagePostData, any>({
      path: `/api/GameAreaClassify/Page`,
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
   * @tags GameAreaClassify
   * @name GameAreaClassifySelectPost
   * @summary 获取选择器列表
   * @request POST:/api/GameAreaClassify/Select
   */
  gameAreaClassifySelectPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAreaClassifySelectPostData, any>({
      path: `/api/GameAreaClassify/Select`,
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
   * @tags GameAreaClassify
   * @name GameAreaClassifySelectStringPost
   * @summary 获取选择器列表（字符串 ID）
   * @request POST:/api/GameAreaClassify/SelectString
   */
  gameAreaClassifySelectStringPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAreaClassifySelectStringPostData, any>({
      path: `/api/GameAreaClassify/SelectString`,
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
   * @tags GameAreaClassify
   * @name GameAreaClassifyUpdatePost
   * @summary 更新
   * @request POST:/api/GameAreaClassify/Update
   */
  gameAreaClassifyUpdatePost = (
    data: UpdateGameAreaClassifyEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAreaClassifyUpdatePostData, any>({
      path: `/api/GameAreaClassify/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gameAreaClassifyAddPost = (...args: Parameters<InstanceType<typeof GameAreaClassify>['gameAreaClassifyAddPost']>) => getAPI(GameAreaClassify).gameAreaClassifyAddPost(...args);
export const gameAreaClassifyDeletePost = (...args: Parameters<InstanceType<typeof GameAreaClassify>['gameAreaClassifyDeletePost']>) => getAPI(GameAreaClassify).gameAreaClassifyDeletePost(...args);
export const gameAreaClassifyDetailGet = (...args: Parameters<InstanceType<typeof GameAreaClassify>['gameAreaClassifyDetailGet']>) => getAPI(GameAreaClassify).gameAreaClassifyDetailGet(...args);
export const gameAreaClassifyPagePost = (...args: Parameters<InstanceType<typeof GameAreaClassify>['gameAreaClassifyPagePost']>) => getAPI(GameAreaClassify).gameAreaClassifyPagePost(...args);
export const gameAreaClassifySelectPost = (...args: Parameters<InstanceType<typeof GameAreaClassify>['gameAreaClassifySelectPost']>) => getAPI(GameAreaClassify).gameAreaClassifySelectPost(...args);
export const gameAreaClassifySelectStringPost = (...args: Parameters<InstanceType<typeof GameAreaClassify>['gameAreaClassifySelectStringPost']>) => getAPI(GameAreaClassify).gameAreaClassifySelectStringPost(...args);
export const gameAreaClassifyUpdatePost = (...args: Parameters<InstanceType<typeof GameAreaClassify>['gameAreaClassifyUpdatePost']>) => getAPI(GameAreaClassify).gameAreaClassifyUpdatePost(...args);
