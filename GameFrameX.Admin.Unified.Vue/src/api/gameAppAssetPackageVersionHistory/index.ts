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
  GameAppAssetPackageVersionHistoryDetailGetData,
  GameAppAssetPackageVersionHistoryPagePostData,
  PageGameAppAssetPackageVersionHistoryRequest,
} from "./types";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameAppAssetPackageVersionHistory<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameAppAssetPackageVersionHistory
   * @name GameAppAssetPackageVersionHistoryDetailGet
   * @summary 详情
   * @request GET:/api/GameAppAssetPackageVersionHistory/Detail
   */
  gameAppAssetPackageVersionHistoryDetailGet = (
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
    this.http.request<GameAppAssetPackageVersionHistoryDetailGetData, any>({
      path: `/api/GameAppAssetPackageVersionHistory/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameAppAssetPackageVersionHistory
   * @name GameAppAssetPackageVersionHistoryPagePost
   * @summary 分页查询
   * @request POST:/api/GameAppAssetPackageVersionHistory/Page
   */
  gameAppAssetPackageVersionHistoryPagePost = (
    data: PageGameAppAssetPackageVersionHistoryRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameAppAssetPackageVersionHistoryPagePostData, any>({
      path: `/api/GameAppAssetPackageVersionHistory/Page`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
}

export const gameAppAssetPackageVersionHistoryDetailGet = (...args: Parameters<InstanceType<typeof GameAppAssetPackageVersionHistory>['gameAppAssetPackageVersionHistoryDetailGet']>) => getAPI(GameAppAssetPackageVersionHistory).gameAppAssetPackageVersionHistoryDetailGet(...args);
export const gameAppAssetPackageVersionHistoryPagePost = (...args: Parameters<InstanceType<typeof GameAppAssetPackageVersionHistory>['gameAppAssetPackageVersionHistoryPagePost']>) => getAPI(GameAppAssetPackageVersionHistory).gameAppAssetPackageVersionHistoryPagePost(...args);
