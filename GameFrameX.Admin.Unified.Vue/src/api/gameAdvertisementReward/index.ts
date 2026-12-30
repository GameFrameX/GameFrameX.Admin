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
  GameAdvertisementRewardDetailGetData,
  GameAdvertisementRewardExportPostData,
  GameAdvertisementRewardPagePostData,
  PageGameAdvertisementRewardEntityRequest,
  PageGameAdvertisementRewardEntityRequestDataExportRequest,
} from "./types";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameAdvertisementReward<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags gameAdvertisementReward
   * @name GameAdvertisementRewardDetailGet
   * @summary 详情
   * @request GET:/api/gameAdvertisementReward/detail
   */
  gameAdvertisementRewardDetailGet = (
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
    this.http.request<GameAdvertisementRewardDetailGetData, any>({
      path: `/api/gameAdvertisementReward/detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags gameAdvertisementReward
   * @name GameAdvertisementRewardExportPost
   * @summary 导出当前过滤条件下的账本列表（上限 1000 行；生成 Excel 文件）。
   * @request POST:/api/gameAdvertisementReward/export
   */
  gameAdvertisementRewardExportPost = (
    data: PageGameAdvertisementRewardEntityRequestDataExportRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAdvertisementRewardExportPostData, any>({
      path: `/api/gameAdvertisementReward/export`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags gameAdvertisementReward
   * @name GameAdvertisementRewardPagePost
   * @summary 分页查询
   * @request POST:/api/gameAdvertisementReward/page
   */
  gameAdvertisementRewardPagePost = (
    data: PageGameAdvertisementRewardEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAdvertisementRewardPagePostData, any>({
      path: `/api/gameAdvertisementReward/page`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
}

export const gameAdvertisementRewardDetailGet = (...args: Parameters<InstanceType<typeof GameAdvertisementReward>['gameAdvertisementRewardDetailGet']>) => getAPI(GameAdvertisementReward).gameAdvertisementRewardDetailGet(...args);
export const gameAdvertisementRewardExportPost = (...args: Parameters<InstanceType<typeof GameAdvertisementReward>['gameAdvertisementRewardExportPost']>) => getAPI(GameAdvertisementReward).gameAdvertisementRewardExportPost(...args);
export const gameAdvertisementRewardPagePost = (...args: Parameters<InstanceType<typeof GameAdvertisementReward>['gameAdvertisementRewardPagePost']>) => getAPI(GameAdvertisementReward).gameAdvertisementRewardPagePost(...args);
