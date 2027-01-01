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
  AddGameAppAssetPackageVersionRequest,
  GameAppAssetPackageVersionAddPostData,
  GameAppAssetPackageVersionDeletePostData,
  GameAppAssetPackageVersionDetailGetData,
  GameAppAssetPackageVersionPagePostData,
  GameAppAssetPackageVersionReturnByIdRequest,
  GameAppAssetPackageVersionReturnPostData,
  GameAppAssetPackageVersionSelectPostData,
  GameAppAssetPackageVersionUpdatePostData,
  PageGameAppAssetPackageVersionRequest,
  PageGameAppAssetPackageVersionSelectRequest,
  UpdateGameAppAssetPackageVersionRequest,
} from "./types";
import {
  BaseDeleteRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameAppAssetPackageVersion<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameAppAssetPackageVersion
   * @name GameAppAssetPackageVersionAddPost
   * @summary 新增
   * @request POST:/api/GameAppAssetPackageVersion/Add
   */
  gameAppAssetPackageVersionAddPost = (
    data: AddGameAppAssetPackageVersionRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppAssetPackageVersionAddPostData, any>({
      path: `/api/GameAppAssetPackageVersion/Add`,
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
   * @tags GameAppAssetPackageVersion
   * @name GameAppAssetPackageVersionDeletePost
   * @summary 删除
   * @request POST:/api/GameAppAssetPackageVersion/Delete
   */
  gameAppAssetPackageVersionDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppAssetPackageVersionDeletePostData, any>({
      path: `/api/GameAppAssetPackageVersion/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameAppAssetPackageVersion
   * @name GameAppAssetPackageVersionDetailGet
   * @summary 详情
   * @request GET:/api/GameAppAssetPackageVersion/Detail
   */
  gameAppAssetPackageVersionDetailGet = (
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
    this.http.request<GameAppAssetPackageVersionDetailGetData, any>({
      path: `/api/GameAppAssetPackageVersion/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameAppAssetPackageVersion
   * @name GameAppAssetPackageVersionPagePost
   * @summary 分页查询
   * @request POST:/api/GameAppAssetPackageVersion/Page
   */
  gameAppAssetPackageVersionPagePost = (
    data: PageGameAppAssetPackageVersionRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppAssetPackageVersionPagePostData, any>({
      path: `/api/GameAppAssetPackageVersion/Page`,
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
   * @tags GameAppAssetPackageVersion
   * @name GameAppAssetPackageVersionReturnPost
   * @summary 回退资源包版本
   * @request POST:/api/GameAppAssetPackageVersion/Return
   */
  gameAppAssetPackageVersionReturnPost = (
    data: GameAppAssetPackageVersionReturnByIdRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppAssetPackageVersionReturnPostData, any>({
      path: `/api/GameAppAssetPackageVersion/Return`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameAppAssetPackageVersion
   * @name GameAppAssetPackageVersionSelectPost
   * @summary 获取当前分包下可选的资源版本列表。
   * @request POST:/api/GameAppAssetPackageVersion/Select
   */
  gameAppAssetPackageVersionSelectPost = (
    data: PageGameAppAssetPackageVersionSelectRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppAssetPackageVersionSelectPostData, any>({
      path: `/api/GameAppAssetPackageVersion/Select`,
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
   * @tags GameAppAssetPackageVersion
   * @name GameAppAssetPackageVersionUpdatePost
   * @summary 更新
   * @request POST:/api/GameAppAssetPackageVersion/Update
   */
  gameAppAssetPackageVersionUpdatePost = (
    data: UpdateGameAppAssetPackageVersionRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppAssetPackageVersionUpdatePostData, any>({
      path: `/api/GameAppAssetPackageVersion/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gameAppAssetPackageVersionAddPost = (...args: Parameters<InstanceType<typeof GameAppAssetPackageVersion>['gameAppAssetPackageVersionAddPost']>) => getAPI(GameAppAssetPackageVersion).gameAppAssetPackageVersionAddPost(...args);
export const gameAppAssetPackageVersionDeletePost = (...args: Parameters<InstanceType<typeof GameAppAssetPackageVersion>['gameAppAssetPackageVersionDeletePost']>) => getAPI(GameAppAssetPackageVersion).gameAppAssetPackageVersionDeletePost(...args);
export const gameAppAssetPackageVersionDetailGet = (...args: Parameters<InstanceType<typeof GameAppAssetPackageVersion>['gameAppAssetPackageVersionDetailGet']>) => getAPI(GameAppAssetPackageVersion).gameAppAssetPackageVersionDetailGet(...args);
export const gameAppAssetPackageVersionPagePost = (...args: Parameters<InstanceType<typeof GameAppAssetPackageVersion>['gameAppAssetPackageVersionPagePost']>) => getAPI(GameAppAssetPackageVersion).gameAppAssetPackageVersionPagePost(...args);
export const gameAppAssetPackageVersionReturnPost = (...args: Parameters<InstanceType<typeof GameAppAssetPackageVersion>['gameAppAssetPackageVersionReturnPost']>) => getAPI(GameAppAssetPackageVersion).gameAppAssetPackageVersionReturnPost(...args);
export const gameAppAssetPackageVersionSelectPost = (...args: Parameters<InstanceType<typeof GameAppAssetPackageVersion>['gameAppAssetPackageVersionSelectPost']>) => getAPI(GameAppAssetPackageVersion).gameAppAssetPackageVersionSelectPost(...args);
export const gameAppAssetPackageVersionUpdatePost = (...args: Parameters<InstanceType<typeof GameAppAssetPackageVersion>['gameAppAssetPackageVersionUpdatePost']>) => getAPI(GameAppAssetPackageVersion).gameAppAssetPackageVersionUpdatePost(...args);
