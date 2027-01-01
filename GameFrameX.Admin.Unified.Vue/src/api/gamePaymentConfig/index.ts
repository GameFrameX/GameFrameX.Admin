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
  AddGamePaymentConfigRequest,
  GamePaymentConfigAddPostData,
  GamePaymentConfigChannelsGetData,
  GamePaymentConfigDeletePostData,
  GamePaymentConfigDetailGetData,
  GamePaymentConfigPagePostData,
  GamePaymentConfigSchemaGetData,
  GamePaymentConfigUpdatePostData,
  PageGamePaymentConfigRequest,
  UpdateGamePaymentConfigRequest,
} from "./types";
import {
  BaseDeleteRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GamePaymentConfig<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GamePaymentConfig
   * @name GamePaymentConfigAddPost
   * @summary 新增支付配置
   * @request POST:/api/GamePaymentConfig/Add
   */
  gamePaymentConfigAddPost = (
    data: AddGamePaymentConfigRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePaymentConfigAddPostData, any>({
      path: `/api/GamePaymentConfig/Add`,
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
   * @tags GamePaymentConfig
   * @name GamePaymentConfigChannelsGet
   * @summary 取得支持的支付渠道；渠道清单使用独立应用动作授权。
   * @request GET:/api/GamePaymentConfig/Channels
   */
  gamePaymentConfigChannelsGet = (params: RequestParams = {}) =>
    this.http.request<GamePaymentConfigChannelsGetData, any>({
      path: `/api/GamePaymentConfig/Channels`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GamePaymentConfig
   * @name GamePaymentConfigDeletePost
   * @summary 移除前复核所有版本的订单引用，和分包模式变更串行化。
   * @request POST:/api/GamePaymentConfig/Delete
   */
  gamePaymentConfigDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePaymentConfigDeletePostData, any>({
      path: `/api/GamePaymentConfig/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GamePaymentConfig
   * @name GamePaymentConfigDetailGet
   * @summary 详情
   * @request GET:/api/GamePaymentConfig/Detail
   */
  gamePaymentConfigDetailGet = (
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
    this.http.request<GamePaymentConfigDetailGetData, any>({
      path: `/api/GamePaymentConfig/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GamePaymentConfig
   * @name GamePaymentConfigPagePost
   * @summary 分页查询
   * @request POST:/api/GamePaymentConfig/Page
   */
  gamePaymentConfigPagePost = (
    data: PageGamePaymentConfigRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePaymentConfigPagePostData, any>({
      path: `/api/GamePaymentConfig/Page`,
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
   * @tags GamePaymentConfig
   * @name GamePaymentConfigSchemaGet
   * @summary 取得支付渠道字段描述，返回元数据前实时验证当前应用和本入口动作权限。
   * @request GET:/api/GamePaymentConfig/Schema
   */
  gamePaymentConfigSchemaGet = (
    query?: {
      payChannel?: string;
    },
    params: RequestParams = {},
  ) =>
    this.http.request<GamePaymentConfigSchemaGetData, any>({
      path: `/api/GamePaymentConfig/Schema`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GamePaymentConfig
   * @name GamePaymentConfigUpdatePost
   * @summary 更新支付配置
   * @request POST:/api/GamePaymentConfig/Update
   */
  gamePaymentConfigUpdatePost = (
    data: UpdateGamePaymentConfigRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GamePaymentConfigUpdatePostData, any>({
      path: `/api/GamePaymentConfig/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gamePaymentConfigAddPost = (...args: Parameters<InstanceType<typeof GamePaymentConfig>['gamePaymentConfigAddPost']>) => getAPI(GamePaymentConfig).gamePaymentConfigAddPost(...args);
export const gamePaymentConfigChannelsGet = (...args: Parameters<InstanceType<typeof GamePaymentConfig>['gamePaymentConfigChannelsGet']>) => getAPI(GamePaymentConfig).gamePaymentConfigChannelsGet(...args);
export const gamePaymentConfigDeletePost = (...args: Parameters<InstanceType<typeof GamePaymentConfig>['gamePaymentConfigDeletePost']>) => getAPI(GamePaymentConfig).gamePaymentConfigDeletePost(...args);
export const gamePaymentConfigDetailGet = (...args: Parameters<InstanceType<typeof GamePaymentConfig>['gamePaymentConfigDetailGet']>) => getAPI(GamePaymentConfig).gamePaymentConfigDetailGet(...args);
export const gamePaymentConfigPagePost = (...args: Parameters<InstanceType<typeof GamePaymentConfig>['gamePaymentConfigPagePost']>) => getAPI(GamePaymentConfig).gamePaymentConfigPagePost(...args);
export const gamePaymentConfigSchemaGet = (...args: Parameters<InstanceType<typeof GamePaymentConfig>['gamePaymentConfigSchemaGet']>) => getAPI(GamePaymentConfig).gamePaymentConfigSchemaGet(...args);
export const gamePaymentConfigUpdatePost = (...args: Parameters<InstanceType<typeof GamePaymentConfig>['gamePaymentConfigUpdatePost']>) => getAPI(GamePaymentConfig).gamePaymentConfigUpdatePost(...args);
