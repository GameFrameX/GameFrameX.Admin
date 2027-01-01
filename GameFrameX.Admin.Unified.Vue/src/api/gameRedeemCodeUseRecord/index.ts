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
  AddGameRedeemCodeUseRecordEntityRequest,
  GameRedeemCodeUseRecordAddPostData,
  GameRedeemCodeUseRecordDeletePostData,
  GameRedeemCodeUseRecordDetailGetData,
  GameRedeemCodeUseRecordGameAreaEntityAreaIdDropdownGetData,
  GameRedeemCodeUseRecordPagePostData,
  GameRedeemCodeUseRecordUpdatePostData,
  PageGameRedeemCodeUseRecordEntityRequest,
  UpdateGameRedeemCodeUseRecordEntityRequest,
} from "./types";
import {
  BaseDeleteRequest,
} from "../_shared/data-contracts";
import { ContentType, HttpClient, RequestParams } from "../_shared/http-client";
import {getAPI} from "../../utils/request";

export class GameRedeemCodeUseRecord<SecurityDataType = unknown> {
  http: HttpClient<SecurityDataType>;

  constructor(http: HttpClient<SecurityDataType>) {
    this.http = http;
  }

  /**
   * No description
   *
   * @tags GameRedeemCodeUseRecord
   * @name GameRedeemCodeUseRecordAddPost
   * @summary 新增
   * @request POST:/api/GameRedeemCodeUseRecord/Add
   */
  gameRedeemCodeUseRecordAddPost = (
    data: AddGameRedeemCodeUseRecordEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameRedeemCodeUseRecordAddPostData, any>({
      path: `/api/GameRedeemCodeUseRecord/Add`,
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
   * @tags GameRedeemCodeUseRecord
   * @name GameRedeemCodeUseRecordDeletePost
   * @summary 删除
   * @request POST:/api/GameRedeemCodeUseRecord/Delete
   */
  gameRedeemCodeUseRecordDeletePost = (
    data: BaseDeleteRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameRedeemCodeUseRecordDeletePostData, any>({
      path: `/api/GameRedeemCodeUseRecord/Delete`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameRedeemCodeUseRecord
   * @name GameRedeemCodeUseRecordDetailGet
   * @summary 详情
   * @request GET:/api/GameRedeemCodeUseRecord/Detail
   */
  gameRedeemCodeUseRecordDetailGet = (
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
    this.http.request<GameRedeemCodeUseRecordDetailGetData, any>({
      path: `/api/GameRedeemCodeUseRecord/Detail`,
      method: "GET",
      query: query,
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameRedeemCodeUseRecord
   * @name GameRedeemCodeUseRecordGameAreaEntityAreaIdDropdownGet
   * @summary 获取区服下拉列表（AreaId 外键关联）
   * @request GET:/api/GameRedeemCodeUseRecord/GameAreaEntityAreaIdDropdown
   */
  gameRedeemCodeUseRecordGameAreaEntityAreaIdDropdownGet = (
    params: RequestParams = {},
  ) =>
    this.http.request<
      GameRedeemCodeUseRecordGameAreaEntityAreaIdDropdownGetData,
      any
    >({
      path: `/api/GameRedeemCodeUseRecord/GameAreaEntityAreaIdDropdown`,
      method: "GET",
      format: "json",
      ...params,
      applicationHeader: "required",
    });
  /**
   * No description
   *
   * @tags GameRedeemCodeUseRecord
   * @name GameRedeemCodeUseRecordPagePost
   * @summary 分页查询
   * @request POST:/api/GameRedeemCodeUseRecord/Page
   */
  gameRedeemCodeUseRecordPagePost = (
    data: PageGameRedeemCodeUseRecordEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameRedeemCodeUseRecordPagePostData, any>({
      path: `/api/GameRedeemCodeUseRecord/Page`,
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
   * @tags GameRedeemCodeUseRecord
   * @name GameRedeemCodeUseRecordUpdatePost
   * @summary 更新
   * @request POST:/api/GameRedeemCodeUseRecord/Update
   */
  gameRedeemCodeUseRecordUpdatePost = (
    data: UpdateGameRedeemCodeUseRecordEntityRequest,
    params: RequestParams = {},
  ) =>
    this.http.request<GameRedeemCodeUseRecordUpdatePostData, any>({
      path: `/api/GameRedeemCodeUseRecord/Update`,
      method: "POST",
      body: data,
      type: ContentType.Json,
      ...params,
      applicationHeader: "required",
    });
}

export const gameRedeemCodeUseRecordAddPost = (...args: Parameters<InstanceType<typeof GameRedeemCodeUseRecord>['gameRedeemCodeUseRecordAddPost']>) => getAPI(GameRedeemCodeUseRecord).gameRedeemCodeUseRecordAddPost(...args);
export const gameRedeemCodeUseRecordDeletePost = (...args: Parameters<InstanceType<typeof GameRedeemCodeUseRecord>['gameRedeemCodeUseRecordDeletePost']>) => getAPI(GameRedeemCodeUseRecord).gameRedeemCodeUseRecordDeletePost(...args);
export const gameRedeemCodeUseRecordDetailGet = (...args: Parameters<InstanceType<typeof GameRedeemCodeUseRecord>['gameRedeemCodeUseRecordDetailGet']>) => getAPI(GameRedeemCodeUseRecord).gameRedeemCodeUseRecordDetailGet(...args);
export const gameRedeemCodeUseRecordGameAreaEntityAreaIdDropdownGet = (...args: Parameters<InstanceType<typeof GameRedeemCodeUseRecord>['gameRedeemCodeUseRecordGameAreaEntityAreaIdDropdownGet']>) => getAPI(GameRedeemCodeUseRecord).gameRedeemCodeUseRecordGameAreaEntityAreaIdDropdownGet(...args);
export const gameRedeemCodeUseRecordPagePost = (...args: Parameters<InstanceType<typeof GameRedeemCodeUseRecord>['gameRedeemCodeUseRecordPagePost']>) => getAPI(GameRedeemCodeUseRecord).gameRedeemCodeUseRecordPagePost(...args);
export const gameRedeemCodeUseRecordUpdatePost = (...args: Parameters<InstanceType<typeof GameRedeemCodeUseRecord>['gameRedeemCodeUseRecordUpdatePost']>) => getAPI(GameRedeemCodeUseRecord).gameRedeemCodeUseRecordUpdatePost(...args);
