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
  AddGameAppDeviceRequest,
  GameAppDeviceAddPostData,
  GameAppDeviceDeletePostData,
  GameAppDeviceDetailGetData,
  GameAppDevicePagePostData,
  GameAppDeviceRequest,
  GameAppDeviceSelectPostData,
  GameAppDeviceSelectStringPostData,
  GameAppDeviceUpdatePostData,
  UpdateGameAppDeviceRequest,
} from "./types";
import {
  BaseDeleteRequest,
  BaseSelectPageRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameAppDevice<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameAppDevice
   * @name GameAppDeviceAddPost
   * @summary 新增
   * @request POST:/api/GameAppDevice/Add
   */
  gameAppDeviceAddPost = (
    data: AddGameAppDeviceRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppDeviceAddPostData, any>({
      path: `/api/GameAppDevice/Add`,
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
   * @tags GameAppDevice
   * @name GameAppDeviceDeletePost
   * @summary 删除
   * @request POST:/api/GameAppDevice/Delete
   */
  gameAppDeviceDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppDeviceDeletePostData, any>({
      path: `/api/GameAppDevice/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameAppDevice
   * @name GameAppDeviceDetailGet
   * @summary 详情
   * @request GET:/api/GameAppDevice/Detail
   */
  gameAppDeviceDetailGet = (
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
    this.http.request<GameAppDeviceDetailGetData, any>({
      path: `/api/GameAppDevice/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameAppDevice
   * @name GameAppDevicePagePost
   * @summary 分页查询
   * @request POST:/api/GameAppDevice/Page
   */
  gameAppDevicePagePost = (
    data: GameAppDeviceRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppDevicePagePostData, any>({
      path: `/api/GameAppDevice/Page`,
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
   * @tags GameAppDevice
   * @name GameAppDeviceSelectPost
   * @summary 获取主库选择器列表。
   * @request POST:/api/GameAppDevice/Select
   */
  gameAppDeviceSelectPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppDeviceSelectPostData, any>({
      path: `/api/GameAppDevice/Select`,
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
   * @tags GameAppDevice
   * @name GameAppDeviceSelectStringPost
   * @summary 获取选择器列表（字符串 ID）
   * @request POST:/api/GameAppDevice/SelectString
   */
  gameAppDeviceSelectStringPost = (
    data: BaseSelectPageRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppDeviceSelectStringPostData, any>({
      path: `/api/GameAppDevice/SelectString`,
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
   * @tags GameAppDevice
   * @name GameAppDeviceUpdatePost
   * @summary 更新
   * @request POST:/api/GameAppDevice/Update
   */
  gameAppDeviceUpdatePost = (
    data: UpdateGameAppDeviceRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppDeviceUpdatePostData, any>({
      path: `/api/GameAppDevice/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gameAppDeviceAddPost = (...args: Parameters<InstanceType<typeof GameAppDevice>['gameAppDeviceAddPost']>) => getAPI(GameAppDevice).gameAppDeviceAddPost(...args);
export const gameAppDeviceDeletePost = (...args: Parameters<InstanceType<typeof GameAppDevice>['gameAppDeviceDeletePost']>) => getAPI(GameAppDevice).gameAppDeviceDeletePost(...args);
export const gameAppDeviceDetailGet = (...args: Parameters<InstanceType<typeof GameAppDevice>['gameAppDeviceDetailGet']>) => getAPI(GameAppDevice).gameAppDeviceDetailGet(...args);
export const gameAppDevicePagePost = (...args: Parameters<InstanceType<typeof GameAppDevice>['gameAppDevicePagePost']>) => getAPI(GameAppDevice).gameAppDevicePagePost(...args);
export const gameAppDeviceSelectPost = (...args: Parameters<InstanceType<typeof GameAppDevice>['gameAppDeviceSelectPost']>) => getAPI(GameAppDevice).gameAppDeviceSelectPost(...args);
export const gameAppDeviceSelectStringPost = (...args: Parameters<InstanceType<typeof GameAppDevice>['gameAppDeviceSelectStringPost']>) => getAPI(GameAppDevice).gameAppDeviceSelectStringPost(...args);
export const gameAppDeviceUpdatePost = (...args: Parameters<InstanceType<typeof GameAppDevice>['gameAppDeviceUpdatePost']>) => getAPI(GameAppDevice).gameAppDeviceUpdatePost(...args);
