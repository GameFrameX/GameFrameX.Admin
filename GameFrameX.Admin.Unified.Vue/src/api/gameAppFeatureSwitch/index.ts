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
  AddGameAppFeatureSwitchRequest,
  GameAppFeatureSwitchAddPostData,
  GameAppFeatureSwitchDeletePostData,
  GameAppFeatureSwitchDetailGetData,
  GameAppFeatureSwitchPagePostData,
  GameAppFeatureSwitchUpdatePostData,
  PageGameAppFeatureSwitchRequest,
  UpdateGameAppFeatureSwitchRequest,
} from "./types";
import {
  BaseDeleteRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameAppFeatureSwitch<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameAppFeatureSwitch
   * @name GameAppFeatureSwitchAddPost
   * @summary 新增
   * @request POST:/api/GameAppFeatureSwitch/Add
   */
  gameAppFeatureSwitchAddPost = (
    data: AddGameAppFeatureSwitchRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppFeatureSwitchAddPostData, any>({
      path: `/api/GameAppFeatureSwitch/Add`,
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
   * @tags GameAppFeatureSwitch
   * @name GameAppFeatureSwitchDeletePost
   * @summary 删除
   * @request POST:/api/GameAppFeatureSwitch/Delete
   */
  gameAppFeatureSwitchDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppFeatureSwitchDeletePostData, any>({
      path: `/api/GameAppFeatureSwitch/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameAppFeatureSwitch
   * @name GameAppFeatureSwitchDetailGet
   * @summary 详情
   * @request GET:/api/GameAppFeatureSwitch/Detail
   */
  gameAppFeatureSwitchDetailGet = (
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
    this.http.request<GameAppFeatureSwitchDetailGetData, any>({
      path: `/api/GameAppFeatureSwitch/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameAppFeatureSwitch
   * @name GameAppFeatureSwitchPagePost
   * @summary 分页查询
   * @request POST:/api/GameAppFeatureSwitch/Page
   */
  gameAppFeatureSwitchPagePost = (
    data: PageGameAppFeatureSwitchRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppFeatureSwitchPagePostData, any>({
      path: `/api/GameAppFeatureSwitch/Page`,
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
   * @tags GameAppFeatureSwitch
   * @name GameAppFeatureSwitchUpdatePost
   * @summary 更新
   * @request POST:/api/GameAppFeatureSwitch/Update
   */
  gameAppFeatureSwitchUpdatePost = (
    data: UpdateGameAppFeatureSwitchRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppFeatureSwitchUpdatePostData, any>({
      path: `/api/GameAppFeatureSwitch/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gameAppFeatureSwitchAddPost = (...args: Parameters<InstanceType<typeof GameAppFeatureSwitch>['gameAppFeatureSwitchAddPost']>) => getAPI(GameAppFeatureSwitch).gameAppFeatureSwitchAddPost(...args);
export const gameAppFeatureSwitchDeletePost = (...args: Parameters<InstanceType<typeof GameAppFeatureSwitch>['gameAppFeatureSwitchDeletePost']>) => getAPI(GameAppFeatureSwitch).gameAppFeatureSwitchDeletePost(...args);
export const gameAppFeatureSwitchDetailGet = (...args: Parameters<InstanceType<typeof GameAppFeatureSwitch>['gameAppFeatureSwitchDetailGet']>) => getAPI(GameAppFeatureSwitch).gameAppFeatureSwitchDetailGet(...args);
export const gameAppFeatureSwitchPagePost = (...args: Parameters<InstanceType<typeof GameAppFeatureSwitch>['gameAppFeatureSwitchPagePost']>) => getAPI(GameAppFeatureSwitch).gameAppFeatureSwitchPagePost(...args);
export const gameAppFeatureSwitchUpdatePost = (...args: Parameters<InstanceType<typeof GameAppFeatureSwitch>['gameAppFeatureSwitchUpdatePost']>) => getAPI(GameAppFeatureSwitch).gameAppFeatureSwitchUpdatePost(...args);
