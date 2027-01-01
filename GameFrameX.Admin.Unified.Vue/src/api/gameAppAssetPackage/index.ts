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
  AddGameAppAssetPackageRequest,
  GameAppAssetPackageAddPostData,
  GameAppAssetPackageDeletePostData,
  GameAppAssetPackageDetailGetData,
  GameAppAssetPackagePagePostData,
  GameAppAssetPackageSelectPostData,
  GameAppAssetPackageSelectStringPostData,
  GameAppAssetPackageUpdatePostData,
  PageGameAppAssetPackageRequest,
  UpdateGameAppAssetPackageRequest,
} from "./types";
import {
  BaseDeleteRequest,
  BaseSelectPageRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameAppAssetPackage<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameAppAssetPackage
   * @name GameAppAssetPackageAddPost
   * @summary 新增
   * @request POST:/api/GameAppAssetPackage/Add
   */
  gameAppAssetPackageAddPost = (
    data: AddGameAppAssetPackageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppAssetPackageAddPostData, any>({
      path: `/api/GameAppAssetPackage/Add`,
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
   * @tags GameAppAssetPackage
   * @name GameAppAssetPackageDeletePost
   * @summary 删除
   * @request POST:/api/GameAppAssetPackage/Delete
   */
  gameAppAssetPackageDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppAssetPackageDeletePostData, any>({
      path: `/api/GameAppAssetPackage/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameAppAssetPackage
   * @name GameAppAssetPackageDetailGet
   * @summary 详情
   * @request GET:/api/GameAppAssetPackage/Detail
   */
  gameAppAssetPackageDetailGet = (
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
    this.http.request<GameAppAssetPackageDetailGetData, any>({
      path: `/api/GameAppAssetPackage/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameAppAssetPackage
   * @name GameAppAssetPackagePagePost
   * @summary 分页查询
   * @request POST:/api/GameAppAssetPackage/Page
   */
  gameAppAssetPackagePagePost = (
    data: PageGameAppAssetPackageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppAssetPackagePagePostData, any>({
      path: `/api/GameAppAssetPackage/Page`,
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
   * @tags GameAppAssetPackage
   * @name GameAppAssetPackageSelectPost
   * @summary 获取主库中的资源包选择器列表。
   * @request POST:/api/GameAppAssetPackage/Select
   */
  gameAppAssetPackageSelectPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppAssetPackageSelectPostData, any>({
      path: `/api/GameAppAssetPackage/Select`,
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
   * @tags GameAppAssetPackage
   * @name GameAppAssetPackageSelectStringPost
   * @summary 获取选择器列表（字符串 ID）
   * @request POST:/api/GameAppAssetPackage/SelectString
   */
  gameAppAssetPackageSelectStringPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppAssetPackageSelectStringPostData, any>({
      path: `/api/GameAppAssetPackage/SelectString`,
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
   * @tags GameAppAssetPackage
   * @name GameAppAssetPackageUpdatePost
   * @summary 更新
   * @request POST:/api/GameAppAssetPackage/Update
   */
  gameAppAssetPackageUpdatePost = (
    data: UpdateGameAppAssetPackageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppAssetPackageUpdatePostData, any>({
      path: `/api/GameAppAssetPackage/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gameAppAssetPackageAddPost = (...args: Parameters<InstanceType<typeof GameAppAssetPackage>['gameAppAssetPackageAddPost']>) => getAPI(GameAppAssetPackage).gameAppAssetPackageAddPost(...args);
export const gameAppAssetPackageDeletePost = (...args: Parameters<InstanceType<typeof GameAppAssetPackage>['gameAppAssetPackageDeletePost']>) => getAPI(GameAppAssetPackage).gameAppAssetPackageDeletePost(...args);
export const gameAppAssetPackageDetailGet = (...args: Parameters<InstanceType<typeof GameAppAssetPackage>['gameAppAssetPackageDetailGet']>) => getAPI(GameAppAssetPackage).gameAppAssetPackageDetailGet(...args);
export const gameAppAssetPackagePagePost = (...args: Parameters<InstanceType<typeof GameAppAssetPackage>['gameAppAssetPackagePagePost']>) => getAPI(GameAppAssetPackage).gameAppAssetPackagePagePost(...args);
export const gameAppAssetPackageSelectPost = (...args: Parameters<InstanceType<typeof GameAppAssetPackage>['gameAppAssetPackageSelectPost']>) => getAPI(GameAppAssetPackage).gameAppAssetPackageSelectPost(...args);
export const gameAppAssetPackageSelectStringPost = (...args: Parameters<InstanceType<typeof GameAppAssetPackage>['gameAppAssetPackageSelectStringPost']>) => getAPI(GameAppAssetPackage).gameAppAssetPackageSelectStringPost(...args);
export const gameAppAssetPackageUpdatePost = (...args: Parameters<InstanceType<typeof GameAppAssetPackage>['gameAppAssetPackageUpdatePost']>) => getAPI(GameAppAssetPackage).gameAppAssetPackageUpdatePost(...args);
